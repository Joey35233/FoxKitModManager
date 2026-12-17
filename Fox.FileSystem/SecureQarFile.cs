using System.IO.Compression;
using System.Runtime.InteropServices;

namespace Fox.FileSystem;

public unsafe class SecureQarFile : MountPoint
{
    public const uint Signature = 0x52415153; // SQAR

    [Flags]
    public enum SQarFlags : uint
    {
        Use4kBlockSize = 0x800,
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct SQarHeader
    {
        public uint Signature;
        public SQarFlags Flags;
        public uint FileCount;
        public uint ConflictCount;
        public uint ArchiveSizeInBlocks;
        public uint DataOffset;
        public uint Version;
        public uint Unknown2;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct FHash
    {
        public ulong Info;

        public static int Compare(FHash a, FHash b)
        {
            ulong ka = a.Info & 0xFFFFFFFFFF;
            ulong kb = b.Info & 0xFFFFFFFFFF;
            return ka < kb ? -1 : ka == kb ? 0 : 1;
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct CHash
    {
        public ulong Hash;
        public uint BlockOffset;
        public uint Size;

        public static int Compare(CHash a, CHash b) => a.Hash < b.Hash ? -1 : a.Hash == b.Hash ? 0 : 1;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public unsafe struct Md5
    {
        public fixed byte hash[16];
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct ContentHeader
    {
        public PathCode Hash;
        public uint CompressedSize;
        public uint UncompressedSize;
        public Md5 ContentHash;
    }

    private class SQarInfo
    {
        public uint Flags;
        public int BlockSizeExp;
        public uint FileCount;
        public uint ContentListCount;

        public FHash[] FileList = Array.Empty<FHash>();
        public CHash[]? ConflictList;
    }

    private SQarInfo? Info;

    public SecureQarFile(Stream stream, MountPointFlags flags = MountPointFlags.None) : base(stream, flags)
    {
    }

    public bool LoadInfo()
    {
        SQarHeader header = new SQarHeader();
        Stream.ReadExactly(MemoryMarshal.AsBytes(MemoryMarshal.CreateSpan(ref header, 1)));
        if (header.Signature != Signature)
            return false;
        EC1.SEHeader((byte*)&header, (uint)sizeof(SQarHeader), (uint)sizeof(SQarHeader));

        Info = new SQarInfo();

        Console.WriteLine($"Created pack with {header.FileCount} files.");

        if (header.FileCount == 0)
            return true;

        Info.BlockSizeExp = (header.Flags & SQarFlags.Use4kBlockSize) > 0 ? 12 : 10;
        long archiveSize = Stream.Length;
        if ((archiveSize % (1 << Info.BlockSizeExp)) != 0 || (archiveSize >> Info.BlockSizeExp) != header.ArchiveSizeInBlocks)
            return false;

        Info.FileList = new FHash[header.FileCount];
        Stream.ReadExactly(MemoryMarshal.AsBytes(Info.FileList.AsSpan()));
        fixed (FHash* fileListPtr = Info.FileList)
            EC1.SEHeader((byte*)fileListPtr, (uint)(header.FileCount * sizeof(FHash)), (uint)sizeof(FHash));

        Info.FileList.Sort(FHash.Compare);

        if (header.ConflictCount > 0)
        {
            Info.ConflictList = new CHash[header.ConflictCount];
            Stream.ReadExactly(MemoryMarshal.AsBytes(Info.ConflictList.AsSpan()));
            fixed (CHash* conflictList = Info.ConflictList)
                EC1.SEHeader((byte*)conflictList, (uint)(header.ConflictCount * sizeof(CHash)), (uint)sizeof(CHash));

            Info.ConflictList.Sort(CHash.Compare);

            foreach (CHash hash in Info.ConflictList)
                Console.WriteLine($"CHash: 0x{hash.Hash:x8}");
        }

        return true;
    }

    public override MountPointIoHandle? Search(PathCode searchHash)
    {
        if (Info == null || Info.FileList.Length == 0)
            return null;

        ulong fullHash = HashingBitConverter.PathCodeToUInt64(searchHash);
        bool foundFile = false;
        ulong offset = 0;

        // First, check ConflictList.
        if (Info.ConflictList is { Length: > 0 } conflictList)
        {
            uint first = 0;
            uint length = (uint)conflictList.Length;
            while (length > 0)
            {
                uint half = length / 2;
                if (conflictList[first + half].Hash < fullHash)
                {
                    first  += half + 1;
                    length -= half + 1;
                }
                else
                {
                    length = half;
                }
            }

            if (first < conflictList.Length && conflictList[first].Hash == fullHash)
            {
                foundFile = true;
                offset = (ulong)conflictList[first].BlockOffset << Info.BlockSizeExp;
            }
        }

        // Then check FileList.
        if (!foundFile)
        {
            FHash[] fileList = Info.FileList;
            ulong searchKey = ((fullHash & 0xff) << 32) | (fullHash >> 32);
            uint first = 0;
            uint length = (uint)fileList.LongLength;
            while (length > 0)
            {
                uint half = length / 2;
                if ((fileList[first + half].Info & 0xFFFFFFFFFF) < searchKey)
                {
                    first  += half + 1;
                    length -= half + 1;
                }
                else
                {
                    length = half;
                }
            }

            if (first < fileList.LongLength && (fileList[first].Info & 0xFFFFFFFFFF) == searchKey)
            {
                foundFile = true;
                offset = (fileList[first].Info >> 40) << Info.BlockSizeExp;
            }
        }

        if (foundFile)
        {
            Stream.Seek((long)offset, SeekOrigin.Begin);
            ContentHeader contentHeader = new ContentHeader();
            Stream.ReadExactly(MemoryMarshal.AsBytes(MemoryMarshal.CreateSpan(ref contentHeader, 1)));
            EC1.SEHeader((byte*)&contentHeader, (uint)sizeof(ContentHeader), (uint)sizeof(ContentHeader));
            return new SQarFileStreamHandle(Stream, contentHeader, offset + (uint)sizeof(ContentHeader), contentHeader.CompressedSize);
        }
        else
        {
            return null;
        }
    }

    // Enumerate physical blocks once, including secondary entries for colliding index keys.
    public IEnumerable<long> ContentOffsets()
    {
        var info = Info ?? throw new InvalidOperationException("Load the SQAR index first.");
        var blocks = info.FileList.Select(f => (long)(f.Info >> 40)).ToHashSet();
        if (info.ConflictList != null)
            blocks.UnionWith(info.ConflictList.Select(f => (long)f.BlockOffset));
        if (blocks.Count != info.FileList.Length)
            throw new InvalidDataException($"Invalid SQAR block count in {Name}");
        return blocks.Order().Select(b => b << info.BlockSizeExp);
    }

    public ContentHeader ReadHeader(long offset)
    {
        Stream.Position = offset;
        ContentHeader header = default;
        Stream.ReadExactly(new Span<byte>(&header, sizeof(ContentHeader)));
        EC1.SEHeader((byte*)&header, (uint)sizeof(ContentHeader), (uint)sizeof(ContentHeader));
        if (header.CompressedSize > Stream.Length - Stream.Position)
            throw new InvalidDataException($"Invalid SQAR entry at {offset}");
        return header;
    }

    public byte[] ReadContent(long offset, ContentHeader header)
    {
        Stream.Position = offset + sizeof(ContentHeader);
        var content = new byte[checked((int)header.CompressedSize)];
        Stream.ReadExactly(content);
        if (content.Length == 0) return content;
        fixed (byte* ptr = content)
            EC1.SEContent(ptr, header.CompressedSize, 0, (uint)HashingBitConverter.PathCodeToUInt64(header.Hash), true);

        if (header.Hash.ExtCode is 2629 or 7594 && !content.AsSpan().StartsWith("foxfpk"u8))
        {
            using var zip = new ZLibStream(new MemoryStream(content), CompressionMode.Decompress);
            var unpacked = new byte[checked((int)header.UncompressedSize)];
            zip.ReadExactly(unpacked);
            if (zip.ReadByte() != -1) throw new InvalidDataException($"Invalid size for {header.Hash}");
            return unpacked;
        }
        if (header.Hash.ExtCode is 796 or 5520)
        {
            ulong size;
            fixed (byte* ptr = content)
                size = Decrypter.Decrypt(ptr, header.CompressedSize, ptr, &size);
            Array.Resize(ref content, checked((int)size));
        }
        return content;
    }

    public override void PopulateUniqueFileList(uint mountId, Dictionary<PathCode, FileInfo> fileList)
    {
        foreach (long offset in ContentOffsets())
        {
            var header = ReadHeader(offset);
            ulong code = HashingBitConverter.PathCodeToUInt64(header.Hash);
            ulong key = ((code & 0xff) << 32) | (code >> 32);
            var hash = new FHash { Info = ((ulong)(offset >> Info!.BlockSizeExp) << 40) | key };
            fileList[header.Hash] = new FileInfo { MountId = mountId, Hash = hash };
        }
    }

    public override void Export(List<FileInfo> list)
    {
        foreach (var file in list)
        {
            long offset = (long)(file.Hash.Info >> 40) << Info!.BlockSizeExp;
            var header = ReadHeader(offset);
            string path = Path.Resolve(header.Hash);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, ReadContent(offset, header));
        }
    }
}

public class SQarFileStreamHandle : MountPointIoHandle
{
    private SecureQarFile.ContentHeader ContentHeader;

    public SQarFileStreamHandle(Stream stream, SecureQarFile.ContentHeader contentHeader, ulong position, ulong size)
    {
        Stream = stream;
        ContentHeader = contentHeader;
        Position = position;
        Size = size;
    }

    public override unsafe bool Read(byte[] outData)
    {
        ulong contentStreamPos = (ulong)Stream.Position;
        Stream.ReadExactly(outData, 0, (int)ContentHeader.CompressedSize);
        fixed (byte* contentPtr = outData)
            EC1.SEContent(contentPtr, ContentHeader.CompressedSize, Math.Max(contentStreamPos - Position, 0), (uint)HashingBitConverter.PathCodeToUInt64(ContentHeader.Hash), true);

        return true;
    }
}

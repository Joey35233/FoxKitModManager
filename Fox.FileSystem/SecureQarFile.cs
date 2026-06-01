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

        public static int Compare(FHash a, FHash b) => a.Info < b.Info ? -1 : a.Info == b.Info ? 0 : 1;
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

        // Note: ContentEntryList coexists with FileList — Search still consults
        // the path-code-indexed FileList. The CHash table is auxiliary content
        // metadata, not a replacement.

        FHash[] fileList = Info.FileList;
        uint first = 0;
        uint length = (uint)fileList.LongLength;
        ulong searchKey = ((ulong)(searchHash & 0xff) << 32) | (HashingBitConverter.PathCodeToUInt64(searchHash) >> 32);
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
        
        // TEMP: Fallback search - works in cases where the binary search above does not
        for (first = 0; first < fileList.LongLength; first++)
        {
            if (HashingBitConverter.PathCodeToUInt64(searchHash) >> 32 == (uint)fileList[first].Info && (byte)HashingBitConverter.PathCodeToUInt64(searchHash) == (byte)(fileList[first].Info >> 32))
                break;
        }

        if (first < fileList.LongLength && HashingBitConverter.PathCodeToUInt64(searchHash) >> 32 == (uint)fileList[first].Info && (byte)HashingBitConverter.PathCodeToUInt64(searchHash) == (byte)(fileList[first].Info >> 32))
        {
            ulong offset = (fileList[first].Info >> 40) << Info.BlockSizeExp;
            Stream.Seek((long)offset, SeekOrigin.Begin);

            ContentHeader contentHeader = new ContentHeader();
            Stream.ReadExactly(MemoryMarshal.AsBytes(MemoryMarshal.CreateSpan(ref contentHeader, 1)));
            EC1.SEHeader((byte*)&contentHeader, (uint)sizeof(ContentHeader), (uint)sizeof(ContentHeader));

            return new SQarFileStreamHandle(Stream, contentHeader, offset + (uint)sizeof(ContentHeader), contentHeader.CompressedSize);
        }

        return null;
    }

    public override void PopulateUniqueFileList(uint mountId, Dictionary<PathCode, FileInfo> fileList)
    {
        if (Info == null)
            return;

        for (uint i = 0; i < Info.FileList.LongLength; i++)
        {
            FHash hash = Info.FileList[i];

            ulong offset = (hash.Info >> 40) << Info.BlockSizeExp;
            Stream.Seek((long)offset, SeekOrigin.Begin);

            ContentHeader contentHeader = new ContentHeader();
            Stream.ReadExactly(MemoryMarshal.AsBytes(MemoryMarshal.CreateSpan(ref contentHeader, 1)));
            EC1.SEHeader((byte*)&contentHeader, (uint)sizeof(ContentHeader), (uint)sizeof(ContentHeader));

            fileList[contentHeader.Hash] = new FileInfo { MountId = mountId, Hash = hash };
        }
    }

    public override void Export(List<FileInfo> list)
    {
        if (Info == null)
            return;

        for (uint i = 0; i < list.Count; i++)
        {
            FHash hash = list[(int)i].Hash;

            uint offset = (uint)(hash.Info >> 40) << Info.BlockSizeExp;
            Stream.Seek((long)offset, SeekOrigin.Begin);

            ContentHeader contentHeader = new ContentHeader();
            Stream.ReadExactly(MemoryMarshal.AsBytes(MemoryMarshal.CreateSpan(ref contentHeader, 1)));
            EC1.SEHeader((byte*)&contentHeader, (uint)sizeof(ContentHeader), (uint)sizeof(ContentHeader));

            byte[] content = new byte[contentHeader.UncompressedSize];
            long contentStreamPos = Stream.Position;
            Stream.ReadExactly(content, 0, (int)contentHeader.CompressedSize);
            fixed (byte* contentPtr = content)
                EC1.SEContent(contentPtr, contentHeader.CompressedSize, (ulong)Math.Max(contentStreamPos - (offset + (uint)sizeof(ContentHeader)), 0), (uint)HashingBitConverter.PathCodeToUInt64(contentHeader.Hash), true);

            // This logic is implicit in the EXE and present in the engine cooking settings.
            // deflate pattern:.*\.fpk$ added.
            // deflate pattern:.*\.fpkd$ added.
            ulong writeSize = contentHeader.UncompressedSize;
            if (contentHeader.Hash.ExtCode is 2629 or 7594)
            {
                using MemoryStream compressedStream = new MemoryStream(content[..(int)contentHeader.CompressedSize]);
                using MemoryStream decompressedStream = new MemoryStream(content);
                using ZLibStream deflateStream = new ZLibStream(compressedStream, CompressionMode.Decompress);

                deflateStream.CopyTo(decompressedStream);
                writeSize = (ulong)decompressedStream.Length;
            }
            else if (contentHeader.Hash.ExtCode == 796)
            {
                fixed (byte* contentPtr = content)
                    Decrypter.Decrypt(contentPtr, contentHeader.CompressedSize, contentPtr, &writeSize);
            }

            string outPath = Path.Resolve(contentHeader.Hash);
            string? outDir = System.IO.Path.GetDirectoryName(outPath);
            if (!string.IsNullOrEmpty(outDir))
                Directory.CreateDirectory(outDir);
            Console.WriteLine($"Hash: {contentHeader.Hash} | US: {contentHeader.UncompressedSize} | CS: {contentHeader.CompressedSize} | WriteSize: {writeSize} | {outPath}");
            _ = File.WriteAllBytesAsync(outPath, content[..(int)writeSize]);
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

namespace Fox.FileSystem;

public abstract class MountPoint : IDisposable
{
    public string Name = "";
    public MountPointFlags Flags;
    protected Stream Stream;

    protected MountPoint(Stream stream, MountPointFlags flags)
    {
        Stream = stream;
        Flags = flags;
    }

    // Port of fox::fs::MountPoint::CreateWithPackFile.
    // Returns the existing registered mount if one with the same name is already
    // known (engine behavior: FindMountPoint short-circuits creation). Returns
    // null when the file does not exist or LoadInfo fails.
    public static MountPoint? CreateWithPackFile(string name, string path, MountPointFlags flags = MountPointFlags.None)
    {
        MountPoint? existing = FileSystem.FindMountPoint(name);
        if (existing != null)
            return existing;

        if (!File.Exists(path))
            return null;

        SecureQarFile mountPoint = new SecureQarFile(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read), flags);
        mountPoint.Name = name;
        if (mountPoint.LoadInfo())
        {
            FileSystem.InsertMountPoint(mountPoint);
            return mountPoint;
        }

        mountPoint.Dispose();
        return null;
    }

    public abstract MountPointIoHandle? Search(PathCode searchHash);

    public unsafe string? ReadStringData(string filename)
    {
        if (Search(new PathCode(filename)) is not MountPointIoHandle handle)
            return null;

        byte[] buffer = new byte[handle.GetSize()];
        if (!handle.Read(buffer))
            return null;

        ulong decryptedSize = 0;
        fixed (byte* ptr = buffer)
            decryptedSize = Decrypter.Decrypt(ptr, handle.GetSize(), ptr, &decryptedSize);

        return System.Text.Encoding.Latin1.GetString(buffer, 0, (int)decryptedSize);
    }

    public abstract void PopulateUniqueFileList(uint mountId, Dictionary<PathCode, FileInfo> fileList);

    public abstract void Export(List<FileInfo> list);

    public void Dispose()
    {
        FileSystem.EraseMountPoint(this.Name);
        Stream.Dispose();
    }
}

public abstract class MountPointIoHandle
{
    protected Stream Stream = Stream.Null;

    protected ulong Position;
    protected ulong Size;

    public ulong GetSize() => Size;
    public abstract bool Read(byte[] outData);
}

public struct FileInfo
{
    public uint MountId;
    public SecureQarFile.FHash Hash;
}

public struct MountPointInfo
{
    public MountPoint MountPoint;
    public uint ExtensionType;
    public bool UseFileMode;
}

public struct ChunkMountPointInfo
{
    public MountPoint MountPoint;
    public StrCode Label;
}

public struct LocationInfo
{
    public MountPoint? MountPoint;
    public MountPointIoHandle? MountPointIoHandle;
}

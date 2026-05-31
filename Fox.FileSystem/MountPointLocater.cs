namespace Fox.FileSystem;

// Port of fox::fs::impl::MountPointLocater (g_mplocater).
//
// Owns MediaRootPath (g_mplocater.MediaRootPath in the engine), the
// per-extension routing table (MountPointInfos), the loose-on-disk
// path-code tables (StandAloneAssets / PatchStandAloneAssets), and the
// optional <mp> name overrides discovered from foxpatch.dat
// (PatchMpType0Name / PatchMpType1Name).
//
// The engine also keeps a separate ChunkMountPointInfos vector that's only
// used for chunk-streaming bookkeeping; we collapse it into MountPointInfos
// since the unpacker doesn't care about which mounts came from <chunks> vs
// <qars>.
public static class MountPointLocater
{
    // g_mplocater.MediaRootPath — set by FileLocater.SetDataStrapName.
    public static string? MediaRootPath;

    public static readonly List<MountPointInfo> MountPointInfos = new List<MountPointInfo>();
    public static readonly List<ChunkMountPointInfo> ChunkMountPointInfos = new List<ChunkMountPointInfo>();

    // Sorted u64 lists of standalone-asset path codes (loose .dat files in
    // the data dir). StandAloneAssets is fed from <safiles> in foxfs.dat;
    // PatchStandAloneAssets is populated by FileLocater.LoadPatch(false).
    public static PathCode[] StandAloneAssets = Array.Empty<PathCode>();
    public static PathCode[] PatchStandAloneAssets = Array.Empty<PathCode>();

    // <mp type="0|1" name="..."/> entries from foxpatch.dat. Used by
    // FileLocater.GetPatchFileName when resolving patch types 2/3.
    public static string? PatchMpType0Name;
    public static string? PatchMpType1Name;

    // Port of MountPointLocater::GetManifestData. Opens chunk0.dat as the
    // "fmanifest" mount, locates foxfs.dat inside it, and returns the
    // decrypted XML string. Returns null if the mount or lookup fails.
    public static string? GetManifestXML()
    {
        using MountPoint? manifestMount = FileLocationManager.CreatePackMountPoint("fmanifest", "chunk0.dat", MountPointFlags.NeedResolveRealPath);
        if (manifestMount == null)
            return null;

        return manifestMount.ReadStringData("foxfs.dat");
    }

    // Port of MountPointLocater::CreateChunk(label, qar). Engine signature is
    // (path, label) but our port mirrors the call-site order in LoadManifest.
    public static MountPoint? CreateChunk(string label, string qarPath)
    {
        MountPoint? mp = FileLocationManager.CreatePackMountPoint(label, qarPath, MountPointFlags.NeedResolveRealPath);
        if (mp == null)
            return null;

        AddChunkMountPointInfo(mp, new StrCode(label));
        return mp;
    }

    public static MountPoint? FindMountPointByName(string name)
    {
        foreach (MountPointInfo info in MountPointInfos)
        {
            if (info.MountPoint.Name == name)
                return info.MountPoint;
        }
        return null;
    }

    public static void AddMountPointInfo(MountPoint mountPoint, uint extensionType, bool useFileMode)
    {
        MountPointInfos.Add(new MountPointInfo
        {
            MountPoint = mountPoint,
            ExtensionType = extensionType,
            UseFileMode = useFileMode
        });
    }

    public static void AddChunkMountPointInfo(MountPoint mountPoint, StrCode label)
    {
        ChunkMountPointInfos.Add(new ChunkMountPointInfo
        {
            MountPoint = mountPoint,
            Label = label
        });
    }

    public static void SetPatchStandAloneAssets(IEnumerable<PathCode> codes)
    {
        PathCode[] arr = codes.ToArray();
        Array.Sort(arr);
        PatchStandAloneAssets = arr;
    }
}

namespace Fox.FileSystem;

// Port of fox::fs::FileLocationManager. The engine treats this as a
// singleton; we use a static class because there's no need for instancing.
// Provides factories that turn (chunk name, patch type) into a concrete
// on-disk path and create mount points from those resolved paths.
// Root-path state (MediaRootPath / DataStrapRoot / PatchDataName) lives in
// MountPointLocater / FileLocater; ResetMediaRootName delegates to
// FileLocater.SetDataStrapName.
//
// Mount-point registration (FindMountPoint / InsertMountPoint / EraseMountPoint
// and the three registries they manage) lives in FileSystem.
public static class FileLocationManager
{
    // Port of fox::fs::FileLocationManager::ResetMediaRootName. Delegates to
    // FileLocater.SetDataStrapName which owns the path-state globals.
    public static void ResetMediaRootName(string? moduleFileName)
    {
        FileLocater.SetDataStrapName(null, System.IO.Path.GetDirectoryName(moduleFileName), null);
    }

    // Port of FileLocationManager::CreatePackMountPoint(name, path, tags, flags).
    // flags controls which registry the mount is inserted into via InsertMountPoint.
    // When NeedResolveRealPath is set, path is a bare chunk name and is resolved
    // to a full on-disk path via GetChunkFileName before calling CreateWithPackFile.
    public static MountPoint? CreatePackMountPoint(string name, string path, MountPointFlags flags)
    {
        if ((flags & MountPointFlags.NeedResolveRealPath) != 0)
            path = FileLocater.GetChunkFileName(path);

        return MountPoint.CreateWithPackFile(name, path, flags);
    }

    public const int PatchMountPointCount = 2;

    // Port of fox::fs::MountPoint::CreatePatchMountPoints (the FsModule::Init
    // variant). Mounts up to count patch chunk archives: "patch0" = 00.dat,
    // "patch1" = PatchMpType0Name. Default count=2 mounts both slots.
    public static int CreatePatchChunkMountPoints(bool useDefaultDatastrap, List<MountPoint>? mountPoints, int count)
    {
        return CreatePatchMountPoints("patch", mountPoints, new int[PatchMountPointCount] { 0, 2 }, new MountPointFlags[PatchMountPointCount] { MountPointFlags.None, MountPointFlags.DynamicPatch }, useDefaultDatastrap, count);
    }

    // Port of FileLocationManager::CreatePatchTextureMountPoints.
    // Mounts the patch texture archives under "texpatch":
    //   texpatch0 = 01.dat (type 1), texpatch1 = PatchMpType1Name (type 3).
    // Called by TextureFileSpooler::SetArchiveMountPoints before DLC texture mounts.
    public static int CreatePatchTextureMountPoints(List<MountPoint>? mountPoints, int count)
    {
        return CreatePatchMountPoints("texpatch", mountPoints, new int[PatchMountPointCount] { 1, 3 }, new MountPointFlags[PatchMountPointCount] { MountPointFlags.None, MountPointFlags.DynamicPatch }, false, count);
    }

    // Port of FileLocationManager::CreatePatchMountPoints. Iterates patch
    // "slots" under <MediaRoot>/<DataStrap>/0/. Returns the actual mounts
    // created (engine returns a count via outparam).
    //
    // patchTypes and slotFlags are parallel arrays; slotFlags are OR'd with
    // MountPointFlags.Patch for each slot. count limits how many slots are
    // attempted. useDefaultDatastrap picks between the master and patch data-strap dirs.
    private static int CreatePatchMountPoints(string name, List<MountPoint>? mountPoints, int[] patchTypes, MountPointFlags[] slotFlags, bool useDefaultDatastrap, int count)
    {
        if (mountPoints == null || count >= patchTypes.Length)
            count = patchTypes.Length;

        int addedCount = 0;
        for (int i = 0; i < count; i++)
        {
            string? fileName = FileLocater.GetPatchFileName(patchTypes[i]);
            if (fileName == null)
                continue;

            string nativePath = GetPatchNativePath(fileName, useDefaultDatastrap);
            string mountName = $"{name}{i}";

            MountPoint? mp = CreatePackMountPoint(mountName, nativePath, MountPointFlags.Patch | slotFlags[i]);
            if (mp != null)
            {
                mountPoints?.Add(mp);
                addedCount++;
            }
        }

        return addedCount;
    }

    // Port of FileLocationManager::GetPatchNativePath.
    // useDefaultDatastrap=true  → standalone ("master"); uses GetChunkFileName(null, "master").
    // useDefaultDatastrap=false → chunks (PatchDataName if set); uses GetChunkFileName with
    //                             GetDataStrapName(true).
    // Both cases append "0\<fileName>" to the strap-resolved base directory.
    public static string GetPatchNativePath(string fileName, bool usePatch)
    {
        string strap = usePatch ? "master" : FileLocater.GetDataStrapName(true);
        string baseDir = FileLocater.GetChunkFileName(null, strap);
        return $"{baseDir}0{System.IO.Path.DirectorySeparatorChar}{fileName}";
    }

    // Port of FUN_14004d1b0 (unnamed in Ghidra). Resolves the base path for
    // DLC mount creation, keyed on type:
    //   0/1/2 → MediaRootPath (game install root)
    //   3/4   → "<MediaRoot><DataStrap>\1\" (DLC archive base directory)
    //   5     → patch root path (GetPatchRootPath() — always "" on Windows)
    public static string GetDlcRootPath(int type)
    {
        if (type == 3 || type == 4)
            return $"{FileLocater.GetChunkFileName(null)}1{System.IO.Path.DirectorySeparatorChar}";
        if (type == 5)
            return "";
        return MountPointLocater.MediaRootPath ?? "";
    }

    // Port of FileLocationManager::CreateDlcMountPoint.
    // Finds the DLC entry by name in DlcInfo and, if IsEmbed, mounts
    // <DlcBase><name>\0\<patchFile> as "dlc_<name>_<asset|tex>" with the Dlc
    // flag. CreatePackMountPoint → CreateWithPackFile handles the duplicate
    // check via FindMountPoint.
    public static MountPoint? CreateDlcMountPoint(string name, bool isTex)
    {
        foreach (DlcInfo info in FileLocater.PatchInfo.DlcInfo)
        {
            if (info.Name != name || !info.IsEmbed)
                continue;

            string mountName = $"dlc_{name}_{(isTex ? "tex" : "asset")}";

            string? patchFileName = FileLocater.GetPatchFileName(isTex ? 1 : 0);
            if (patchFileName == null)
                return null;

            string path = $"{GetDlcRootPath(3)}{name}{System.IO.Path.DirectorySeparatorChar}0{System.IO.Path.DirectorySeparatorChar}{patchFileName}";
            return CreatePackMountPoint(mountName, path, MountPointFlags.Dlc);
        }
        return null;
    }

    // Port of FileLocationManager::CreateDlcUpdateMountPoint.
    // Finds the DLC entry by name in DlcUpdateInfo and, if IsUpdate, mounts
    // <DlcBase><name>\<DataStrap>\0\<patchFile> as "dlcpatch_<name>_<asset|tex>".
    public static MountPoint? CreateDlcUpdateMountPoint(string name, bool isTex)
    {
        foreach (DlcInfo info in FileLocater.PatchInfo.DlcUpdateInfo)
        {
            if (info.Name != name || !info.IsUpdate)
                continue;

            string mountName = $"dlcpatch_{name}_{(isTex ? "tex" : "asset")}";

            string? patchFileName = FileLocater.GetPatchFileName(isTex ? 1 : 0);
            if (patchFileName == null)
                return null;

            string dataStrap = FileLocater.GetDataStrapName(true);
            string path = $"{GetDlcRootPath(3)}{name}{System.IO.Path.DirectorySeparatorChar}{dataStrap}{System.IO.Path.DirectorySeparatorChar}0{System.IO.Path.DirectorySeparatorChar}{patchFileName}";
            return CreatePackMountPoint(mountName, path, MountPointFlags.Dlc);
        }
        return null;
    }

    // Port of FileLocationManager::CreateDlcChunkMountPoints.
    // Mounts the asset archives (isTex=false) for every DLC update entry then
    // every DLC embed entry. Called once after FileLocater.CreateInstance() has
    // populated PatchInfo.
    public static void CreateDlcChunkMountPoints()
    {
        foreach (DlcInfo info in FileLocater.PatchInfo.DlcUpdateInfo)
            CreateDlcUpdateMountPoint(info.Name, false);

        foreach (DlcInfo info in FileLocater.PatchInfo.DlcInfo)
            CreateDlcMountPoint(info.Name, false);
    }

    // Port of FileLocationManager::CreateDlcTextureMountPoints.
    // Identical structure to CreateDlcChunkMountPoints but mounts the texture
    // archives (isTex=true) — "dlc_<name>_tex" / "dlcpatch_<name>_tex".
    public static void CreateDlcTextureMountPoints()
    {
        foreach (DlcInfo info in FileLocater.PatchInfo.DlcUpdateInfo)
            CreateDlcUpdateMountPoint(info.Name, true);

        foreach (DlcInfo info in FileLocater.PatchInfo.DlcInfo)
            CreateDlcMountPoint(info.Name, true);
    }
}

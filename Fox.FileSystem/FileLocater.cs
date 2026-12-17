using System.Xml;

namespace Fox.FileSystem;

// Port of fox::fs::impl::FileLocater (g_filelocater).
//
// Owns the standalone globals g_datastraproot and g_patchdataname (DataStrapRoot /
// PatchDataName) and SetDataStrapName — the engine sets these via
// FileLocationManager::ResetMediaRootName which calls SetDataStrapName.
// MediaRootPath (g_mplocater.MediaRootPath) lives in MountPointLocater.
//
// Engine entry point: CreateInstance() runs LoadManifest() then LoadPatch
// twice (true/false). LoadManifest reads foxfs.dat out of chunk0.dat and
// populates the chunk/qars/safiles tables. LoadPatch reads foxpatch.dat out
// of the patch container and populates the <patch>/<mp>/<dlcs> metadata
// (pass 1) or the <safiles> patch-standalone-asset table (pass 2).
public static class FileLocater
{
    // g_datastraproot — default data-strap directory name ("master").
    public static string DataStrapRoot = "master";

    // g_patchdataname — set from foxpatch.dat when a patch strap is active.
    public static string? PatchDataName;

    public static readonly PatchInfo PatchInfo = new PatchInfo();
    public static int LayoutVersion = 100;
    public static int LayoutLocater;

    // Port of fox::fs::impl::FileLocater::SetDataStrapName. Called by
    // FileLocationManager.ResetMediaRootName. Sets MediaRootPath on g_mplocater,
    // g_datastraproot, and g_patchdataname.
    public static void SetDataStrapName(string? dataStrapRoot, string? mediaRootPath, string? patchDataName)
    {
        if (dataStrapRoot != null)
            DataStrapRoot = dataStrapRoot;

        if (mediaRootPath != null)
        {
            MountPointLocater.MediaRootPath = mediaRootPath;
            if (!System.IO.Path.EndsInDirectorySeparator(MountPointLocater.MediaRootPath))
                MountPointLocater.MediaRootPath += System.IO.Path.DirectorySeparatorChar;
        }

        PatchDataName = patchDataName;
    }

    // Port of fox::fs::impl::FileLocater::CreateInstance.
    public static void CreateInstance()
    {
        LoadManifest();
        LoadPatch(true);
        LoadPatch(false);
    }

    // Port of fox::fs::impl::FileLocater::GetDataStrapName. Returns the patch
    // data-strap name when usePatch is true and one is set, else the default.
    public static string GetDataStrapName(bool usePatch)
    {
        if (usePatch && PatchDataName != null)
            return PatchDataName;
        return DataStrapRoot;
    }

    // Port of fox::fs::impl::FileLocater::GetChunkFileName (3-arg overload).
    // Uses dataStrapOverride in place of DataStrapRoot when non-null.
    // With chunkName null, returns "<MediaRoot><strap>\\".
    public static string GetChunkFileName(string? chunkName, string? dataStrapOverride = null)
    {
        string strap = dataStrapOverride ?? DataStrapRoot;
        string basePath = $"{MountPointLocater.MediaRootPath}{strap}{System.IO.Path.DirectorySeparatorChar}";
        return chunkName != null ? basePath + chunkName : basePath;
    }

    // Port of fox::fs::impl::FileLocater::GetPatchFileName(_ImagePatchType).
    // Types 2/3 only resolve once foxpatch.dat has been read (they pull from
    // MountPointLocater.PatchMpType0Name / PatchMpType1Name).
    public static string? GetPatchFileName(int type)
    {
        return type switch
        {
            0 or 4 => "00.dat",
            1 or 5 => "01.dat",
            2 => string.IsNullOrEmpty(MountPointLocater.PatchMpType0Name) ? null : MountPointLocater.PatchMpType0Name,
            3 => string.IsNullOrEmpty(MountPointLocater.PatchMpType1Name) ? null : MountPointLocater.PatchMpType1Name,
            _ => null,
        };
    }

    private const uint QARFileExt = 0xef;

    // Port of fox::fs::impl::FileLocaterImpl<1>::Locate. Resolves a path code
    // to either a mount-point entry (info.MountPoint / MountPointIoHandle) or
    // a loose-on-disk path (returned via `location`). The two output channels
    // are mutually exclusive — exactly one is populated when the function
    // returns true.
    public static bool Locate(PathCode pathCode, ref LocationInfo info, out string? location)
    {
        location = null;
        if (pathCode == 0)
            return false;

        // Patch loose-files override base files entirely.
        if (Array.BinarySearch(MountPointLocater.PatchStandAloneAssets, pathCode) >= 0)
        {
            location = PatchFormatLocation(pathCode);
            return true;
        }

        uint extensionType = pathCode.ExtCode;

        if (extensionType != QARFileExt)
        {
            if (Array.BinarySearch(MountPointLocater.StandAloneAssets, pathCode) >= 0)
            {
                location = FormatLocation(pathCode);
                return true;
            }

            foreach (MountPointInfo mpi in MountPointLocater.MountPointInfos)
            {
                if (mpi.ExtensionType == extensionType)
                {
                    info.MountPoint = mpi.MountPoint;
                    return true;
                }
            }

            // Fallback: walk every mount and ask it whether the file exists.
            // Mirrors MountPointLocater::GetChunkMountPoint.
            foreach (MountPointInfo mpi in MountPointLocater.MountPointInfos)
            {
                if (mpi.MountPoint.Search(pathCode) is MountPointIoHandle handle)
                {
                    info.MountPoint = mpi.MountPoint;
                    info.MountPointIoHandle = handle;
                    return true;
                }
            }

            return false;
        }

        // ext == "qar": always loose on disk.
        location = FormatLocation(pathCode);
        return true;
    }

    // Port of fox::fs::impl::FileLocaterImpl<1>::FormatLocation.
    // Resolves a base standalone-asset path code to its on-disk location under
    // the main data-strap directory.
    public static string FormatLocation(PathCode pathCode) => GetChunkFileName($"{pathCode.ToString()[2..]}.dat");

    // Port of fox::fs::impl::FileLocaterImpl<2>::FormatLocation.
    // Resolves a patch standalone-asset path code to its on-disk location under
    // the patch strap's 0\data\ subdirectory.
    public static string PatchFormatLocation(PathCode pathCode) => FileLocationManager.GetPatchNativePath($"data{System.IO.Path.DirectorySeparatorChar}{pathCode.ToString()[2..]}.dat", false);

    // Port of fox::fs::impl::FileLocater::LoadManifest.
    private static void LoadManifest()
    {
        string? manifestXml = MountPointLocater.GetManifestXML();
        if (string.IsNullOrEmpty(manifestXml))
            return;

        XmlDocument doc = new XmlDocument();
        doc.LoadXml(manifestXml);

        XmlElement? root = doc.DocumentElement;
        if (root == null)
            return;

        XmlNode? chunksNode = root["chunks"];
        if (chunksNode != null)
        {
            foreach (XmlNode chunk in chunksNode.ChildNodes)
            {
                if (chunk.Name != "chunk") continue;
                if (chunk.Attributes?["label"]?.Value is not string label) continue;
                if (chunk.Attributes["qar"]?.Value is not string qar) continue;

                MountPointLocater.CreateChunk(label, qar);

                if (chunk.Attributes["textures"]?.Value is string texturesPath)
                    FileLocationManager.CreatePackMountPoint(texturesPath, texturesPath, MountPointFlags.NeedResolveRealPath);
            }
        }

        // <qars> binds extensions to existing chunk mounts (or creates new
        // pack mounts by name). Each <qar ext="N" name="X" filemode="N"/>
        // appends a MountPointInfo so Locate() can route a pathCode whose
        // `pathCode >> 0x33 == ext` directly to the named mount without
        // scanning every chunk.
        XmlNode? qarsNode = root["qars"];
        if (qarsNode != null)
        {
            foreach (XmlNode qar in qarsNode.ChildNodes)
            {
                if (qar.Name != "qar") continue;
                if (qar.Attributes?["name"]?.Value is not string qarName) continue;

                uint ext = 0;
                if (qar.Attributes["ext"]?.Value is string extStr)
                    uint.TryParse(extStr, out ext);

                bool useFileMode = false;
                if (qar.Attributes["filemode"]?.Value is string fileModeStr
                    && int.TryParse(fileModeStr, out int fileMode))
                    useFileMode = fileMode != 0;

                MountPoint? mountPoint = MountPointLocater.FindMountPointByName(qarName);
                if (mountPoint == null)
                {
                    mountPoint = FileLocationManager.CreatePackMountPoint(qarName, qarName, MountPointFlags.NeedResolveRealPath);
                    if (mountPoint == null) continue;
                }

                MountPointLocater.AddMountPointInfo(mountPoint, ext, useFileMode);
            }
        }

        // <safiles> lists path codes that live loose on disk rather than inside
        // any qar. The engine accepts any child element name here, so we walk
        // all children regardless of tag.
        XmlNode? safilesNode = root["safiles"];
        if (safilesNode != null)
        {
            List<PathCode> saCodes = new List<PathCode>();
            foreach (XmlNode sa in safilesNode.ChildNodes)
            {
                if (sa.Attributes?["code"]?.Value is string codeStr
                    && ulong.TryParse(codeStr, out ulong code))
                    saCodes.Add(HashingBitConverter.ToPathCode(code));
            }
            PathCode[] sorted = saCodes.ToArray();
            Array.Sort(sorted);
            MountPointLocater.StandAloneAssets = sorted;
        }
    }

    // Port of fox::fs::impl::FileLocater::LoadPatch.
    //
    // Mounts master\\0\\00.dat as a patch container (slot 0 only —
    // MountPoint::CreatePatchMountPoints is called with handleCount=1,
    // mountPointCount=1). Inside it, reads foxpatch.dat and parses the XML.
    //
    // The engine runs this twice: first with isNotStandalone=true to populate the
    // patch metadata (PatchInfo + PatchMpType{0,1}Name + DLC info), then
    // with isNotStandalone=false to populate the standalone-asset override table.
    private static void LoadPatch(bool isNotStandalone)
    {
        List<MountPoint> patchMounts = new List<MountPoint>(FileLocationManager.PatchMountPointCount);
        FileLocationManager.CreatePatchChunkMountPoints(isNotStandalone, patchMounts, 1);
        if (patchMounts.Count == 0)
            return;

        MountPoint container = patchMounts[0];
        string? patchXml = container.ReadStringData("foxpatch.dat");
        container.Dispose();

        // The engine destroys the mount immediately after reading; we leave
        // it in PatchMountPoints for the unpacker to extract from later.
        if (string.IsNullOrEmpty(patchXml))
            return;

        XmlDocument doc = new XmlDocument();
        doc.LoadXml(patchXml);

        XmlElement? root = doc.DocumentElement;
        if (root == null)
            return;

        static int intAttr(XmlNode node, string name)
        {
            if (node.Attributes?[name]?.Value is string s && int.TryParse(s, out int v))
                return v;
            return 0;
        }

        if (isNotStandalone)
        {
            XmlNode? patch = root["patch"];
            if (patch != null)
            {
                if (patch.Attributes?["guid"]?.Value is string guid)
                    PatchInfo.PatchGUID = guid;
                if (patch.Attributes?["version"]?.Value is string versionStr
                    && int.TryParse(versionStr, out int version))
                    PatchInfo.PatchVersion = version;

                foreach (XmlNode mp in patch.ChildNodes)
                {
                    if (mp.Name != "mp") continue;
                    if (mp.Attributes?["name"]?.Value is not string mpName) continue;
                    if (mp.Attributes["type"]?.Value is not string typeStr
                        || !int.TryParse(typeStr, out int type)) continue;

                    if (type == 0) MountPointLocater.PatchMpType0Name = mpName;
                    else if (type == 1) MountPointLocater.PatchMpType1Name = mpName;
                }
            }

            // <dlcs><dlc content_id="..." name="..." update="N" addon="N" embed="N"
            //   publisher_offering_id="..." offer_id="..."/></dlcs>
            XmlNode? dlcs = root["dlcs"];
            if (dlcs != null)
            {
                PatchInfo.DlcInfo.Clear();
                PatchInfo.DlcUpdateInfo.Clear();

                foreach (XmlNode dlc in dlcs.ChildNodes)
                {
                    if (dlc.Attributes?["content_id"]?.Value is not string contentId) continue;
                    if (dlc.Attributes["name"]?.Value is not string name) continue;

                    bool isUpdate = intAttr(dlc, "update") != 0;
                    int addon = intAttr(dlc, "addon");
                    int embed = intAttr(dlc, "embed");

                    DlcInfo info = new DlcInfo
                    {
                        ContentId = contentId,
                        Name = name,
                        OfferId = dlc.Attributes["offer_id"]?.Value ?? "",
                        PublisherOfferingId = dlc.Attributes["publisher_offering_id"]?.Value ?? "",
                        IsUpdate = isUpdate,
                    };

                    // Engine's branching: addon != 0 OR embed != 0 → DlcInfo list
                    // (with IsEmbed=true for embed branch); else → DlcUpdateInfo.
                    if (addon != 0)
                    {
                        info.IsEmbed = false;
                        PatchInfo.DlcInfo.Add(info);
                    }
                    else if (embed != 0)
                    {
                        info.IsEmbed = true;
                        PatchInfo.DlcInfo.Add(info);
                    }
                    else
                    {
                        PatchInfo.DlcUpdateInfo.Add(info);
                    }
                }
            }
        }
        else
        {
            XmlNode? safiles = root["safiles"];
            if (safiles != null)
            {
                List<PathCode> codes = new List<PathCode>();
                foreach (XmlNode elem in safiles.ChildNodes)
                {
                    if (elem.Attributes?["code"]?.Value is string codeStr
                        && ulong.TryParse(codeStr, out ulong code))
                        codes.Add(HashingBitConverter.ToPathCode(code));
                }
                MountPointLocater.SetPatchStandAloneAssets(codes);
            }
        }
    }

}

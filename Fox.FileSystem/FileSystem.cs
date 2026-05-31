using Fox.AssetSystem;

namespace Fox.FileSystem;

[Flags]
public enum MountPointFlags
{
    None                = 0,
    Patch               = 1 << 0,
    Dlc                 = 1 << 1,
    NeedResolveRealPath = 1 << 2,
    // Bit 8: dynamically-named patch mounts (types 2/3 resolved from foxpatch.dat).
    // CompareMountPoint scores these 0, before ordinary Patch mounts (score 1).
    DynamicPatch             = 1 << 8,
}

// Port of the fox::fs::`anonymous_namespace' globals and their three managing
// functions. The engine keeps these in an anonymous namespace inside the
// FileSystem translation unit; we use a dedicated static class.
//
//   s_patchMountPoints — vector<MountPoint*>             (Patch flag)
//   s_dlcMountPoints   — map<KernelString, MountPoint*>  (Dlc flag)
//   s_mountPoints      — map<KernelString, MountPoint*>  (no flag)
//
// All three are keyed on mount-point name.  InsertMountPoint routes to the
// correct container based on MountPointFlags; FindMountPoint searches them in
// priority order (patch → dlc → regular); EraseMountPoint removes from
// whichever container holds the name.
//
// fox::fs namespace free functions (GetRealPathWithLevel, GetDefaultAssetLevel)
// are also hosted here as static members.
public static class FileSystem
{
    // s_patchMountPoints
    public static readonly List<MountPoint> PatchMountPoints = new();

    // s_dlcMountPoints
    public static readonly SortedDictionary<string, MountPoint> DlcMountPoints = new();

    // s_mountPoints
    public static readonly SortedDictionary<string, MountPoint> MountPoints = new();

    // Port of fox::fs::`anonymous_namespace'::FindMountPoint.
    public static MountPoint? FindMountPoint(string name)
    {
        foreach (MountPoint mp in PatchMountPoints)
            if (mp.Name == name) return mp;

        if (DlcMountPoints.TryGetValue(name, out MountPoint? dlcMp))
            return dlcMp;

        if (MountPoints.TryGetValue(name, out MountPoint? regularMp))
            return regularMp;

        return null;
    }

    // Port of fox::fs::`anonymous_namespace'::InsertMountPoint.
    // After inserting a patch mount, re-sorts PatchMountPoints using the same
    // order as fox::fs::`anonymous_namespace'::CompareMountPoint.
    public static void InsertMountPoint(MountPoint mp)
    {
        if ((mp.Flags & MountPointFlags.Dlc) != 0)
            DlcMountPoints[mp.Name] = mp;
        else if ((mp.Flags & MountPointFlags.Patch) != 0)
        {
            PatchMountPoints.Add(mp);
            PatchMountPoints.Sort(CompareMountPoint);
        }
        else
            MountPoints[mp.Name] = mp;
    }

    // Port of fox::fs::`anonymous_namespace'::CompareMountPoint.
    // Dynamic-flagged mounts score 0; ordinary Patch mounts score 1;
    // all others score 1000. Lower score sorts first.
    private static int CompareMountPoint(MountPoint a, MountPoint b)
    {
        return MountPointScore(a).CompareTo(MountPointScore(b));
    }

    private static int MountPointScore(MountPoint mp)
    {
        if ((mp.Flags & MountPointFlags.DynamicPatch) != 0) return 0;
        if ((mp.Flags & MountPointFlags.Patch) != 0) return 1;
        return 1000;
    }

    // Port of fox::fs::`anonymous_namespace'::EraseMountPoint.
    public static void EraseMountPoint(string name)
    {
        for (int i = 0; i < PatchMountPoints.Count; i++)
        {
            if (PatchMountPoints[i].Name == name)
            {
                PatchMountPoints.RemoveAt(i);
                return;
            }
        }
        if (!DlcMountPoints.Remove(name))
            MountPoints.Remove(name);
    }

    // Port of fox::fs::GetRealPathWithLevel(outPath, vpath, levelStr, skipCategories).
    // Builds a native path from an /Assets vpath:
    //   rootDir + GetProjectRootPath(project) + "/" + level
    //   + directoryPortion + [targetDir/] + [languageDir/] + fileName
    //
    // Returns a non-zero ErrorCode if vpath does not start with "/Assets".
    public static ErrorCode GetRealPathWithLevel(
        ref string outPath,
        string vpath,
        string level,
        uint skipCategories)
    {
        if (!vpath.StartsWith("/Assets", StringComparison.Ordinal))
        {
            outPath = vpath;
            return new ErrorCode(-1);
        }

        int prefixLen = Path.VirtualPathPrefix.Length; // 8  ("/Assets/")
        string rootDir = GetRootDirectoryName();

        if (vpath.Length <= prefixLen)
        {
            outPath = rootDir;
            return new ErrorCode(0);
        }

        // Extract project name: the path component between "/Assets/" and the next '/'.
        int slashPos = vpath.IndexOf('/', prefixLen);

        string project;
        if (slashPos < 0)
        {
            // vpath = "/Assets/<project>" with no trailing slash.
            project = vpath[prefixLen..];
            outPath = rootDir + GetProjectRootPath(project);
            return new ErrorCode(0);
        }

        project = vpath[prefixLen..slashPos];
        string sb = rootDir + GetProjectRootPath(project) + "/";

        // Append the level string.
        if (string.IsNullOrEmpty(level))
        {
            string inferredLevel = string.Empty;
            GetAssetLevelFromVirtualPath(ref inferredLevel, vpath);
            sb += inferredLevel;
        }
        else
            sb += level;

        // Find the filename start and extension positions.
        int dotPos       = vpath.LastIndexOf('.');
        int lastSlashPos = vpath.LastIndexOf('/');

        if (dotPos < 0)
        {
            // No extension: append the rest of the path after the project slash.
            outPath = sb + vpath[slashPos..];
            return new ErrorCode(0);
        }

        if (lastSlashPos < 0)
        {
            outPath = string.Empty;
            return new ErrorCode(-1);
        }

        int fileNameStart = lastSlashPos + 1;

        // Append the directory portion between the project slash and the filename.
        if (slashPos < fileNameStart)
            sb += vpath[slashPos..fileNameStart];

        // Extension (without leading dot).
        string ext = dotPos + 1 < vpath.Length ? vpath[(dotPos + 1)..] : string.Empty;

        uint catFlag = PathConfiguration.GetCategoryFlag(ext);

        // Target-subdirectory insertion (bit 0, e.g. "#windx11/").
        if ((catFlag & 1) != 0 && (skipCategories & 1) == 0)
        {
            string targetDir = PathConfiguration.GetTargetDirectory(ext);
            if (targetDir.Length > 0)
                sb += targetDir + "/";
        }

        // Language-subdirectory insertion (bit 1, e.g. "jpn/").
        if ((catFlag & 2) != 0 && (skipCategories & 2) == 0)
        {
            string langDir = PathConfiguration.GetLanguageDirectory(ext);
            if (langDir.Length > 0)
                sb += langDir + "/";
        }

        // Append filename (from fileNameStart to end of vpath).
        sb += vpath[fileNameStart..];

        outPath = sb;
        return new ErrorCode(0);
    }

    // s_assetLevelNames: 7-entry level-name table indexed by the g_defaultAssetLevel uint.
    // Index 0 ("none") is the sentinel: GetDefaultAssetLevel returns empty when g_defaultAssetLevel is 0.
    private static readonly string[] AssetLevelNames = { "none", "convert", "develop", "release", "workspace", "public", "all" };

    // fox::fs::`anonymous_namespace'::g_defaultAssetLevel — index into AssetLevelNames; 0 = unset.
    private static uint DefaultAssetLevel = 0;

    // fox::fs::`anonymous_namespace'::g_defaultAssetLevelName — statically initialized to "release".
    private static readonly string DefaultAssetLevelName = "release";

    // Port of fox::fs::SetDefaultAssetLevel(char const*).
    // Converts the level name to its s_assetLevelNames index and stores it.
    public static void SetDefaultAssetLevel(string levelName) => DefaultAssetLevel = GetAssetLevel(levelName);

    // Port of fox::fs::SetDefaultAssetLevel(int).
    public static void SetDefaultAssetLevel(int level) => DefaultAssetLevel = (uint)level;

    // Port of fox::fs::GetDefaultAssetLevel.
    // Returns empty when g_defaultAssetLevel is 0 (unset); otherwise
    // returns s_assetLevelNames[g_defaultAssetLevel].
    public static string GetDefaultAssetLevel()
    {
        if (DefaultAssetLevel == 0) return string.Empty;
        return GetAssetLevelName(DefaultAssetLevel);
    }

    // Port of fox::fs::GetAssetLevel(KernelString const&) — name → index.
    // Searches s_assetLevelNames linearly; returns 0 (sentinel) when not found.
    public static uint GetAssetLevel(string level)
    {
        for (uint i = 0; i < (uint)AssetLevelNames.Length; i++)
            if (AssetLevelNames[i] == level)
                return i;
                
        return 0;
    }

    // Port of fox::fs::GetAssetLevelName.
    // Returns s_assetLevelNames[level], clamped to index 0 when level > 6.
    public static string GetAssetLevelName(uint level)
    {
        if (level > 6)
            level = 0;

        return AssetLevelNames[level];
    }

    // Port of fox::fs::GetAssetLevel(KernelString&, KernelString const& vpath).
    // In the shipped game this is a stub that always assigns "release".
    private static ErrorCode GetAssetLevel(ref string outLevel, string vpath)
    {
        outLevel = "release";
        return new ErrorCode(0);
    }

    // Port of fox::fs::GetAssetLevelFromVirtualPath.
    // For /Assets paths: resolves the level name via g_defaultAssetLevel, falling
    // back to GetAssetLevel(vpath) if unset, then to g_defaultAssetLevelName.
    // For non-/Assets paths: sets outLevel to g_defaultAssetLevelName, returns failure.
    public static ErrorCode GetAssetLevelFromVirtualPath(ref string outLevel, string vpath)
    {
        if (!PathImpl.IsAsset(vpath))
        {
            outLevel = DefaultAssetLevelName;
            return new ErrorCode(-1);
        }

        outLevel = GetDefaultAssetLevel();
        if (outLevel.Length == 0)
        {
            ErrorCode err = GetAssetLevel(ref outLevel, vpath);
            if (!err.IsSuccess)
                outLevel = DefaultAssetLevelName;
        }
        return new ErrorCode(0);
    }
    
    // Port of fox::fs::SetProjectRootPath.
    public static void SetProjectRootPath(string project, string root) => AssetSystem.AssetSystem.SetProjectRootPath(project, root);
    
    // Port of fox::fs::GetProjectRootPath.
    public static string GetProjectRootPath(string project) => AssetSystem.AssetSystem.GetProjectRootPath(project);
    
    // Port of fox::fs::SetRootDirectoryName.
    public static void SetRootDirectoryName(string name) => AssetSystem.AssetSystem.SetRootDirectoryName(name);

    // Port of fox::fs::GetRootDirectoryName.
    public static string GetRootDirectoryName() => AssetSystem.AssetSystem.GetRootDirectoryName();

    // fox::fs::impl::g_target
    internal static string Target = string.Empty;
    
    // fox::fs::impl::g_targetMap  (extension → target-subdirectory, e.g. "fpk" → "#windx11")
    internal static readonly Dictionary<string, string> TargetMap = new(StringComparer.Ordinal);

    // fox::fs::impl::g_language
    internal static string Language = string.Empty;
    
    // fox::fs::impl::g_languageMap (extension → language-subdirectory, e.g. "sbp" → "jpn")
    internal static readonly Dictionary<string, string> LanguageMap = 
        new(StringComparer.Ordinal)
        {
            { "jpn", "Jap" }, { "eng", "Eng" }, { "fre", "Fre" }, { "ita", "Ita" },
            { "deu", "Ger" }, { "spa", "Spa" }, { "por", "Por" }, { "rus", "Rus" },
            { "ara", "Ara" },
        };

    // fox::fs::impl::g_languageInverseMap (InitializeLanguageMap):
    private static readonly Dictionary<string, string> LanguageInverseMap =
        new(StringComparer.Ordinal)
        {
            { "Jap", "jpn" }, { "Eng", "eng" }, { "Fre", "fre" }, { "Ita", "ita" },
            { "Ger", "deu" }, { "Spa", "spa" }, { "Por", "por" }, { "Rus", "rus" },
            { "Ara", "ara" },
        };

    // fox::fs::impl::g_languageDirectoryMap (InitializeLanguageMap @ 140049f20):
    // language code → asset directory name stored in g_language.
    private static readonly Dictionary<string, string> LanguageDirectoryMap =
        new(StringComparer.Ordinal)
        {
            { "jpn", "#Jap" }, { "eng", "#Eng" }, { "fre", "#Fre" }, { "ita", "#Ita" },
            { "deu", "#Ger" }, { "spa", "#Spa" }, { "por", "#Por" }, { "rus", "#Rus" },
            { "ara", "#Ara" },
        };

    // g_languageDirectoryInverseMap — directory name → language code.
    private static readonly Dictionary<string, string> LanguageDirectoryInverseMap =
        new(StringComparer.Ordinal)
        {
            { "#Jap", "jpn" }, { "#Eng", "eng" }, { "#Fre", "fre" }, { "#Ita", "ita" },
            { "#Ger", "deu" }, { "#Spa", "spa" }, { "#Por", "por" }, { "#Rus", "rus" },
            { "#Ara", "ara" },
        };

    // fox::fs::impl::g_categoryMap
    // Extension → OR of CategoryFlag bits: bit 0 = Target, bit 1 = Language.
    internal static readonly Dictionary<string, uint> CategoryMap = new(StringComparer.Ordinal);

    // Port of fox::fs::`anonymous_namespace'::GetAssetLanguageDirectory.
    public static string GetAssetLanguageDirectory(string lang) => LanguageDirectoryMap.TryGetValue(lang, out string? dir) ? dir : lang;
    
    // Port of fox::fs::`anonymous_namespace'::GetLanguageFromAssetLanguageDirectory.
    public static string GetLanguageFromAssetLanguageDirectory(string dir) => LanguageDirectoryInverseMap.TryGetValue(dir, out string? lang) ? lang : dir;

    // Port of fox::fs::SetDefaultLanguage.
    // The engine also calls as::AsFile::SetDefaultLanguage; not needed here.
    public static void SetDefaultLanguage(string language)
    {
        string dir = GetAssetLanguageDirectory(language);
        PathConfiguration.SetDefaultLanguageDirectory(dir);
    }

    // Port of fox::fs::GetDefaultLanguage.
    public static string GetDefaultLanguage()
    {
        string dir = PathConfiguration.GetDefaultLanguageDirectory();
        return GetLanguageFromAssetLanguageDirectory(dir);
    }

    // Port of fox::fs::SetExtensionLanguage.
    // The engine also calls as::AsFile::SetExtensionLanguage; not needed here.
    public static void SetExtensionLanguage(string extension, string language)
    {
        string dir = GetAssetLanguageDirectory(language);
        PathConfiguration.SetLanguageDirectory(extension, dir);
    }

    // Port of fox::fs::GetExtensionLanguage.
    public static string GetExtensionLanguage(string extension)
    {
        string dir = PathConfiguration.GetLanguageDirectory(extension);
        return GetLanguageFromAssetLanguageDirectory(dir);
    }
}

namespace Fox.FileSystem;

// Port of fox::fs::PathConfiguration.
// Manages per-extension target/language directory overrides used during
// virtual-to-native path resolution, and the category-flag registry that
// controls which extensions get target- and language-subdirectory insertion.
public static class PathConfiguration
{
    // Port of fox::fs::PathConfiguration::SetDefaultTargetDirectory.
    public static void SetDefaultTargetDirectory(string target) => FileSystem.Target = target;

    // Port of fox::fs::PathConfiguration::SetTargetDirectory.
    // Passing an empty target removes the per-extension override; the empty-string
    // case in the engine removes the entry from g_targetMap via tree erase.
    public static void SetTargetDirectory(string ext, string target)
    {
        if (target.Length == 0)
            FileSystem.TargetMap.Remove(ext);  // This appears to be a bug - extension . not removed.
        else
            FileSystem.TargetMap[ext.TrimStart('.')] = target;
    }

    // Port of fox::fs::PathConfiguration::GetDefaultTargetDirectory.
    public static string GetDefaultTargetDirectory() => FileSystem.Target;

    // Port of fox::fs::PathConfiguration::GetTargetDirectory.
    public static string GetTargetDirectory(string ext)
    {
        return FileSystem.TargetMap.TryGetValue(ext, out string? target) ? target : GetDefaultTargetDirectory();
    }

    // Port of fox::fs::PathConfiguration::SetDefaultLanguageDirectory.
    public static void SetDefaultLanguageDirectory(string lang) => FileSystem.Language = lang;

    // Port of fox::fs::PathConfiguration::SetLanguageDirectory.
    public static void SetLanguageDirectory(string ext, string lang)
    {
        if (lang.Length == 0)
            FileSystem.LanguageMap.Remove(ext); // This appears to be a bug - extension . not removed.
        else
            FileSystem.LanguageMap[ext.TrimStart('.')] = lang;
    }

    // Port of fox::fs::PathConfiguration::GetDefaultLanguageDirectory.
    public static string GetDefaultLanguageDirectory() => FileSystem.Language;

    // Port of fox::fs::PathConfiguration::GetLanguageDirectory.
    public static string GetLanguageDirectory(string ext)
    {
        if (ext.Length == 0 || !FileSystem.LanguageMap.TryGetValue(ext.TrimStart('.'), out string? lang))
            return GetDefaultLanguageDirectory();
        else
            return lang; 
    }

    // Port of fox::fs::PathConfiguration::SetCategoryFlag.
    public static void SetCategoryFlag(string ext, uint flag)
    {
        FileSystem.CategoryMap[ext.TrimStart('.')] = flag;
    }

    // Port of fox::fs::PathConfiguration::GetCategoryFlag.
    // Returns 0 if the extension is unknown.
    public static uint GetCategoryFlag(string ext)
    {
        return FileSystem.CategoryMap.TryGetValue(ext.TrimStart('.'), out uint flag) ? flag : 0;
    }
}

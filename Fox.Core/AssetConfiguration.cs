using Fox.FileSystem;
using MoonSharp.Interpreter;

namespace Fox;

// Port of fox::AssetConfiguration.
// Provides the Lua-facing configuration API called by init.lua during engine boot.
public static class AssetConfiguration
{
    // fox::AssetConfiguration::s_language — language code passed by Lua ("jpn", "eng", ...).
    // Not the directory ("#Jap"); the directory is in PathConfiguration::g_language.
    private static string Language = string.Empty;

    // Port of fox::AssetConfiguration::SetLanguage.
    public static void SetLanguage(string lang)
    {
        FileSystem.FileSystem.SetDefaultLanguage(lang);

        Language = lang;
    }

    // Port of fox::AssetConfiguration::GetLanguage.
    public static string GetLanguage() => Language;
    
    // Port of AssetConfiguration::SetDefaultCategory.
    public static void SetDefaultCategory(string category, string value)
    {
        if (category != "Language")
            return;

        Language = value;
        FileSystem.FileSystem.SetDefaultLanguage(value);
    }

    // Port of AssetConfiguration::GetDefaultCategory.
    public static string GetDefaultCategory(string category)
    {
        if (category != "Language")
            return string.Empty;
            
        return FileSystem.FileSystem.GetDefaultLanguage();
    }

    // Port of AssetConfiguration::SetCategory.
    public static void SetCategory(string category, string value, Table extTable)
    {
        if (category != "Language")
            return;

        Language = value;

        //if (extTable != null)
        //{
            foreach (DynValue ext in extTable.Values)
            {
                if (ext.Type == DataType.String)
                {
                    FileSystem.FileSystem.SetExtensionLanguage(ext.String, value);
                }
            }
        //}
    }

    // Port of AssetConfiguration::SetDefaultTargetDirectory.
    public static void SetDefaultTargetDirectory(string target) => PathConfiguration.SetDefaultTargetDirectory(target);

    // Port of AssetConfiguration::SetTargetDirectory.
    public static void SetTargetDirectory(string ext, string target) => PathConfiguration.SetTargetDirectory(ext, target);

    // Port of AssetConfiguration::SetDefaultLanguageDirectory.
    public static void SetDefaultLanguageDirectory(string lang) => PathConfiguration.SetDefaultLanguageDirectory(lang);

    // Port of AssetConfiguration::SetLanguageDirectory.
    public static void SetLanguageDirectory(string ext, string lang) => PathConfiguration.SetLanguageDirectory(ext, lang);
    
    // Port of AssetConfiguration::RegisterExtensionInfo.
    // Accepted category strings: "Target" (bit 0), "Language" (bit 1).
    public static void RegisterExtensionInfo(Table table)
    {
        uint flags = 0;
        DynValue categories = table.Get("categories");
        if (categories.Type == DataType.Table)
        {
            foreach (DynValue category in categories.Table.Values)
            {
                if (category.Type == DataType.String)
                {
                    if (category.String == "Target")
                        flags |= 1;
                    else if (category.String == "Language")
                        flags |= 2;
                }
            }
        }
        
        DynValue extensions = table.Get("extensions");
        if (extensions.Type == DataType.Table)
        {
            foreach (DynValue ext in extensions.Table.Values)
            {
                if (ext.Type == DataType.String)
                {
                    PathConfiguration.SetCategoryFlag(ext.String, flags);
                }
            }
        }
    }

    // AssetConfiguration::GetConfigurationFromAssetManager.
    // Always returns false on PC release builds (the glue body is just lua_pushboolean(L,0)).
    public static bool GetConfigurationFromAssetManager(string key) => false;

    // fox::AssetConfiguration::s_groupLanguage
    private static Dictionary<string, string> GroupLanguage = new (StringComparer.Ordinal);
    
    // fox::AssetConfiguration::s_groupMap
    private static Dictionary<string, List<string>> GroupMap = new (StringComparer.Ordinal);

    // Port of fox::AssetConfiguration::SetLanguageGroupExtension.
    public static void SetLanguageGroupExtension(string group, Table extTable)
    {
        //if (extTable != null)
        //{
            List<string> extensions = new List<string>(extTable.Length);
            foreach (DynValue ext in extTable.Values)
            {
                if (ext.Type == DataType.String)
                {
                    extensions.Add(ext.String);
                }
            }
            GroupMap[group] = extensions;
        //}
    }

    // Port of fox::AssetConfiguration::SetGroupCurrentLanguage.
    public static void SetGroupCurrentLanguage(string group, string lang)
    {
        if (GroupMap.TryGetValue(group, out List<string> extList))
        {
            foreach (string ext in extList)
                FileSystem.FileSystem.SetExtensionLanguage(ext, lang);

            GroupLanguage[group] = lang;
        }
    }

    // Port of fox::AssetConfiguration::GetGroupCurrentLanguage.
    public static string GetGroupCurrentLanguage(string group)
    {
        return GroupLanguage.TryGetValue(group, out string? lang) ? lang : GetLanguage();
    }

    // fox::AssetConfiguration::IsDiscOrHddImage.
    // Always returns true on PC release builds (the glue body is just lua_pushboolean(L,1)).
    public static bool IsDiscOrHddImage() => true;
}

using MoonSharp.Interpreter;
using Fox.FileSystem;

namespace Fox;

// Sandboxed execution of init.lua via MoonSharp.
// Mirrors the MockFox approach: real AssetConfiguration, Fox, and PathMapper
// globals are wired to C# implementations; all other Fox Engine Lua globals
// (GrDaemon, Editor, Application, Game, …) return a catch-all mock that
// silently accepts any field access or call.
public static class LuaBootstrapper
{
    // Locates "init.lua" in the mounted archives via MountPoint.ReadStringData,
    // then executes it in the sandbox.  Searches in engine priority order:
    // patch mounts → DLC mounts → regular chunk mounts.
    public static bool Bootstrap()
    {
        string? initLua = FindLua("init.lua");
        if (initLua == null)
            return false;
        
        Execute(initLua);

        string? startLua = FindLua("Tpp/start.lua");
        if (initLua != null)
            Execute(initLua);

        return true;
    }

    private static string? FindLua(string path)
    {
        foreach (MountPoint mp in FileSystem.FileSystem.PatchMountPoints)
        {
            string? s = mp.ReadStringData(path);
            if (s != null) return s;
        }
        foreach (MountPoint mp in FileSystem.FileSystem.DlcMountPoints.Values)
        {
            string? s = mp.ReadStringData(path);
            if (s != null) return s;
        }
        foreach (MountPoint mp in FileSystem.FileSystem.MountPoints.Values)
        {
            string? s = mp.ReadStringData(path);
            if (s != null) return s;
        }
        return null;
    }

    // Executes Lua source in a sandboxed MoonSharp Script.
    public static void Execute(string lua)
    {
        Script script = new Script(CoreModules.Preset_SoftSandbox);

        // AssetConfiguration library.
        Table assetConfig = new Table(script);
        assetConfig["SetDefaultCategory"] = (Action<string, string>)AssetConfiguration.SetDefaultCategory;
        assetConfig["GetDefaultCategory"] = (Func<string, string>)AssetConfiguration.GetDefaultCategory;
        assetConfig["SetCategory"] = (Action<string, string, Table>)AssetConfiguration.SetCategory;
        assetConfig["SetDefaultTargetDirectory"] = (Action<string>)AssetConfiguration.SetDefaultTargetDirectory;
        assetConfig["SetTargetDirectory"] = (Action<string, string>)AssetConfiguration.SetTargetDirectory;
        assetConfig["SetDefaultLanguageDirectory"] = (Action<string>)AssetConfiguration.SetDefaultLanguageDirectory;
        assetConfig["SetLanguageDirectory"] = (Action<string, string>)AssetConfiguration.SetLanguageDirectory;
        // ...
        assetConfig["RegisterExtensionInfo"] = (Action<Table>)AssetConfiguration.RegisterExtensionInfo;
        // ...
        assetConfig["GetConfigurationFromAssetManager"] = (Func<string, bool>)AssetConfiguration.GetConfigurationFromAssetManager;
        assetConfig["SetLanguageGroupExtention"] = (Action<string, Table>)AssetConfiguration.SetLanguageGroupExtension;
        assetConfig["SetGroupCurrentLanguage"] = (Action<string, string>)AssetConfiguration.SetGroupCurrentLanguage;
        assetConfig["GetGroupCurrentLanguage"] = (Func<string, string>)AssetConfiguration.GetGroupCurrentLanguage;
        // ...
        assetConfig["IsDiscOrHddImage"]                 = (Func<bool>)AssetConfiguration.IsDiscOrHddImage;
        script.Globals["AssetConfiguration"] = assetConfig;

        // PathMapper library.
        Table pathMapper = new Table(script);
        pathMapper["Add"] = (Action<string, string>)PathMapper.Instance.Replace;
        script.Globals["PathMapper"] = pathMapper;

        // Install the sandbox environment, then run init.lua.
        script.DoString(SandboxScript);
        script.DoString(lua);
    }

    // Lua preamble executed before init.lua.
    //
    // Strategy: undefined globals stay nil (falsy) so every
    // "if GrDaemon then / if Editor then / if SubtitlesDaemon then" guard in
    // init.lua is silently skipped.  The two exceptions are Application and Game,
    // which init.lua calls unconditionally — those are pre-seeded as mock objects.
    //
    // Fox is given a __index fallback so Fox.ExportSerializeInfo() and similar
    // calls inside guarded blocks don't throw on field lookup.
    private const string SandboxScript = """
        local function make_mock()
            return setmetatable({}, {
                __index    = function() return make_mock() end,
                __call     = function() return make_mock() end,
                __newindex = function() end,
            })
        end

        Fox = setmetatable(
            { GetPlatformName = function() return "Windows" end },
            { __index = function() return make_mock() end }
        )
        
        TppGameSequence = setmetatable(
            { GetTargetArea = function() return "NorthAmericaEurope" end },
            { __index = function() return make_mock() end }
        )

        -- Application and Game are called unconditionally in init.lua regardless
        -- of platform/mode.  All other engine globals (GrDaemon, Editor, GrTools,
        -- SubtitlesDaemon, …) are intentionally absent so their if-guards skip.
        Application = make_mock()
        Game        = make_mock()
        """;
}

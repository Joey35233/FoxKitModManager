using Fox.FileIo;

namespace Fox.FileSystem;

// Port of fox::fs::Path static utilities.
// In the engine fox::fs::Path is a wrapper type around a PathImpl*; its static
// methods are the public API that delegates through PathImpl to fio::Path.
public static class Path
{
    // fox::fs::Path::VirtualPathPrefix() = "/Assets/"
    public const string VirtualPathPrefix = "/Assets/";

    // Port of fox::fs::Path::IsRooted(char const*).
    // The engine's static overload has the same body as FioPath.IsRooted
    // (it was inlined from fox::fio::Path::IsRooted). We restore the call.
    public static bool IsRooted(string path) => FileIo.Path.IsRooted(path);

    // Port of fox::fs::Path::SetAssetRootPath.
    // Called from Lua via AssetConfiguration.SetAssetRootDirectoryPath.
    // workingPathOverride is custom.
    public static void SetAssetRootPath(string rootPath, string? workingPathOverride = null)
    {
        StaticPaths.SetupRootPath(rootPath, workingPathOverride);
    }

    public static string GetDevelopmentHostWorkingPath() => StaticPaths.DevelopmentHostWorkingPath;

    // Port of fox::fs::Path::AddTrailingSeparator.
    // Delegates to PathImpl::AddTrailingSeparator.
    public static void AddTrailingSeparator(ref string path) => PathImpl.AddTrailingSeparator(ref path);

    // Port of fox::fs::Path::Combine(char const*).
    // Delegates to PathImpl::Combine.
    public static void Combine(ref string path, string other) => PathImpl.Combine(ref path, other);
    
    // Port of fox::fs::Path::ToNative.
    public static void ToNative(ref string path, uint level)
    {
        PathImpl.ToNative(ref path, level);
    }

    // Resolves a PathCode to a native filesystem path.
    // Calls PathCodeResolver.Resolve to get the vpath, then ToNative to convert it.
    public static string Resolve(PathCode code)
    {
        string vpath = PathCodeResolver.Resolve(code);
        ToNative(ref vpath, 0);
        return vpath;
    }
}

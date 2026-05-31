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
    public static void SetAssetRootPath(string rootPath)
    {
        StaticPaths.SetupRootPath(rootPath);
    }

    public static string GetDevelopmentHostWorkingPath() => StaticPaths.DevelopmentHostWorkingPath;

    // Port of fox::fs::Path::AddTrailingSeparator.
    // Delegates to PathImpl::AddTrailingSeparator.
    public static void AddTrailingSeparator(ref string path) => PathImpl.AddTrailingSeparator(ref path);

    // Port of fox::fs::Path::Combine(char const*).
    // Delegates to PathImpl::Combine.
    public static void Combine(ref string path, string other) => PathImpl.Combine(ref path, other);
}

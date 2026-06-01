using Fox.AssetSystem;
using Fox.FileIo;

namespace Fox.FileSystem;

// Port of fox::fs::StaticPaths.
// Stores the well-known path roots that the engine-wide path-resolution
// pipeline reads.  The engine keeps a single heap-allocated instance in
// g_staticpaths; we use a static class for the same effect.
//
// The static constructor mirrors StaticPaths::StaticPaths(), which hard-codes
// "z:/" as the bootstrap root and immediately calls SetupRootPath with it.
public static class StaticPaths
{
    // fox::fs::StaticPaths::AssetRootPath
    public static string AssetRootPath { get; private set; } = string.Empty;

    // fox::fs::StaticPaths::DevelopmentHostAssetRootPath
    public static string DevelopmentHostAssetRootPath { get; private set; } = string.Empty;

    // fox::fs::StaticPaths::CurrentRealPath — CWD at init, with trailing separator.
    public static string CurrentRealPath { get; private set; } = string.Empty;

    // fox::fs::StaticPaths::CurrentRealPath (copy field at +0x??)
    public static string CurrentRealPath_Copy { get; private set; } = string.Empty;

    // fox::fs::StaticPaths::NativeTempPath — OS temp directory.
    public static string NativeTempPath { get; private set; } = string.Empty;

    // fox::fs::StaticPaths::DocumentsFolder — My Documents path with trailing separator.
    public static string DocumentsFolder { get; private set; } = string.Empty;

    // fox::fs::StaticPaths::DocumentsFolder (copy field)
    public static string DocumentsFolder_Copy { get; private set; } = string.Empty;

    // fox::fs::StaticPaths::DevelopmentHostWorkingPath — defaults to CurrentRealPath.
    public static string DevelopmentHostWorkingPath { get; private set; } = string.Empty;

    // fox::fs::StaticPaths::TemporaryPath — NativeTempPath + "fox/".
    public static string TemporaryPath { get; private set; } = string.Empty;

    static StaticPaths()
    {
        SetupRootPath("z:/");
    }

    // Port of fox::fs::StaticPaths::SetupRootPath.
    // workingPathOverride is custom.
    public static void SetupRootPath(string rootPath, string? workingPathOverride = null)
    {
        DevelopmentHostAssetRootPath = rootPath;
        FileSystem.SetRootDirectoryName(DevelopmentHostAssetRootPath);
        AssetRootPath = DevelopmentHostAssetRootPath;

        string cwd = workingPathOverride ?? Environment.CurrentDirectory;
        FileIo.Path.AddTrailingSeparator(ref cwd, isNative: true);
        CurrentRealPath = cwd;

        NativeTempPath = System.IO.Path.GetTempPath();

        string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        FileIo.Path.AddTrailingSeparator(ref docs, isNative: true);
        DocumentsFolder = docs;
        DocumentsFolder_Copy = DocumentsFolder;

        DevelopmentHostWorkingPath = CurrentRealPath;
        CurrentRealPath_Copy = CurrentRealPath;

        string tmp = NativeTempPath;
        Path.Combine(ref tmp, "fox");
        TemporaryPath = tmp;
    }
}

namespace Fox.FileIo;

// Port of fox::fio::Path static utilities.
// In the engine fio::Path is a value type (embedded string + IsNative flag);
// PathImpl inherits from it. Here we expose only the static/free-function
// side that the path-resolution pipeline actually calls.
public static class Path
{
    // Port of fox::fio::Path::IsRooted(char const*).
    // Beyond the simple prefix check: dot-paths (".") are not rooted, and
    // any path containing ':' (drive-spec "X:foo" or protocol "file://") is
    // considered rooted via the strchr fallback in the engine.
    public static bool IsRooted(string path)
    {
        if (path.Length == 0 || path[0] == '.') return false;
        if (path[0] == '/' || path[0] == '\\') return true;
        if (path.Length < 2) return false;
        if (path[1] == ':')
        {
            // "X:/" and "X:\\" and bare "X:" → rooted.
            // "X:foo" (no separator after colon) → fall through to Contains(':').
            if (path.Length >= 3 && path[2] != '/' && path[2] != '\\')
                return path.Contains(':');
            return true;
        }
        return path.Contains(':');
    }

    // Port of fox::fio::Path::ToNativeSeparator.
    // Replaces every '/' with '\\'. (The engine also sets an IsNative flag
    // on the fio::Path object, which we don't model for plain strings.)
    public static void ToNativeSeparator(ref string path)
    {
        path = path.Replace('/', '\\');
    }

    // Port of fox::fio::Path::GetExtensionString.
    public static string GetExtensionString(string path)
    {
        int dot = path.LastIndexOf('.');
        return dot >= 0 ? path[dot..] : string.Empty;
    }

    // Port of fox::fio::Path::HasLeadingSeparator.
    public static bool HasLeadingSeparator(string path) =>
        path.Length > 0 && (path[0] == '/' || path[0] == '\\');

    // Port of fox::fio::Path::HasTrailingSeparator.
    public static bool HasTrailingSeparator(string path) =>
        path.Length > 0 && (path[^1] == '/' || path[^1] == '\\');

    // Port of fox::fio::Path::RemoveTrailingSeparator.
    public static void RemoveTrailingSeparator(ref string path)
    {
        if (HasTrailingSeparator(path))
            path = path[..^1];
    }

    // Port of fox::fio::Path::AddTrailingSeparator.
    // Appends '\\' when isNative is true, '/' otherwise. No-op when already present.
    public static void AddTrailingSeparator(ref string path, bool isNative = false)
    {
        if (!HasTrailingSeparator(path))
            path += isNative ? '\\' : '/';
    }

    // Port of fox::fio::Path::ToVirtualSeparator.
    // Replaces every '\\' with '/'.
    public static void ToVirtualSeparator(ref string path)
    {
        path = path.Replace('\\', '/');
    }
}

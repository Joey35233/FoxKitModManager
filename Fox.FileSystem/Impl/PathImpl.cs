using Fox.FileIo;

namespace Fox.FileSystem;

// Port of fox::fs::impl::PathImpl's virtual-path-to-native-path resolution
// methods, together with the free functions they delegate to.
//
// Key entry point: PathImpl.ToNative(ref path, level)
//   level 0 = infer from vpath (defaults to "release")
//   level 1 = "convert"
//   level 2 = "develop"
//   level 3 = "release"
//   level 4 = "workspace"  (skipCategories = 0xffff)
//   level 5 = "public"     (skipCategories = 0xffff)
//
// Example:
//   path  = "/Assets/tpp/pack/location/afgh/pack_small/117/afgh_117_130.fpk"
//   level = 3 (release)
//   PathConfiguration target for "fpk" = "#windx11", root = "z:/"
//   result = "z:\tpp\release\pack\location\afgh\pack_small\117\#windx11\afgh_117_130.fpk"
public static class PathImpl
{
    // Port of fox::fs::impl::PathImpl::ToNative.
    // Calls ToReal (which calls ToDevelopmentHost), then ToNativeSeparator.
    public static void ToNative(ref string path, uint level = 3)
    {
        ToReal(ref path, level);
        ToNativeSeparator(ref path);
    }

    // Port of fox::fs::impl::PathImpl::ToNativeSeparator.
    // Delegates to fio::Path::ToNativeSeparator.
    public static void ToNativeSeparator(ref string path) => FileIo.Path.ToNativeSeparator(ref path);

    // Port of fox::fs::impl::PathImpl::GetExtension.
    // Delegates to fio::Path::GetExtensionString.
    public static string GetExtension(string path) => FileIo.Path.GetExtensionString(path);

    // Port of fox::fs::impl::PathImpl::ToReal.
    // Delegates to ToDevelopmentHost(path, level, devHostFlag=false).
    public static void ToReal(ref string path, uint level)
    {
        ToDevelopmentHost(ref path, level, false);
    }

    // Port of fox::fs::impl::PathImpl::ToDevelopmentHost.
    // Two-branch resolution:
    //   /Assets paths → PathMapper::ReplaceAbsoluteToAbsolutePathString +
    //                   ToAssetRealPath; on SUCCESS applies
    //                   PathMapper::ToDevelopmentHostPathString to the result
    //                   and copies it back; on FAILURE leaves path unchanged.
    //   Other paths   → PathMapper::ToDevelopmentHostPath, with ToAbsolute_
    //                   fallback against the dev-host working directory when
    //                   the result is not yet a dev-host path.
    public static void ToDevelopmentHost(ref string path, uint level, bool useDevelopmentHostPath)
    {
        PathMapper mapper = PathMapper.Instance;

        if (IsAsset(path))
        {
            string mapped = path;
            mapper.ReplaceAbsoluteToAbsolutePathString(ref mapped);

            ErrorCode err = ToAssetRealPath(ref mapped, level);
            if (err.IsSuccess)
            {
                // On success: apply dev-host string transformation then copy result.
                mapper.ToDevelopmentHostPathString(ref mapped);
                path = mapped;
            }
            // On failure: path is left unchanged (callers do not check the error).
        }
        else
        {
            string candidate = path;

            // If the path is not already a "real" (native) path but is rooted,
            // convert it to relative before running the dev-host pipeline.
            if (!IsReal(candidate) && FileIo.Path.IsRooted(candidate))
                ToRelative(ref candidate);

            mapper.ToDevelopmentHostPath(ref candidate);

            if (!IsDevelopmentHost(candidate))
            {
                string workDir = Path.GetDevelopmentHostWorkingPath();
                if (workDir.Length > 0)
                    ToAbsolute_(ref candidate, workDir);
            }

            path = candidate;
        }
    }

    // Port of fox::fs::impl::PathImpl::ToAssetRealPath (private static).
    // Maps an /Assets vpath to a real path using GetRealPathWithLevel.
    // For files with the Language category (bit 1), if the resolved path does
    // not exist on disk, retries with the Language category skipped (flag = 2).
    private static ErrorCode ToAssetRealPath(ref string vpath, uint level)
    {
        string levelStr;
        uint skipCategories;

        switch (level)
        {
            case 1:  levelStr = "convert";   skipCategories = 0;      break;
            case 2:  levelStr = "develop";   skipCategories = 0;      break;
            case 3:  levelStr = "release";   skipCategories = 0;      break;
            case 4:  levelStr = "workspace"; skipCategories = 0xffff; break;
            case 5:  levelStr = "public";    skipCategories = 0xffff; break;
            default: levelStr = "";          skipCategories = 0;      break;
        }

        string result = vpath;
        ErrorCode err = FileSystem.GetRealPathWithLevel(ref result, vpath, levelStr, skipCategories);
        if (!err.IsSuccess)
            return err;

        // Language-category fallback: if the extension has the Language flag (bit 1),
        // check whether the language-specific file actually exists; if not, retry
        // without Language (hardcoded skipCategories = 2, matching the engine).
        uint catFlag = PathConfiguration.GetCategoryFlag(GetExtension(vpath));
        if ((catFlag & 2) != 0)
        {
            if (!File.Exists(result))
            {
                string fallback = vpath;
                ErrorCode fallbackErr = FileSystem.GetRealPathWithLevel(ref fallback, vpath, levelStr, 2);
                if (!fallbackErr.IsSuccess)
                    return fallbackErr;
                result = fallback;
            }
        }

        vpath = result;
        return new ErrorCode(0);
    }

    // Port of fox::fs::impl::PathImpl::IsAsset (public static).
    // True when the path is non-null and begins with "/Assets".
    public static bool IsAsset(string path) =>
        path.Length >= 7 && path.StartsWith("/Assets", StringComparison.Ordinal);

    // Port of fox::fs::impl::PathImpl::IsReal (static).
    // True when the path is rooted (fio::Path::IsRooted) and not an /Assets
    // virtual path. PathMapper::IsRealPath is consulted; when it returns false,
    // the engine applies AddTrailingSeparator + ToVirtualSeparator on a local
    // copy of the path (side-effect only — the local copy is discarded and the
    // function still returns true regardless).
    private static bool IsReal(string path)
    {
        if (!FileIo.Path.IsRooted(path) || IsAsset(path)) return false;

        if (!PathMapper.Instance.IsRealPath(path))
        {
            // Engine adds a trailing separator and converts to virtual separators
            // on a local Path copy here. No persistent effect.
        }

        return true;
    }

    // Port of fox::fs::impl::PathImpl::IsDevelopmentHost (static).
    // True when the path is a rooted, non-empty, non-/Assets, non-'/' path
    // that either PathMapper::IsDevelopmentHostPath recognises or that is
    // NOT a real path (i.e. it is an abstract dev-host path not yet mapped
    // to an OS path).
    private static bool IsDevelopmentHost(string path)
    {
        if (string.IsNullOrEmpty(path) || path[0] == '/') return false;
        if (!FileIo.Path.IsRooted(path)) return false;
        if (IsAsset(path)) return false;
        if (PathMapper.Instance.IsDevelopmentHostPath(path)) return true;
        return !IsReal(path);
    }

    // Port of fox::fs::impl::PathImpl::ToRelative(void).
    // Selects the base path from the dev-host working path (when the current
    // path is a dev-host path) or StaticPaths::CurrentRealPath, then delegates
    // to the base-path overload.
    private static void ToRelative(ref string path)
    {
        string basePath = IsDevelopmentHost(path)
            ? Path.GetDevelopmentHostWorkingPath()
            : StaticPaths.CurrentRealPath;
        ToRelative(ref path, basePath);
    }

    // Port of fox::fs::impl::PathImpl::ToRelative(const PathImpl& base).
    // Only operates on rooted, non-/Assets paths. Applies
    // PathMapper::ToRelativePath to make the path relative; if it remains
    // rooted, calls ToRelative_ for component-level relative-path computation
    // followed by PathMapper::ReplaceRelativeToRelativePathInverse.
    // Falls through (no-op) for non-rooted paths and for /Assets paths.
    private static void ToRelative(ref string path, string basePath)
    {
        if (FileIo.Path.IsRooted(path))
        {
            if (!IsAsset(path))
            {
                string local = path;
                PathMapper.Instance.ToRelativePath(ref local);

                if (FileIo.Path.IsRooted(local))
                {
                    ErrorCode err = ToRelative_(ref local, basePath);
                    if (err.IsSuccess)
                    {
                        PathMapper.Instance.ReplaceRelativeToRelativePathInverseString(ref local);
                        path = local;
                    }
                    return;
                }

                path = local;
            }
        }
    }

    // Port of fox::fs::impl::PathImpl::ToRelative_ (private).
    // Component-level relative-path computation from path to basePath.
    // Returns error (-1) when both are rooted and their root components differ.
    private static ErrorCode ToRelative_(ref string path, string basePath)
    {
        var pathParts = SplitPathComponents(path);
        var baseParts = SplitPathComponents(basePath);

        if (FileIo.Path.IsRooted(path) && FileIo.Path.IsRooted(basePath))
        {
            // Differing root components (drive letters) → cannot relativise.
            if (pathParts.Count > 0 && baseParts.Count > 0 &&
                !ComponentsEqual(pathParts[0], baseParts[0]))
                return new ErrorCode(-1);
        }

        int common = 0;
        int limit = Math.Min(pathParts.Count, baseParts.Count);
        while (common < limit && ComponentsEqual(pathParts[common], baseParts[common]))
            common++;

        if (common == pathParts.Count && common == baseParts.Count)
        {
            path = ".";
            return new ErrorCode(0);
        }

        var result = new List<string>();
        for (int i = common; i < baseParts.Count; i++)
            result.Add("..");
        for (int i = common; i < pathParts.Count; i++)
            result.Add(pathParts[i]);

        path = string.Join("/", result);
        return new ErrorCode(0);
    }

    // Port of fox::fs::impl::PathImpl::ToAbsolute_ (private).
    // Resolves a relative path against basePath using component-level
    // combination (equivalent to the engine's path-component walk that pops
    // ".." segments from the base and appends the rest). No-op when path is
    // already rooted.
    private static ErrorCode ToAbsolute_(ref string path, string basePath)
    {
        if (FileIo.Path.IsRooted(path)) return new ErrorCode(0);
        path = PathMap.NormalizePath(basePath.TrimEnd('/', '\\') + "/" + path);
        return new ErrorCode(0);
    }

    // Port of fox::fs::impl::PathImpl::HasTrailingSeparator.
    // Delegates to fio::Path::HasTrailingSeparator.
    public static bool HasTrailingSeparator(string path) => FileIo.Path.HasTrailingSeparator(path);

    // Port of fox::fs::impl::PathImpl::AddTrailingSeparator.
    // Delegates to fio::Path::AddTrailingSeparator.
    public static void AddTrailingSeparator(ref string path, bool isNative = false) =>
        FileIo.Path.AddTrailingSeparator(ref path, isNative);

    // Port of fox::fs::impl::PathImpl::Combine.
    // Manages the separator at the join point, concatenates, then normalizes to virtual separators.
    public static void Combine(ref string path, string other)
    {
        if (path.Length != 0)
        {
            if (FileIo.Path.HasTrailingSeparator(path))
            {
                if (FileIo.Path.HasLeadingSeparator(other))
                    FileIo.Path.RemoveTrailingSeparator(ref path);
            }
            else
            {
                if (!FileIo.Path.HasLeadingSeparator(other))
                    FileIo.Path.AddTrailingSeparator(ref path);
            }
        }
        path += other;
        FileIo.Path.ToVirtualSeparator(ref path);
    }

    // Splits a path into its component segments by '/' (empty segments dropped).
    // Does NOT resolve '.' or '..' — those are handled by the callers.
    private static List<string> SplitPathComponents(string path) =>
        [.. path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries)];

    // Component equality: drive-letter components ("C:") are compared
    // case-insensitively on the first character; all others are ordinal.
    private static bool ComponentsEqual(string a, string b)
    {
        if (a.Length >= 2 && a[1] == ':' && b.Length >= 2 && b[1] == ':')
            return char.ToUpperInvariant(a[0]) == char.ToUpperInvariant(b[0]);
        return string.Equals(a, b, StringComparison.Ordinal);
    }
}

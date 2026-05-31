using Fox.FileIo;

namespace Fox.FileSystem;

// Port of fox::fs::PathMap — a sorted prefix-substitution map
// (fox::fs::PathMapLess-ordered std::map<KernelString, KernelString>).
//
// The engine's PathMap::Add stores both key and value with a trailing '/'
// appended (via Path::AddTrailingSeparator) before inserting into the tree.
// PathMap::Replace and PathMap::Find likewise normalize the input and append
// '/' before comparing, so all prefix checks are separator-aware and will
// not produce false matches on partial path components (e.g., key "tpp/"
// will not match "tpp_extra/...").
//
// NOTE: The PathMapper field at +0x00 is a separate
// map<KernelString, list<KernelString>> (DirectoryMap) that is NOT a PathMap
// and is NOT used by the path-resolution pipeline ported here.
public sealed class PathMap
{
    // Entries are stored with trailing '/' on both key and value, matching
    // the engine's PathMap::Add which calls Path::AddTrailingSeparator on both.
    private readonly SortedList<string, string> _entries = new(StringComparer.Ordinal);

    // Port of fox::fs::PathMap::Add.
    // Normalizes both from and to, appends '/', stores key→value.
    // If the key already exists, the value is updated (matching engine behavior).
    public void Add(string from, string to)
    {
        string key = NormalizePath(from);
        if (key.Length == 0) return;
        if (!key.EndsWith('/')) key += '/';

        string val = NormalizePath(to);
        if (val.Length > 0 && !val.EndsWith('/')) val += '/';

        _entries[key] = val;
    }

    // Port of fox::fs::PathMap::Replace.
    // Normalizes the input and appends '/', then scans entries in sorted
    // (in-order BST) order for the first key that is a prefix of the padded
    // input (strncmp over key.Length chars, which includes the trailing '/').
    // On match: path = value + input[key.Length..].
    // Strips the trailing separator if the original input lacked one.
    // Returns true when a substitution was made.
    public bool Replace(ref string path)
    {
        bool hadTrailing = path.Length > 0 && (path[^1] == '/' || path[^1] == '\\');
        string normalized = NormalizePath(path);
        if (!normalized.EndsWith('/'))
            normalized += '/';

        foreach ((string key, string value) in _entries)
        {
            int keyLen = key.Length;
            if (normalized.Length < keyLen)
                continue;
            if (string.Compare(normalized, 0, key, 0, keyLen, StringComparison.Ordinal) != 0)
                continue;

            path = value + normalized[keyLen..];

            if (!hadTrailing && path.Length > 0 && (path[^1] == '/' || path[^1] == '\\'))
                path = path.TrimEnd('/', '\\');

            return true;
        }
        return false;
    }

    // Port of fox::fs::PathMap::Find.
    // Same traversal as Replace — normalizes input, appends '/', checks each
    // stored key (which also has trailing '/') as a prefix via strncmp.
    // Returns true when any key is a prefix of the normalized input.
    public bool Find(string path)
    {
        string normalized = NormalizePath(path);
        if (!normalized.EndsWith('/'))
            normalized += '/';

        foreach ((string key, string _) in _entries)
        {
            int keyLen = key.Length;
            if (normalized.Length < keyLen)
                continue;
            if (string.Compare(normalized, 0, key, 0, keyLen, StringComparison.Ordinal) == 0)
                return true;
        }
        return false;
    }

    // Normalize to forward slashes, collapse '.' / '..' segments, and preserve
    // the drive-letter ("X:/") or absolute ("/") prefix.
    // Does NOT add a trailing separator — that is done separately by Add/Replace/Find.
    public static string NormalizePath(string path)
    {
        if (path.Length == 0) return path;
        path = path.Replace('\\', '/');

        string prefix = "";
        int start = 0;
        if (path.Length >= 3 && path[1] == ':' && path[2] == '/')
        {
            prefix = path[..3];
            start = 3;
        }
        else if (path[0] == '/')
        {
            prefix = "/";
            start = 1;
        }

        var segments = new List<string>();
        foreach (string part in path[start..].Split('/'))
        {
            if (part == "..") { if (segments.Count > 0) segments.RemoveAt(segments.Count - 1); }
            else if (part != ".") segments.Add(part);
        }

        return prefix + string.Join('/', segments);
    }
}

// Port of fox::fs::PathMapper (singleton).
//
// Eight PathMap instances correspond to the eight std::map<KernelString,
// KernelString> members at offsets +0x10 through +0x80 (0x10 steps) of the
// engine's PathMapper struct.
//
//   RelToRel                (+0x10) — relative → relative
//   RelToRelInverse         (+0x20) — relative → relative (inverse)
//   RelToAbsPartial         (+0x30) — relative → absolute (with "./" variant)
//   AbsToRel                (+0x40) — absolute → relative
//   AbsToAbs                (+0x50) — absolute → absolute (ReplaceAbsoluteToAbsolutePathString)
//   AbsToAbsInverse         (+0x60) — absolute → absolute (inverse)
//   DevelopmentHostPath     (+0x70) — consulted by IsDevelopmentHostPath
//   Directory               (+0x80) — consulted by ToDevelopmentHostPathString (first pass)
//                                     and IsRealPath; never populated by PathMapper::Replace
//                                     or SetDirectoryMap (SetDirectoryMap writes to the
//                                     separate DirectoryMap at +0x00, which is a
//                                     map<KernelString, list<KernelString>> and is not
//                                     part of the path-resolution pipeline).
//
// The public Replace(from, to) method mirrors PathMapper::Replace, routing to
// the correct sub-maps based on whether each argument is a rooted path.
public sealed class PathMapper
{
    public static readonly PathMapper Instance = new();

    internal readonly PathMap RelToRel            = new(); // +0x10
    internal readonly PathMap RelToRelInverse     = new(); // +0x20
    internal readonly PathMap RelToAbsPartial     = new(); // +0x30
    internal readonly PathMap AbsToRel            = new(); // +0x40
    internal readonly PathMap AbsToAbs            = new(); // +0x50
    internal readonly PathMap AbsToAbsInverse     = new(); // +0x60
    internal readonly PathMap DevelopmentHostPath = new(); // +0x70
    internal readonly PathMap Directory           = new(); // +0x80

    private PathMapper() { }

    // Port of fox::fs::PathMapper::Replace(folderName, fullPath).
    // Routes entries to the appropriate sub-maps based on path rootedness.
    // SetDirectoryMap is called for ALL not-rooted-from cases before the
    // to-rooted check, matching the engine's unconditional call order.
    public void Replace(string folderName, string fullPath)
    {
        if (folderName == fullPath) return;
        if (folderName.Length == 0 || fullPath.Length == 0) return;

        string from = PathMap.NormalizePath(folderName);
        string to   = PathMap.NormalizePath(fullPath);

        bool fromRooted = Path.IsRooted(from);
        bool toRooted   = Path.IsRooted(to);

        if (fromRooted)
        {
            if (toRooted)
            {
                AbsToAbs.Add(from, to);
                AbsToAbsInverse.Add(to, from);
            }
            // fromRooted && !toRooted: engine does nothing
        }
        else
        {
            // Engine calls SetDirectoryMap unconditionally before the bVar2 check.
            SetDirectoryMap(from);

            string workDir = StaticPaths.DevelopmentHostWorkingPath;

            if (toRooted)
            {
                RelToAbsPartial.Add("./" + from, to);
                RelToAbsPartial.Add(from, to);
                AbsToRel.Add(to, from);

                if (workDir.Length > 0)
                {
                    string absFrom = PathMap.NormalizePath(workDir + "/" + from);
                    AbsToAbs.Add(absFrom, to);
                    AbsToAbsInverse.Add(to, absFrom);
                }
            }
            else
            {
                RelToRel.Add("./" + from, to);
                RelToRel.Add(from, to);
                RelToRelInverse.Add(to, from);

                if (workDir.Length > 0)
                {
                    string absFrom = PathMap.NormalizePath(workDir + "/" + from);
                    string absTo   = PathMap.NormalizePath(workDir + "/" + to);
                    AbsToAbs.Add(absFrom, absTo);
                    AbsToAbsInverse.Add(absTo, absFrom);
                }
            }
        }
    }

    // Port of fox::fs::PathMapper::ReplaceAbsoluteToAbsolutePathString.
    // Loops on AbsToAbs (+0x50) until no further substitution is possible.
    public void ReplaceAbsoluteToAbsolutePathString(ref string path)
    {
        while (AbsToAbs.Replace(ref path)) { }
    }

    // Port of fox::fs::PathMapper::ReplaceRelativeToRelativePathString.
    public void ReplaceRelativeToRelativePathString(ref string path)
    {
        while (RelToRel.Replace(ref path)) { }
    }

    // Port of fox::fs::PathMapper::ReplaceRelativeToRelativePathInverseString.
    public void ReplaceRelativeToRelativePathInverseString(ref string path)
    {
        while (RelToRelInverse.Replace(ref path)) { }
    }

    // Port of fox::fs::PathMapper::IsDevelopmentHostPath.
    // Returns true when the path has a prefix registered in DevelopmentHostPath (+0x70).
    public bool IsDevelopmentHostPath(string path) => DevelopmentHostPath.Find(path);

    // Port of fox::fs::PathMapper::IsRealPath.
    // Returns true when the path has a prefix registered in Directory (+0x80).
    public bool IsRealPath(string path) => Directory.Find(path);

    // Port of fox::fs::PathMapper::ToRelativePath.
    // Applies the abs-to-rel pipeline: AbsToRel (+0x40), then if still rooted
    // AbsToAbs loop (+0x50) + AbsToRel again; if still rooted after that, stops
    // (path stays absolute). Otherwise applies RelToRelInverse (+0x20).
    // No-op when the path is not rooted.
    public void ToRelativePath(ref string path)
    {
        if (Path.IsRooted(path))
        {
            AbsToRel.Replace(ref path);
            if (Path.IsRooted(path))
            {
                ReplaceAbsoluteToAbsolutePathString(ref path);
                AbsToRel.Replace(ref path);
                if (Path.IsRooted(path)) return;
            }
            ReplaceRelativeToRelativePathInverseString(ref path);
        }
    }

    // Port of fox::fs::PathMapper::ToDevelopmentHostPath.
    // Copies the path string, runs ToDevelopmentHostPathString on the copy,
    // then writes the result back.  The workDir fallback lives in
    // PathImpl::ToDevelopmentHost, NOT here.
    public void ToDevelopmentHostPath(ref string path)
    {
        ToDevelopmentHostPathString(ref path);
    }

    // Port of fox::fs::PathMapper::ToDevelopmentHostPathString.
    //
    // Engine control flow (Ghidra LAB labels):
    //
    //   Directory.Replace                         (+0x80, always a no-op: map never populated)
    //   if IsRooted:
    //     AbsToRel.Replace                        (+0x40)
    //     if still IsRooted:
    //       AbsToAbsLoop                          (+0x50)
    //       AbsToRel.Replace                      (+0x40)
    //       if still IsRooted: goto finalCheck    (skip RelToRelInverse and non-rooted pipeline)
    //     RelToRelInverse.Replace                 (+0x20)
    //     [fall through to LAB_1400343f4]
    //
    //   LAB_1400343f4 — FRESH IsRooted re-check (not using cached bVar1):
    //   if NOT IsRooted:
    //     RelToAbsPartial.Replace                 (+0x30)
    //     if NOT IsRooted:
    //       RelToRelString.Replace                (+0x10)
    //       RelToAbsPartial.Replace               (+0x30)
    //       if NOT IsRooted: goto finalCheck
    //     AbsToAbsLoop                            (+0x50)
    //
    //   finalCheck:
    //   if IsRooted: AbsToAbsLoop                 (+0x50)
    //
    // Critical difference from the old if/else port: both originally-not-rooted
    // paths AND rooted paths that become relative through the AbsToRel→
    // RelToRelInverse pipeline fall through to a FRESH IsRooted check at
    // LAB_1400343f4, which may enter the non-rooted sub-pipeline.  The old
    // if/else prevented this cross-over.
    public void ToDevelopmentHostPathString(ref string path)
    {
        Directory.Replace(ref path);

        if (FileIo.Path.IsRooted(path))
        {
            AbsToRel.Replace(ref path);
            if (FileIo.Path.IsRooted(path))
            {
                ReplaceAbsoluteToAbsolutePathString(ref path);
                AbsToRel.Replace(ref path);
                if (FileIo.Path.IsRooted(path))
                    goto finalCheck;
            }
            ReplaceRelativeToRelativePathInverseString(ref path);
        }

        // LAB_1400343f4: fresh IsRooted re-check — entered by both originally-
        // not-rooted paths and rooted paths that became relative above.
        if (!FileIo.Path.IsRooted(path))
        {
            RelToAbsPartial.Replace(ref path);
            if (!FileIo.Path.IsRooted(path))
            {
                ReplaceRelativeToRelativePathString(ref path);
                RelToAbsPartial.Replace(ref path);
                if (!FileIo.Path.IsRooted(path))
                    goto finalCheck;
            }
            ReplaceAbsoluteToAbsolutePathString(ref path);
        }

    finalCheck:
        if (FileIo.Path.IsRooted(path))
            ReplaceAbsoluteToAbsolutePathString(ref path);
    }

    // Port of fox::fs::PathMapper::SetDirectoryMap (private).
    // The engine's SetDirectoryMap populates the DirectoryMap field at +0x00
    // (a map<KernelString, list<KernelString>>) via RegisterDirectoryMap, NOT
    // any of the PathMaps at +0x10..+0x80.  The DirectoryMap is used for
    // directory-content enumeration and is not part of the path-resolution
    // pipeline we port here.  No-op in this port.
    private static void SetDirectoryMap(string relativeName) { }
}

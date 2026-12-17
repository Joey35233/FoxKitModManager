using Fox;
using Fox.FileSystem;
using Path = System.IO.Path;

namespace FoxKit.Unpacker;

internal readonly record struct Asset(ulong Code, string Virtual, bool Unknown = false)
{
    public static Asset Named(string path) => new(Hashing.PathCode(path.StartsWith("/Assets/") ? path : path.TrimStart('/')), path);
    public string Stem => Virtual.SplitAtExtension();
    public string Relative(string title) => Unknown ? "Z/" + Virtual.TrimStart('/') :
        Virtual.StartsWith("/Assets/", StringComparison.Ordinal) ? "Z/" + Virtual[8..] :
        $"{title}_Source/" + Virtual.TrimStart('/');
}

internal static class VirtualPaths
{
    // The first dot in the last segment starts the whole extension, including .2.ftexs.
    public static string SplitAtExtension(this string path)
    {
        int dot = path.IndexOf('.', path.LastIndexOf('/') + 1);
        return dot < 0 ? path : path[..dot];
    }

    public static string SafePath(string root, string relative)
    {
        if (relative.Contains('\\') || relative.Contains(':') ||
            relative.Split('/').Any(part => part is "" or "." or ".."))
            throw new InvalidDataException($"Unsafe archive path {relative}");
        // Windows silently strips a trailing dot or space from each path component.
        relative = relative.Replace("./", "%2E/").Replace(" /", "%20/");
        return Path.GetFullPath(relative, root);
    }
}

internal sealed class Names
{
    private const ulong StemMask = Hashing.PATH_CODE_BASE_MASK | Hashing.PATH_CODE_USER_FLAG_MASK;
    private readonly Dictionary<ulong, string> stems = new();
    private readonly Dictionary<uint, string> extensions = new();

    public Names(IEnumerable<string> dictionaries)
    {
        foreach (string ext in PathCodeResolver.Extensions.Concat(["dat", "caar", "mtard", "lng2"]))
            extensions.TryAdd(Hashing.ExtensionCode(ext), "." + ext.TrimStart('.'));

        foreach (string file in dictionaries)
        foreach (string line in File.ReadLines(file))
        {
            string name = line.Trim().Split('\t').Last();
            if (name.Length == 0) continue;
            string stem = name.SplitAtExtension();
            if (!stem.StartsWith("/Assets/", StringComparison.Ordinal))
                stem = stem.TrimStart('/');
            stems.TryAdd(Hashing.PathCode(stem) & StemMask, stem);
        }
    }

    public Asset Resolve(ulong code)
    {
        string? ext = extensions.GetValueOrDefault((uint)(code >> Hashing.PATH_CODE_EXTENSION_OFFSET));
        if (ext != null && stems.TryGetValue(code & StemMask, out string? stem))
        {
            string path = stem + ext;
            if (Hashing.PathCode(path) != code) throw new InvalidDataException($"Hash mismatch for {path}");
            return new(code, "/" + path.TrimStart('/'));
        }
        return new(code, $"/{code:x16}{ext ?? ".dat"}", true);
    }
}

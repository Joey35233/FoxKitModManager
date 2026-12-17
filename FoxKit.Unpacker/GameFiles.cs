using Fox;
using Fox.FileSystem;
using System.Security.Cryptography;
using Path = System.IO.Path;

namespace FoxKit.Unpacker;

internal record Input(string Title, Asset Asset, string Relative);

internal static class GameFiles
{
    private record Entry(SecureQarFile Archive, long Offset, SecureQarFile.ContentHeader Header);

    // Higher priority mounts occur first. Do not recurse through previously unpacked *_dat trees.
    private static IEnumerable<string> Archives(string game, string title)
    {
        if (title == "MGO")
        {
            yield return Path.Combine(game, "mgo", "chunk0.dat");
            yield return Path.Combine(game, "mgo", "texture0.dat");
            yield break;
        }
        string master = Path.Combine(game, "master");
        var patches = new List<string> { Path.Combine(master, "0") };
        if (Directory.Exists(Path.Combine(master, "1")))
            patches.AddRange(Directory.GetDirectories(Path.Combine(master, "1")).Order().Select(d => Path.Combine(d, "0")));
        foreach (string dir in patches.Where(Directory.Exists))
            foreach (string file in Directory.GetFiles(dir, "??.dat").Order())
                yield return file;
        foreach (string pattern in new[] { "chunk*.dat", "data*.dat", "texture*.dat" })
            foreach (string file in Directory.GetFiles(master, pattern).Order())
                yield return file;
    }

    public static List<Input> Export(string game, string root, Names names)
    {
        var inputs = new List<Input>();
        var written = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string title in new[] { "TPP", "MGO" })
        {
            var selected = new Dictionary<ulong, Entry>();
            var mounts = new List<SecureQarFile>();
            try
            {
                foreach (string file in Archives(game, title))
                {
                    var qar = new SecureQarFile(File.OpenRead(file)) { Name = file };
                    mounts.Add(qar);
                    if (!qar.LoadInfo()) throw new InvalidDataException(file);
                    foreach (long offset in qar.ContentOffsets())
                    {
                        var header = qar.ReadHeader(offset);
                        ulong code = HashingBitConverter.PathCodeToUInt64(header.Hash);
                        selected.TryAdd(code, new(qar, offset, header));
                    }
                }

                foreach (var group in selected.GroupBy(pair => pair.Value.Archive))
                {
                    Console.WriteLine($"{group.Key.Name}  {group.Count()} selected");
                    foreach (var (code, entry) in group)
                    {
                        Asset asset = names.Resolve(code);
                        string relative = asset.Relative(title);
                        var data = entry.Archive.ReadContent(entry.Offset, entry.Header);
                        byte[] digest = SHA256.HashData(data);
                        if (relative.StartsWith("Z/", StringComparison.Ordinal) && written.TryGetValue(relative, out var previous) && !digest.AsSpan().SequenceEqual(previous))
                            relative = relative.Insert(relative.IndexOf('/') + 1, $"_variants/{title}/");
                        if (written.TryAdd(relative, digest))
                        {
                            string path = VirtualPaths.SafePath(root, relative);
                            string parent = Path.GetDirectoryName(path)!;
                            if (directories.Add(parent)) Directory.CreateDirectory(parent);
                            if (!File.Exists(path) || !data.AsSpan().SequenceEqual(File.ReadAllBytes(path)))
                                File.WriteAllBytes(path, data);
                        }
                        inputs.Add(new(title, asset, relative));
                    }
                }
            }
            finally
            {
                foreach (var qar in mounts) qar.Dispose();
            }
        }

        foreach (string file in Directory.EnumerateFiles(Path.Combine(game, "master"), "*.dat"))
        {
            string hash = Path.GetFileNameWithoutExtension(file);
            if (hash.Length != 16 || !ulong.TryParse(hash, System.Globalization.NumberStyles.HexNumber, null, out var code))
                continue;
            var asset = names.Resolve(code);
            string path = VirtualPaths.SafePath(root, asset.Relative("TPP"));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.Copy(file, path, true);
            Console.WriteLine($"Standalone {asset.Virtual}");
        }
        return inputs;
    }
}

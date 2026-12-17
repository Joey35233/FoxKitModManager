using Fox.Archives;
using System.Security.Cryptography;
using System.Text.Json;

namespace FoxKit.Unpacker;

internal sealed class ExportSession(string root, Names names, ArchiveRegistry registry)
{
    private readonly Names resolver = names;
    private readonly ArchiveRegistry handlers = registry;
    private readonly Statistics stats = new(registry.Groups);
    private readonly Dictionary<string, (ulong Code, byte[]? Digest)> written = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> directories = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string Title, string Stem), PackManifest> packs = new();
    private readonly HashSet<(string Title, ulong Code)> expanded = new();
    private int failures;

    private readonly List<(string Title, Asset Asset, byte[] Data)> embedded = [];

    // If only one half differs between games, copy its identical partner alongside it.
    private void AlignPairs(List<Input> inputs)
    {
        var variants = inputs.Where(i => i.Relative != i.Asset.Relative(i.Title))
            .Select(i => (i.Title, i.Asset.Stem)).ToHashSet();
        for (int index = 0; index < inputs.Count; index++)
        {
            var item = inputs[index];
            string path = item.Relative;
            if (path != item.Asset.Relative(item.Title) || Path.GetExtension(path) is not (".fpk" or ".fpkd") ||
                !variants.Contains((item.Title, item.Asset.Stem))) continue;
            string copy = path.Insert(path.IndexOf('/') + 1, $"_variants/{item.Title}/");
            string destination = VirtualPaths.SafePath(root, copy);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(VirtualPaths.SafePath(root, path), destination, true);
            inputs[index] = item with { Relative = copy };
        }
    }

    public bool Run(List<Input> inputs)
    {
        AlignPairs(inputs);
        foreach (var input in inputs)
        {
            stats.Add("SQAR", input.Title, input.Asset);
            written.TryAdd(input.Relative, (input.Asset.Code, null));
        }
        int processed = 0;
        foreach (var input in inputs)
        {
            var handler = handlers.Find(input.Asset.Virtual);
            if (handler == null) continue;
            if (++processed % 2000 == 0) Console.WriteLine($"{processed} archives, {written.Count} paths");
            Expand(handler, input, File.ReadAllBytes(VirtualPaths.SafePath(root, input.Relative)), 0);
        }
        foreach (var (key, pack) in packs)
        {
            byte[] json = pack.Serialize(key.Title == "MGO" ? "\n" : "\r\n");
            var asset = Asset.Named(key.Stem + ".fpkl");
            foreach (string path in pack.Locations)
                Save(key.Title, asset, path, json);
        }
        foreach (var (title, asset, data) in embedded)
        {
            var key = (title, asset.Stem);
            if (packs.TryGetValue(key, out var pack) && pack.Locations.Any(location =>
                data.AsSpan().SequenceEqual(File.ReadAllBytes(VirtualPaths.SafePath(root, location)))))
                continue;
            string path = asset.Relative(title);
            Save(title, asset, path.Insert(path.IndexOf('/') + 1, "_embedded/"), data);
        }
        Console.WriteLine($"{packs.Count} title/pack pairs, {written.Count} paths, {failures} errors");
        stats.Save(root);
        return failures == 0;
    }

    private void Expand(ArchiveRegistry.Registration handler, Input input, ReadOnlySpan<byte> data, int depth)
    {
        if (!expanded.Add((input.Title, input.Asset.Code))) return;
        if (depth > 16) throw new InvalidDataException("Archive nesting limit");
        try
        {
            handler.Export(data, new Output(this, input, handler.Group, depth));
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or OverflowException)
        {
            failures++;
            Console.Error.WriteLine($"Failed {input.Title} {input.Asset.Virtual}: {ex.Message}");
        }
    }

    private string Save(string title, Asset asset, string relative, ReadOnlySpan<byte> data)
    {
        byte[] digest = SHA256.HashData(data);
        if (written.TryGetValue(relative, out var old))
        {
            if (!relative.StartsWith("Z/", StringComparison.Ordinal) ||
                (old.Code == asset.Code && digest.AsSpan().SequenceEqual(old.Digest)))
                return relative;
            string variant = old.Code == asset.Code ? title : $"{title}/{asset.Code:x16}";
            relative = relative.Insert(relative.IndexOf('/') + 1, $"_variants/{variant}/");
        }
        if (written.TryAdd(relative, (asset.Code, digest)))
        {
            string path = VirtualPaths.SafePath(root, relative);
            string dir = Path.GetDirectoryName(path)!;
            if (directories.Add(dir)) Directory.CreateDirectory(dir);
            if (!File.Exists(path) || !data.SequenceEqual(File.ReadAllBytes(path)))
                File.WriteAllBytes(path, data);
        }
        return relative;
    }

    private sealed class Output(ExportSession session, Input input, string group, int depth) : IArchiveOutput
    {
        public string VirtualPath => input.Asset.Virtual;

        public void Member(string path, ReadOnlySpan<byte> data)
            => Emit(Asset.Named(path), data);

        public void Member(ulong code, ReadOnlySpan<byte> data)
            => Emit(session.resolver.Resolve(code), data);

        private void Emit(Asset asset, ReadOnlySpan<byte> data)
        {
            string title = input.Title;
            if (!session.stats.Add(group, title, asset) || session.stats.Direct(title, asset)) return;
            // An authored list can itself be a packed asset. Keep it apart from the regenerated list.
            string path = asset.Relative(title);
            if (path.EndsWith(".fpkl", StringComparison.OrdinalIgnoreCase))
            {
                session.embedded.Add((title, asset, data.ToArray()));
                return;
            }
            string location = session.Save(title, asset, path, data);
            if (session.handlers.Find(asset.Virtual) is { } handler)
                session.Expand(handler, new(title, asset, location), data, depth + 1);
        }

        public void TextureList(IEnumerable<ulong> textures)
        {
            var names = textures.Select(code => session.resolver.Resolve(code).Virtual).ToArray();
            if (names.Any(name => !name.EndsWith(".ftex"))) throw new InvalidDataException("Invalid TEXL texture code");
            string path = Path.ChangeExtension(input.Relative, ".pftxl");
            var json = JsonSerializer.SerializeToUtf8Bytes(names, new JsonSerializerOptions { WriteIndented = true });
            session.Save(input.Title, Asset.Named(Path.ChangeExtension(VirtualPath, ".pftxl")), path, json);
        }

        public void PackList(string[] prerequisites, string[] files)
        {
            var key = (input.Title, input.Asset.Stem);
            if (!session.packs.TryGetValue(key, out var pack)) session.packs.Add(key, pack = new());
            pack.Add(input.Relative, prerequisites, files);
        }
    }
}

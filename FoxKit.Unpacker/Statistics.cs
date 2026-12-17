using Fox;

namespace FoxKit.Unpacker;

internal sealed class Statistics
{
    private readonly Dictionary<string, Dictionary<(string Title, ulong Code), Asset>> tables = new();

    public Statistics(IEnumerable<string> groups)
    {
        foreach (var group in groups.Append("SQAR")) tables.Add(group, new());
    }

    public bool Add(string group, string title, Asset asset) => tables[group].TryAdd((title, asset.Code), asset);
    public bool Direct(string title, Asset asset) => tables["SQAR"].ContainsKey((title, asset.Code));

    public void Save(string root)
    {
        string directory = Directory.CreateDirectory(Path.Combine(root, "Stats")).FullName;
        var packedOnly = new HashSet<(string, ulong)>();
        if (tables.TryGetValue("PFTXS", out var packed))
            foreach (var (key, asset) in packed)
                if (tables["SQAR"].TryAdd(key, asset)) packedOnly.Add(key);

        foreach (var (group, table) in tables)
        {
            using var writer = new StreamWriter(Path.Combine(directory, group + ".tsv"));
            writer.WriteLine("titles\thash\tpath\thash_without_extension\tpath_without_extension" +
                (group == "SQAR" ? "\ttag\tpftxs_only_titles" : ""));
            var rows = table.GroupBy(e => e.Key.Code)
                .Select(g => (Asset: g.First().Value, Titles: g.Select(e => e.Key.Title).Order(StringComparer.Ordinal).ToArray()))
                .OrderBy(r => r.Asset.Virtual, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.Asset.Virtual, StringComparer.Ordinal);
            int count = 0, unknown = 0;
            foreach (var (asset, titles) in rows)
            {
                count++;
                if (asset.Unknown) unknown++;
                string suffix = "";
                if (group == "SQAR")
                {
                    var only = titles.Where(title => packedOnly.Contains((title, asset.Code))).ToArray();
                    string tag = only.Length == titles.Length ? "PFTXS" : "";
                    suffix = $"\t{tag}\t{string.Join(", ", only)}";
                }
                writer.WriteLine($"{string.Join(", ", titles)}\t{asset.Code:x16}\t{asset.Virtual}\t{asset.Code & Hashing.PATH_CODE_BASE_MASK:x13}\t{asset.Stem}{suffix}");
            }
            Console.WriteLine($"{group}: {count} rows, {unknown} unresolved");
        }
    }
}

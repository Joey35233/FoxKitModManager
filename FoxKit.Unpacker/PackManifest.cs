using System.Text;
using System.Text.Json;

namespace FoxKit.Unpacker;

internal sealed class PackManifest
{
    // The two authored lists order FPK members by resource type, with ordinal paths within a type.
    // Retain the pack order for types for which the examples provide no ordering evidence.
    private static readonly string[] Order = [
        ".fsm", ".ftex", ".fox", ".twpf", ".lpsh", ".obr", ".tre2", ".atsh", ".frig",
        ".fmdl", ".geom", ".gskl", ".fcnp", ".frdv", ".sand", ".mtar", ".lba", ".pcsp"
    ];
    private readonly List<string> files = [];
    private readonly List<string> dataFiles = [];
    private readonly List<string> prerequisites = [];
    public HashSet<string> Locations { get; } = [];

    public void Add(string path, string[] refs, string[] members)
    {
        Locations.Add(Path.ChangeExtension(path, ".fpkl"));
        prerequisites.AddRange(refs.Select(p => Path.GetExtension(p) is ".fpk" or ".fpkd" ?
            Path.ChangeExtension(p, ".fpkl") : p));
        if (path.EndsWith(".fpkd", StringComparison.OrdinalIgnoreCase))
            dataFiles.AddRange(members.Reverse());
        else
            files.AddRange(members);
    }

    public byte[] Serialize(string newline)
    {
        var ordered = files.GroupBy(Path.GetExtension)
            .OrderBy(g =>
            {
                int index = Array.IndexOf(Order, g.Key);
                return index < 0 ? int.MaxValue : index;
            })
            .SelectMany(g => g.Order(StringComparer.Ordinal));
        var text = new StringBuilder();
        text.Append('{').Append(newline);
        void List(string key, IEnumerable<string> paths)
        {
            text.Append('\t').Append('"').Append(key).Append("\" : [ ").Append(newline);
            bool first = true;
            foreach (string path in paths.Distinct())
            {
                if (!first) text.Append(',').Append(newline);
                text.Append("\t\t").Append(JsonSerializer.Serialize(path));
                first = false;
            }
            if (!first) text.Append(newline);
            text.Append("\t]");
        }
        List("prerequisites", prerequisites.Order(StringComparer.Ordinal));
        text.Append(", ").Append(newline);
        List("files", ordered.Concat(dataFiles));
        text.Append(newline).Append('}').Append(newline);
        return Encoding.UTF8.GetBytes(text.ToString());
    }
}

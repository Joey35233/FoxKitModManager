using System.Text;

namespace Fox.Archives;

public interface IArchiveOutput
{
    string VirtualPath { get; }
    void Member(string path, ReadOnlySpan<byte> data);
    void Member(ulong code, ReadOnlySpan<byte> data);
    void TextureList(IEnumerable<ulong> textures);
    void PackList(string[] prerequisites, string[] files);
}

public delegate void ArchiveExporter(ReadOnlySpan<byte> data, IArchiveOutput output);

public sealed class ArchiveRegistry
{
    public record Registration(string Group, ArchiveExporter Export);
    private readonly Dictionary<string, Registration> exporters = new(StringComparer.OrdinalIgnoreCase);

    public void Register(string extension, string group, ArchiveExporter export)
        => exporters.Add(extension, new(group, export));

    public Registration? Find(string path) => exporters.GetValueOrDefault(System.IO.Path.GetExtension(path));
    public IEnumerable<string> Groups => exporters.Values.Select(e => e.Group).Distinct();
}

public static class PackExporter
{
    public static void Register(ArchiveRegistry registry)
    {
        registry.Register(".fpk", "FPK", Export);
        registry.Register(".fpkd", "FPK", Export);
    }

    private static int Field(ReadOnlySpan<byte> record, int offset)
        => checked((int)BitConverter.ToUInt64(record.Slice(offset)));

    private static string Name(ReadOnlySpan<byte> data, ReadOnlySpan<byte> pair)
        => Encoding.UTF8.GetString(data.Slice(Field(pair, 0), Field(pair, 8))).TrimEnd('\0');

    private static void Export(ReadOnlySpan<byte> data, IArchiveOutput output)
    {
        if (!data.StartsWith("foxfpk"u8)) throw new InvalidDataException("Expected foxfpk");
        int count = BitConverter.ToInt32(data[36..]);
        int refs = BitConverter.ToInt32(data[40..]);
        var table = data.Slice(48, checked(count * 48 + refs * 16));
        var files = new string[count];
        var prerequisites = new string[refs];
        for (int i = 0; i < count; i++)
        {
            var row = table.Slice(i * 48, 48);
            files[i] = Name(data, row[16..]);
            output.Member(files[i], data.Slice(Field(row, 0), Field(row, 8)));
        }
        for (int i = 0; i < refs; i++)
            prerequisites[i] = Name(data, table[(count * 48 + i * 16)..]);
        output.PackList(prerequisites, files);
    }
}

using Fox.Archives;

namespace Fox.Anim;

public static class AnimationExporter
{
    public static void Register(ArchiveRegistry registry)
    {
        registry.Register(".mtar", "MTAR", Export);
        registry.Register(".caar", "CAAR", Export);
    }

    private static int Int(ReadOnlySpan<byte> data, int offset) => BitConverter.ToInt32(data[offset..]);
    private static int Units(ReadOnlySpan<byte> row, int offset) => 16 * BitConverter.ToUInt16(row[offset..]);

    private static void Export(ReadOnlySpan<byte> data, IArchiveOutput output)
    {
        if (data.IsEmpty) return;
        int count = Int(data, 4);
        bool mini = (data[19] & 0x10) != 0;
        int stride = mini ? 32 : 16;
        var table = data.Slice(32, checked(count * stride));
        // Mini entries share a skeleton/layout. Events live after all tracks, in a separate pool.
        var legacy = mini ? new LegacyGani(data) : null;
        var boundaries = new SortedSet<int> { data.Length };
        if (mini)
        {
            for (int i = 0; i < count; i++)
            {
                int offset = Int(table, i * stride + 24);
                if (offset != 0) boundaries.Add(offset);
            }
        }
        int[] events = boundaries.ToArray();
        for (int i = 0; i < count; i++)
        {
            var row = table.Slice(i * stride, stride);
            ulong code = BitConverter.ToUInt64(row);
            int start = Int(row, 8);
            if (start < 32 + table.Length) throw new InvalidDataException("Invalid animation offset");
            if (!mini)
            {
                output.Member(code, data.Slice(start, Int(row, 12)));
                continue;
            }

            if (Units(row, 18) != 0 || Units(row, 20) != 0)
                throw new InvalidDataException("Unsupported mini shader tracks");
            var tracks = data.Slice(start, Units(row, 12));
            var points = data.Slice(start + Units(row, 14), Units(row, 16));
            int ev = Int(row, 24);
            var payload = ev == 0 ? default : data[ev..events[Array.BinarySearch(events, ev) + 1]];
            output.Member(code, legacy!.Build(tracks, points, payload));
        }
    }
}

using static System.Buffers.Binary.BinaryPrimitives;

namespace Fox.Anim;

// Rebuild the FoxData form of a mini MTAR entry. Track data is relocated without requantization.
internal sealed class LegacyGani
{
    private const uint Root = 3933341002, Motion = 143688520, Unit = 3337172921, Events = 371357229;
    private const uint Skeleton = 2447659851, MotionPoints = 494270195, PointList = 3937479969, Parents = 4042487769;
    private const uint Layout = 1337830127, Associations = 999978884;
    private readonly byte[] layout;
    private readonly Dictionary<uint, uint> parents = new();
    private readonly uint[]? bones;

    private static int Int(ReadOnlySpan<byte> d, int at) => ReadInt32LittleEndian(d[at..]);
    private static uint Hash(ReadOnlySpan<byte> d, int at) => ReadUInt32LittleEndian(d[at..]);
    private static void Put(Span<byte> d, int at, int value) => WriteInt32LittleEndian(d[at..], value);
    private static int Align(int size) => checked((size + 15) & ~15);

    public LegacyGani(ReadOnlySpan<byte> archive)
    {
        int pos = Int(archive, 20);
        while (pos > 0)
        {
            var node = archive[pos..];
            var body = node.Slice(16, Int(node, 4));
            switch (Hash(node, 0))
            {
                case Layout:
                    layout = body.ToArray();
                    break;
                case Associations:
                    for (int j = 0; j < Int(body, 0); j++)
                        parents.Add(Hash(body, 4 + j * 8), Hash(body, 8 + j * 8));
                    break;
                case Skeleton:
                    bones = new uint[Int(body, 0)];
                    for (int j = 0; j < bones.Length; j++) bones[j] = Hash(body, 4 + j * 4);
                    break;
                default:
                    throw new InvalidDataException("Unknown MTAR shared node");
            }
            int next = Int(node, 8);
            if (next == 0) break;
            if (next < 16) throw new InvalidDataException("Invalid MTAR node link");
            pos = checked(pos + next);
        }
        if (layout == null) throw new InvalidDataException("Missing shared track layout");
    }

    private byte[] ExpandTracks(ReadOnlySpan<byte> mini)
    {
        int count = Int(layout, 0);
        int flags = 8 + mini[5] * 8;
        int descriptors = (flags + count + 3) & ~3;
        int payload = checked(descriptors + Int(layout, 4) * 4);
        var track = new byte[Align(layout.Length + mini.Length - payload)];
        layout.CopyTo(track, 0);
        Put(track, 12, Int(mini, 0));
        mini[payload..].CopyTo(track.AsSpan(layout.Length));

        int cursor = descriptors;
        for (int i = 0; i < count; i++)
        {
            int unit = Int(track, 20 + 4 * i);
            track[unit + 5] = mini[flags + i];
            for (int j = 0; j < track[unit + 4]; j++, cursor += 4)
            {
                int segment = unit + 8 + 8 * j;
                int delta = (int)(Hash(mini, cursor) >> 8);
                int target = cursor + delta;
                if (delta != 0 && (target < payload || target >= mini.Length))
                    throw new InvalidDataException("Invalid mini segment target");
                Put(track, segment, delta == 0 ? 0 : layout.Length + target - payload - segment);
                track[segment + 7] = mini[cursor];
            }
        }
        if (cursor != payload) throw new InvalidDataException("Segment count mismatch");
        return track;
    }

    private static byte[] NameList(uint[] names)
    {
        var data = new byte[Align(4 + names.Length * 8)];
        Put(data, 0, names.Length);
        for (int i = 0; i < names.Length; i++)
            WriteUInt32LittleEndian(data.AsSpan(4 + 8 * i), names[i]);
        return data;
    }

    public byte[] Build(ReadOnlySpan<byte> mini, ReadOnlySpan<byte> points, ReadOnlySpan<byte> events)
    {
        // FoxData header, ROOT, MOTION, then the two float parameters.
        using var file = new MemoryStream();
        using var w = new BinaryWriter(file);
        w.Write(201106130);
        w.Write(32);
        w.Write(0);
        w.Write(0L);
        w.Write(bones == null ? 1 : 0);
        w.Write(0L);
        int previous = 0;
        void Link(int at, int offset)
        {
            long end = file.Position;
            file.Position = at;
            w.Write(offset);
            file.Position = end;
        }
        void Node(uint name, int type, ReadOnlySpan<byte> payload, int parent = 80, int child = 0)
        {
            int here = checked((int)file.Position);
            if (previous != 0) Link(previous + 32, here - previous);
            w.Write(name);
            w.Write(0);
            w.Write(type);
            w.Write(payload.IsEmpty ? 0 : 48);
            w.Write(name == Events ? 0 : payload.Length);
            w.Write(parent == 0 ? 0 : parent - here);
            w.Write(child);
            w.Write(previous == 0 ? 0 : previous - here);
            w.Write(0);
            w.Write(name == Motion ? 48 : 0);
            w.Write(0L);
            w.Write(payload);
            if (parent == 80) previous = here;
        }
        Node(Root, 0, default, 0, 48);
        Node(Motion, 0, default, 32, 80);
        foreach (uint hash in new uint[] { 35201703, 3426329078 })
        {
            w.Write(hash == 35201703 ? 0x00100002 : 2);
            w.Write(hash);
            w.Write(0);
            uint value = 0;
            for (int i = 0; i < mini[5]; i++)
                if (Hash(mini, 8 + i * 8) == hash) value = Hash(mini, 12 + i * 8);
            w.Write(value);
        }

        if (!points.IsEmpty) Node(MotionPoints, 1, points);
        if (bones != null) Node(Skeleton, 0, NameList(bones));
        Node(Unit, 1, ExpandTracks(mini));
        if (!points.IsEmpty)
        {
            var names = new uint[Int(points, 0)];
            var parentNames = new uint[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                names[i] = Hash(points, Int(points, 20 + i * 4));
                parentNames[i] = parents[names[i]];
            }
            Node(Parents, 0, NameList(parentNames));
            Node(PointList, 0, NameList(names));
        }
        if (!events.IsEmpty) Node(Events, 3, events);
        Link(8, checked((int)file.Length));
        return file.ToArray();
    }
}

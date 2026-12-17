using System.Text;
using Fox.Archives;

namespace Fox.Gr;

public static class GraphicsExporter
{
    public static void Register(ArchiveRegistry registry)
    {
        registry.Register(".pftxs", "PFTXS", Textures);
        registry.Register(".fsop", "FSOP", Shaders);
    }

    private static int Int(ReadOnlySpan<byte> data, int offset) => BitConverter.ToInt32(data[offset..]);

    private static void Textures(ReadOnlySpan<byte> data, IArchiveOutput output)
    {
        if (!data.StartsWith("PFTX"u8) || BitConverter.ToSingle(data[4..]) < 2)
            throw new InvalidDataException("Expected PFTXS version 2");
        var textures = new List<ulong>();
        int start = Int(data, 8);
        for (int list = 0; list < Int(data, 12); list++)
        {
            var block = data.Slice(start, Int(data, start + 4));
            if (!block.StartsWith("TEXL"u8)) throw new InvalidDataException("Expected TEXL");
            int pos = 16;
            for (int i = 0; i < Int(block, 8); i++)
            {
                var texture = block.Slice(pos, Int(block, pos + 4));
                if (!texture.StartsWith("FTEX"u8)) throw new InvalidDataException("Expected FTEX");
                textures.Add(BitConverter.ToUInt64(texture[8..]));
                for (int j = 0; j < Int(texture, 16); j++)
                {
                    var row = texture.Slice(32 + j * 16, 16);
                    output.Member(BitConverter.ToUInt64(row), texture.Slice(Int(row, 8), Int(row, 12)));
                }
                pos += texture.Length;
            }
            start += block.Length;
        }
        output.TextureList(textures);
    }

    private static void Shaders(ReadOnlySpan<byte> data, IArchiveOutput output)
    {
        string directory = output.VirtualPath[..^5];
        while (!data.IsEmpty)
        {
            int length = data[0];
            string name = Encoding.UTF8.GetString(data.Slice(1, length)).TrimEnd('\0');
            data = data[(length + 1)..];
            foreach (string stage in new[] { "vs.vso", "ps.pso" })
            {
                int size = Int(data, 0);
                var bytes = data.Slice(4, size).ToArray();
                data = data[(4 + size)..];
                if (size == 0) continue;
                for (int i = 0; i < size; i++) bytes[i] ^= 0x9c;
                if (!bytes.AsSpan().StartsWith("DXBC"u8)) throw new InvalidDataException("Expected DXBC");
                output.Member($"{directory}/{name}_{stage}", bytes);
            }
        }
    }
}

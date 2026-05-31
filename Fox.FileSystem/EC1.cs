namespace Fox.FileSystem;

public unsafe static class EC1
{
    private static readonly uint[] DWXS = new uint[] { 0x41441043, 0x11C22050, 0xD05608C3, 0x532C7319 };
    private const uint DWBlockSize = sizeof(uint);
    private const uint DWCount = 4;
    private const uint DWLoopMask = DWCount - 1;
    private const uint DWLoopCount = 5;

    public static void SEHeader(byte* data, ulong dataSize, uint unitSize)
    {
        uint* blockData = (uint*)data;

        for (ulong i = 0; i < dataSize / DWBlockSize; i++)
        {
            ulong byteIndex = i * DWBlockSize;
            ulong unitIndex = byteIndex / unitSize;

            blockData[i] ^= DWXS[(unitIndex + byteIndex / DWLoopCount) & DWLoopMask];
        }
    }

    private static readonly ulong[] QWXS = new ulong[] { 0x65229958BB8ADEDB, 0x8812130208453206, 0x2C02F10C4C344955, 0xF38185834887F823 };
    private const uint QWBlockSize = sizeof(ulong);
    private const uint QWAlignMask = QWBlockSize - 1;
    private const uint QWCount = 4;
    private const uint QWLoopMask = QWCount - 1;
    private const uint QWLoopRate = 11;

    public static void SEContent(byte* data, uint dataSize, ulong startOffset, uint hash, bool forceSlow)
    {
        if (dataSize == 0)
            return;

        if (forceSlow)
        {
            for (uint i = 0; i < dataSize; i++)
            {
                ulong byteIndex = startOffset + i;
                ulong qwordIndex = byteIndex - (byteIndex & QWAlignMask);

                ulong key = QWXS[(hash + qwordIndex / QWLoopRate) & QWLoopMask];
                data[i] ^= ((byte*)&key)[byteIndex & QWAlignMask];
            }
        }
        else
        {
            ulong offset = startOffset;
            ulong end = (uint)startOffset + dataSize;

            // Fast path: process bytes in three stages
            // 1. Unaligned head: bytes until next 8-byte boundary
            ulong alignedStart = (offset + QWAlignMask) & ~QWAlignMask;

            if (alignedStart >= end)
            {
                // Region too small to hit an 8-byte boundary — just do byte-by-byte
                while (offset < end)
                {
                    ulong key = QWXS[(hash + offset / QWLoopRate) & QWLoopMask];
                    *data ^= ((byte*)&key)[offset & QWAlignMask];
                    data++;
                    offset++;
                }
                return;
            }

            // Head: partial bytes before alignment
            while (offset < alignedStart)
            {
                ulong key = QWXS[(hash + offset / QWLoopRate) & QWLoopMask];
                *data ^= ((byte*)&key)[offset & QWAlignMask];
                data++;
                offset++;
            }

            // 2. Aligned bulk: full 8-byte blocks
            ulong bulkCount = (end - alignedStart) / QWBlockSize;
            ulong* block = (ulong*)data;
            for (uint i = 0; i < bulkCount; i++, block++, offset += QWBlockSize)
            {
                *block ^= QWXS[(hash + offset / QWLoopRate) & QWLoopMask];
            }
            data = (byte*)block;

            // 3. Tail: remaining bytes after last full block
            while ((uint)offset < end)
            {
                ulong key = QWXS[(hash + offset / QWLoopRate) & QWLoopMask];
                *data ^= ((byte*)&key)[offset & QWAlignMask];
                data++;
                offset++;
            }
        }
    }
}

namespace SessionManager.Core;

/// <summary>The checksum that ZIP files use.</summary>
public static class Crc32
{
    private static readonly uint[] Table = [.. Enumerable.Range(0, 256).Select(Entry)];

    public static uint Compute(Stream content)
    {
        var checksum = uint.MaxValue;
        var buffer = new byte[81920];
        int count;
        while ((count = content.Read(buffer)) > 0)
        {
            foreach (var value in buffer.AsSpan(0, count))
            {
                checksum = Table[(byte)checksum ^ value] ^ (checksum >> 8);
            }
        }

        return ~checksum;
    }

    private static uint Entry(int index)
    {
        var entry = (uint)index;
        for (var bit = 0; bit < 8; bit++)
        {
            entry = (entry & 1) == 0 ? entry >> 1 : (entry >> 1) ^ 0xEDB88320;
        }

        return entry;
    }
}

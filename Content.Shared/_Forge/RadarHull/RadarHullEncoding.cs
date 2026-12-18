namespace Content.Shared._Forge.RadarHull;

/// <summary>
/// Run-length encoder/decoder for <see cref="ForgeRadarHullMapComponent"/> cell arrays.
/// </summary>
public static class RadarHullEncoding
{
    /// <summary>
    /// Maximum cells supported per grid snapshot to bound memory and network payload size.
    /// </summary>
    public const int MaxCells = 512 * 512;

    /// <summary>
    /// Encodes packed cell bytes into (value, runLength) byte pairs with run lengths up to 255.
    /// </summary>
    public static byte[] Encode(ReadOnlySpan<byte> cells)
    {
        if (cells.IsEmpty)
            return Array.Empty<byte>();

        var runs = new List<byte>(Math.Min(cells.Length * 2, 1024));
        var index = 0;

        while (index < cells.Length)
        {
            var value = cells[index];
            var length = 1;

            while (index + length < cells.Length && cells[index + length] == value && length < byte.MaxValue)
            {
                length++;
            }

            runs.Add(value);
            runs.Add((byte) length);
            index += length;
        }

        return runs.ToArray();
    }

    /// <summary>
    /// Decodes RLE pairs into an array of <paramref name="count"/> cells (clamped to [0, <see cref="MaxCells"/>]).
    /// Truncated or malformed streams safely zero-pad any remaining cells.
    /// </summary>
    public static byte[] Decode(ReadOnlySpan<byte> runs, int count)
    {
        var clampedCount = Math.Clamp(count, 0, MaxCells);
        if (clampedCount == 0)
            return Array.Empty<byte>();

        var cells = new byte[clampedCount];
        var at = 0;

        for (var i = 0; i + 1 < runs.Length && at < clampedCount; i += 2)
        {
            var value = runs[i];
            var length = Math.Min(runs[i + 1], clampedCount - at);
            if (length <= 0)
                continue;

            Array.Fill(cells, value, at, length);
            at += length;
        }

        return cells;
    }

    /// <summary>
    /// Compares two nullable byte arrays by value.
    /// </summary>
    public static bool BytesEqual(byte[]? a, byte[]? b)
    {
        if (ReferenceEquals(a, b))
            return true;

        if (a == null || b == null)
            return false;

        return a.AsSpan().SequenceEqual(b.AsSpan());
    }
}

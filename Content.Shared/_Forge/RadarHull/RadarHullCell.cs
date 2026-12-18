namespace Content.Shared._Forge.RadarHull;

/// <summary>
/// Client detail level for interior-based radar hull rendering.
/// </summary>
public enum RadarHullRenderMode : byte
{
    Off = 0,
    Simplified = 1,
    Full = 2,
}

/// <summary>
/// Classification of a single grid tile in a radar hull snapshot (5 bits, values 0..31).
/// </summary>
public enum RadarHullCellKind : byte
{
    Empty = 0,
    Deck = 1,
    Bulkhead = 2,
    Thruster = 3,
    Weapon = 4,
    Reactor = 5,
    Shield = 6,
    Bridge = 7,
}

/// <summary>
/// Cardinal orientation encoded in a packed radar hull cell (2 bits, values 0..3).
/// </summary>
public enum RadarHullDir : byte
{
    South = 0,
    East = 1,
    North = 2,
    West = 3,
}

/// <summary>
/// Bit-packing helpers for <see cref="RadarHullCellKind"/>, <see cref="RadarHullDir"/>, and active state inside a single byte.
/// Bits 0..4: Kind, bits 5..6: Dir, bit 7: Active.
/// </summary>
public static class RadarHullCellPacking
{
    private const byte KindMask = 0x1F;
    private const int DirShift = 5;
    private const byte DirMask = 0x03;
    private const byte ActiveBit = 0x80;

    public static byte Pack(RadarHullCellKind kind, RadarHullDir dir = RadarHullDir.South, bool active = false)
    {
        var value = (byte) ((byte) kind & KindMask);
        value |= (byte) (((byte) dir & DirMask) << DirShift);
        if (active)
            value |= ActiveBit;

        return value;
    }

    public static RadarHullCellKind GetKind(byte packed)
    {
        return (RadarHullCellKind) (packed & KindMask);
    }

    public static RadarHullDir GetDir(byte packed)
    {
        return (RadarHullDir) ((packed >> DirShift) & DirMask);
    }

    public static bool IsActive(byte packed)
    {
        return (packed & ActiveBit) != 0;
    }

    public static RadarHullDir FromAngle(Angle localRotation)
    {
        return localRotation.GetCardinalDir() switch
        {
            Direction.South => RadarHullDir.South,
            Direction.East => RadarHullDir.East,
            Direction.North => RadarHullDir.North,
            Direction.West => RadarHullDir.West,
            _ => RadarHullDir.South,
        };
    }
}

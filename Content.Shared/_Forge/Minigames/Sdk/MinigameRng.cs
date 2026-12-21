namespace Content.Shared._Forge.Minigames;

/// <summary>
/// Bit-deterministic PRNG (SplitMix32) shared between client and server so seeded minigames reproduce
/// identical layouts, sequences, and simulations regardless of platform or prediction state.
/// </summary>
public struct MinigameRng
{
    private uint _state;

    public MinigameRng(int seed)
    {
        _state = unchecked((uint) seed);
    }

    public uint State
    {
        get => _state;
        set => _state = value;
    }

    public uint NextUInt()
    {
        _state = unchecked(_state + 0x9E3779B9u);
        var z = _state;
        z = unchecked((z ^ (z >> 16)) * 0x85EBCA6Bu);
        z = unchecked((z ^ (z >> 13)) * 0xC2B2AE35u);
        return z ^ (z >> 16);
    }

    /// <summary>Returns a float in [0, 1).</summary>
    public float NextFloat()
    {
        return (NextUInt() >> 8) * (1f / 16777216f);
    }

    /// <summary>Returns a float in [min, max).</summary>
    public float NextFloat(float min, float max)
    {
        return min + (max - min) * NextFloat();
    }

    /// <summary>Returns an integer in [minInclusive, maxExclusive).</summary>
    public int NextInt(int minInclusive, int maxExclusive)
    {
        if (maxExclusive <= minInclusive)
            return minInclusive;

        var range = (uint) (maxExclusive - minInclusive);
        return minInclusive + (int) (NextUInt() % range);
    }

    /// <summary>Returns true with probability <paramref name="probability"/> (clamped to 0..1).</summary>
    public bool Chance(float probability)
    {
        if (probability <= 0f)
            return false;
        if (probability >= 1f)
            return true;
        return NextFloat() < probability;
    }

    public T Pick<T>(ReadOnlySpan<T> items)
    {
        if (items.Length == 0)
            throw new ArgumentException("Cannot pick from an empty span.", nameof(items));

        return items[NextInt(0, items.Length)];
    }

    public T Pick<T>(IReadOnlyList<T> items)
    {
        if (items.Count == 0)
            throw new ArgumentException("Cannot pick from an empty list.", nameof(items));

        return items[NextInt(0, items.Count)];
    }
}

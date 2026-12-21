namespace Content.Shared._Forge.Minigames;

/// <summary>
/// Lightweight reusable interval/cooldown timer for minigame loops.
/// </summary>
public struct MinigameCooldown
{
    public float Duration;
    public float Remaining;

    public bool Ready => Remaining <= 0f;

    public float Progress => Duration <= 1e-6f ? 1f : MinigameMath.Clamp01(1f - Remaining / Duration);

    public MinigameCooldown(float duration, float initialRemaining = 0f)
    {
        Duration = MathF.Max(0f, duration);
        Remaining = MathF.Max(0f, initialRemaining);
    }

    public void Tick(float dt)
    {
        if (Remaining > 0f)
            Remaining = MathF.Max(0f, Remaining - MathF.Max(0f, dt));
    }

    public bool TryConsume()
    {
        if (Remaining > 0f)
            return false;

        Remaining = Duration;
        return true;
    }

    public bool TickAndConsume(float dt)
    {
        Tick(dt);
        return TryConsume();
    }

    public void Reset(float? newDuration = null)
    {
        if (newDuration is { } d)
            Duration = MathF.Max(0f, d);

        Remaining = Duration;
    }

    public void Clear()
    {
        Remaining = 0f;
    }
}

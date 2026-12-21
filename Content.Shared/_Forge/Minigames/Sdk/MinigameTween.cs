namespace Content.Shared._Forge.Minigames;

/// <summary>
/// Simple scalar tween with pluggable easing function.
/// </summary>
public struct MinigameTween
{
    public float From;
    public float To;
    public float Duration;
    public float Elapsed;
    public Func<float, float>? Easing;

    public bool Finished => Elapsed >= Duration;

    public float NormalizedTime => Duration <= 1e-6f ? 1f : MinigameMath.Clamp01(Elapsed / Duration);

    public float Value
    {
        get
        {
            var t = NormalizedTime;
            var eased = Easing != null ? Easing(t) : t;
            return MinigameMath.Lerp(From, To, eased);
        }
    }

    public MinigameTween(float from, float to, float duration, Func<float, float>? easing = null)
    {
        From = from;
        To = to;
        Duration = MathF.Max(0f, duration);
        Elapsed = 0f;
        Easing = easing;
    }

    public float Update(float dt)
    {
        Elapsed = MathF.Min(Duration, Elapsed + MathF.Max(0f, dt));
        return Value;
    }

    public void Restart(float from, float to, float duration, Func<float, float>? easing = null)
    {
        From = from;
        To = to;
        Duration = MathF.Max(0f, duration);
        Elapsed = 0f;
        Easing = easing;
    }
}

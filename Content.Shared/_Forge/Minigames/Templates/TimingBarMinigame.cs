using Robust.Shared.Serialization;

namespace Content.Shared._Forge.Minigames;

/// <summary>
/// Multi-stage timing bar (skill-check) template. Client simulates smoothly at 60 FPS and submits hit timestamps;
/// the server deterministically recomputes cursor positions from the session seed.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class TimingBarMinigameConfig : ForgeMinigameConfig
{
    [DataField]
    public int Stages = 3;

    [DataField]
    public float CursorSpeed = 1.15f;

    [DataField]
    public float SpeedStepPerStage = 0.18f;

    [DataField]
    public bool Oscillate = true;

    [DataField]
    public float ZoneWidth = 0.18f;

    [DataField]
    public float PerfectZoneWidth = 0.05f;

    [DataField]
    public int MaxMisses = 1;
}

public enum TimingBarHitGrade : byte
{
    Miss,
    Good,
    Perfect,
}

[Serializable, NetSerializable]
public readonly record struct TimingBarHitSample(int Stage, float StageElapsedSeconds);

[Serializable, NetSerializable]
public sealed class TimingBarProof : ForgeMinigameProof
{
    public List<TimingBarHitSample> Hits;

    public TimingBarProof(List<TimingBarHitSample> hits)
    {
        Hits = hits;
    }
}

public static class TimingBarMath
{
    public static int EffectiveStages(TimingBarMinigameConfig config)
    {
        return Math.Clamp(config.Stages, 1, 12);
    }

    public static int EffectiveMaxMisses(TimingBarMinigameConfig config)
    {
        return Math.Clamp(config.MaxMisses, 0, 10);
    }

    public static float ComputeQuality(int stages, int perfects, int misses)
    {
        return MinigameMath.Clamp01(0.55f + 0.45f * (perfects / (float) stages) - 0.12f * misses);
    }

    public static float EffectiveSpeed(TimingBarMinigameConfig config, float difficultyMultiplier, int stage)
    {
        var diff = MathF.Max(0.25f, config.Difficulty * difficultyMultiplier);
        return MathF.Max(0.2f, (config.CursorSpeed + config.SpeedStepPerStage * stage) * diff);
    }

    public static (float Start, float End, float PerfectStart, float PerfectEnd) GetTargetZone(
        int seed,
        TimingBarMinigameConfig config,
        float difficultyMultiplier,
        int stage)
    {
        var rng = new MinigameRng(seed ^ (stage * 7919 + 104729));
        var diff = MathF.Max(0.35f, config.Difficulty * difficultyMultiplier);
        var width = Math.Clamp(config.ZoneWidth / MathF.Sqrt(diff), 0.06f, 0.6f);
        var perfectWidth = Math.Clamp(config.PerfectZoneWidth / MathF.Sqrt(diff), 0.02f, width * 0.65f);

        var start = rng.NextFloat(0.14f, MathF.Max(0.15f, 0.86f - width));
        var end = start + width;
        var center = (start + end) * 0.5f;
        return (start, end, center - perfectWidth * 0.5f, center + perfectWidth * 0.5f);
    }

    public static float EvaluateCursor(
        TimingBarMinigameConfig config,
        float difficultyMultiplier,
        int stage,
        float stageElapsedSeconds)
    {
        var t = MathF.Max(0f, stageElapsedSeconds) * EffectiveSpeed(config, difficultyMultiplier, stage);
        if (!config.Oscillate)
            return t - MathF.Floor(t);

        var cycle = t % 2f;
        return cycle <= 1f ? cycle : 2f - cycle;
    }

    public static TimingBarHitGrade EvaluateHit(
        int seed,
        TimingBarMinigameConfig config,
        float difficultyMultiplier,
        int stage,
        float stageElapsedSeconds)
    {
        var pos = EvaluateCursor(config, difficultyMultiplier, stage, stageElapsedSeconds);
        var (start, end, perfectStart, perfectEnd) = GetTargetZone(seed, config, difficultyMultiplier, stage);
        if (pos >= perfectStart && pos <= perfectEnd)
            return TimingBarHitGrade.Perfect;
        if (pos >= start && pos <= end)
            return TimingBarHitGrade.Good;
        return TimingBarHitGrade.Miss;
    }
}

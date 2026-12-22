using Robust.Shared.Serialization;

namespace Content.Shared._Forge.Minigames;

/// <summary>
/// Hold-to-balance gauge template (fishing, anesthesia dosing, drilling, reactor tuning, lock tension).
/// Player holds primary input/mouse to raise the marker and keep it inside a drifting target zone until charge reaches 1.0.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class BalanceGaugeMinigameConfig : ForgeMinigameConfig
{
    [DataField]
    public float HoldAcceleration = 2.6f;

    [DataField]
    public float Gravity = 2.0f;

    [DataField]
    public float MaxVelocity = 1.6f;

    [DataField]
    public float TargetZoneHeight = 0.28f;

    [DataField]
    public float TargetDriftSpeed = 0.85f;

    [DataField]
    public float ChargeRate = 0.34f;

    [DataField]
    public float DrainRate = 0.22f;

    [DataField]
    public float StartCharge = 0.25f;

    [DataField]
    public float TargetCharge = 1f;
}

[Serializable, NetSerializable]
public readonly record struct BalanceSample(float TimeSeconds, float MarkerPos, bool Holding);

[Serializable, NetSerializable]
public sealed class BalanceGaugeProof : ForgeMinigameProof
{
    public List<BalanceSample> Samples;

    public BalanceGaugeProof(List<BalanceSample> samples)
    {
        Samples = samples;
    }
}

public readonly record struct BalanceWaveParams(
    float PhaseA,
    float PhaseB,
    float FreqA,
    float FreqB,
    float Speed,
    float HalfHeight);

public static class BalanceMath
{
    public const int MaxProofSamples = 512;

    public static float EffectiveZoneHeight(BalanceGaugeMinigameConfig config, float difficultyMultiplier)
    {
        var diff = MathF.Max(0.4f, config.Difficulty * difficultyMultiplier);
        return Math.Clamp(config.TargetZoneHeight / MathF.Sqrt(diff), 0.12f, 0.55f);
    }

    public static BalanceWaveParams CreateWaveParams(
        int seed,
        BalanceGaugeMinigameConfig config,
        float difficultyMultiplier)
    {
        var rng = new MinigameRng(seed ^ 0x41B91C);
        var phaseA = rng.NextFloat(0f, MathF.PI * 2f);
        var phaseB = rng.NextFloat(0f, MathF.PI * 2f);
        var freqA = rng.NextFloat(0.75f, 1.35f);
        var freqB = rng.NextFloat(1.45f, 2.15f);

        var sqrtDiff = MathF.Sqrt(MathF.Max(0.4f, config.Difficulty * difficultyMultiplier));
        var speed = config.TargetDriftSpeed * sqrtDiff;
        var half = Math.Clamp(config.TargetZoneHeight / sqrtDiff, 0.12f, 0.55f) * 0.5f;
        return new BalanceWaveParams(phaseA, phaseB, freqA, freqB, speed, half);
    }

    public static float GetZoneCenter(in BalanceWaveParams wave, float elapsedSeconds)
    {
        var oscillation = 0.65f * MathF.Sin(elapsedSeconds * wave.Speed * wave.FreqA + wave.PhaseA)
            + 0.35f * MathF.Sin(elapsedSeconds * wave.Speed * wave.FreqB + wave.PhaseB);

        var center = 0.5f + oscillation * (0.42f - wave.HalfHeight * 0.65f);
        return Math.Clamp(center, wave.HalfHeight + 0.02f, 1f - wave.HalfHeight - 0.02f);
    }

    public static bool IsInsideZone(in BalanceWaveParams wave, float elapsedSeconds, float markerPos)
    {
        var center = GetZoneCenter(in wave, elapsedSeconds);
        return markerPos >= center - wave.HalfHeight && markerPos <= center + wave.HalfHeight;
    }

    public static float GetZoneCenter(
        int seed,
        BalanceGaugeMinigameConfig config,
        float difficultyMultiplier,
        float elapsedSeconds)
    {
        var wave = CreateWaveParams(seed, config, difficultyMultiplier);
        return GetZoneCenter(in wave, elapsedSeconds);
    }

    public static bool IsInsideZone(
        int seed,
        BalanceGaugeMinigameConfig config,
        float difficultyMultiplier,
        float elapsedSeconds,
        float markerPos)
    {
        var wave = CreateWaveParams(seed, config, difficultyMultiplier);
        return IsInsideZone(in wave, elapsedSeconds, markerPos);
    }

    public static float ComputeQuality(float insideRatio)
    {
        return MinigameMath.Clamp01(0.45f + 0.55f * insideRatio);
    }

    public static int ComputeScore(float quality)
    {
        return (int) MathF.Round(quality * 1000f);
    }
}

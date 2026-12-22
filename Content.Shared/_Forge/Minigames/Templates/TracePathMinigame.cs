using System.Numerics;
using Robust.Shared.Serialization;

namespace Content.Shared._Forge.Minigames;

[Serializable, NetSerializable]
public enum TracePathPattern : byte
{
    BandageWrap,
    LinearCut,
    ZigZagSuture,
    Custom,
}

[Serializable, NetSerializable]
public enum TracePathTheme : byte
{
    Neutral,
    MedicalArm,
    Welding,
}

/// <summary>
/// Path-tracing template suitable for bandaging, suturing, cutting, or welding along a corridor.
/// Waypoints are normalized to [0..1] x [0..1].
/// </summary>
[Serializable, NetSerializable]
public sealed partial class TracePathMinigameConfig : ForgeMinigameConfig
{
    [DataField]
    public TracePathPattern Pattern = TracePathPattern.BandageWrap;

    [DataField]
    public TracePathTheme Theme = TracePathTheme.Neutral;

    [DataField]
    public int Loops = 3;

    [DataField]
    public float CorridorRadius = 0.085f;

    [DataField]
    public int Checkpoints = 5;

    [DataField]
    public float MinCoverage = 0.72f;

    /// <summary>
    /// Normalized waypoints used when <see cref="Pattern"/> is <see cref="TracePathPattern.Custom"/>.
    /// </summary>
    [DataField]
    public List<Vector2> CustomWaypoints = new();
}

[Serializable, NetSerializable]
public readonly record struct TraceSample(float X, float Y, float TimeSeconds);

[Serializable, NetSerializable]
public sealed class TracePathProof : ForgeMinigameProof
{
    public List<TraceSample> Samples;

    public TracePathProof(List<TraceSample> samples)
    {
        Samples = samples;
    }
}

public static class TracePathMath
{
    public const int MaxProofSamples = 512;
    public const float CheckpointRadiusMultiplier = 1.45f;

    public static float EffectiveCorridorRadius(TracePathMinigameConfig config, float difficultyMultiplier)
    {
        var diff = MathF.Max(0.4f, config.Difficulty * difficultyMultiplier);
        return Math.Clamp(config.CorridorRadius / MathF.Sqrt(diff), 0.03f, 0.2f);
    }

    public static float EffectiveMinCoverage(TracePathMinigameConfig config)
    {
        return Math.Clamp(config.MinCoverage, 0.2f, 0.98f);
    }

    public static float ComputeQuality(float coverage, float avgError, float corridor)
    {
        var errorFactor = MinigameMath.Clamp01(1f - avgError / (corridor * 1.6f));
        return MinigameMath.Clamp01(0.5f * coverage + 0.5f * errorFactor);
    }

    public static int ComputeScore(float quality, float checkpointsRatio)
    {
        return (int) MathF.Round(quality * 1000f * checkpointsRatio);
    }

    public static List<Vector2> BuildPath(int seed, TracePathMinigameConfig config, float difficultyMultiplier)
    {
        var rng = new MinigameRng(seed ^ 0x7A2E31);
        var points = new List<Vector2>();

        switch (config.Pattern)
        {
            case TracePathPattern.Custom when config.CustomWaypoints.Count >= 2:
            {
                foreach (var wp in config.CustomWaypoints)
                {
                    points.Add(new Vector2(MinigameMath.Clamp01(wp.X), MinigameMath.Clamp01(wp.Y)));
                }
                break;
            }
            case TracePathPattern.LinearCut:
            {
                var yBase = rng.NextFloat(0.38f, 0.62f);
                var amp = rng.NextFloat(0.05f, 0.14f);
                var steps = Math.Clamp(config.Loops * 3, 6, 18);
                for (var i = 0; i <= steps; i++)
                {
                    var t = i / (float) steps;
                    var x = MinigameMath.Lerp(0.12f, 0.88f, t);
                    var y = Math.Clamp(yBase + MathF.Sin(t * MathF.PI * 2f) * amp, 0.15f, 0.85f);
                    points.Add(new Vector2(x, y));
                }
                break;
            }
            case TracePathPattern.ZigZagSuture:
            {
                var zigZags = Math.Clamp(config.Loops * 2, 4, 12);
                for (var i = 0; i <= zigZags; i++)
                {
                    var t = i / (float) zigZags;
                    var x = MinigameMath.Lerp(0.14f, 0.86f, t);
                    var y = (i % 2 == 0) ? 0.30f : 0.70f;
                    y = Math.Clamp(y + rng.NextFloat(-0.04f, 0.04f), 0.18f, 0.82f);
                    points.Add(new Vector2(x, y));
                }
                break;
            }
            default:
            {
                // Bandage wrap spiral moving across a horizontal limb silhouette.
                var loops = Math.Clamp(config.Loops, 2, 6);
                var segments = loops * 2;
                for (var i = 0; i <= segments; i++)
                {
                    var t = i / (float) segments;
                    var x = MinigameMath.Lerp(0.16f, 0.84f, t);
                    var y = (i % 2 == 0) ? 0.28f : 0.72f;
                    y = Math.Clamp(y + rng.NextFloat(-0.03f, 0.03f), 0.18f, 0.82f);
                    points.Add(new Vector2(x, y));
                }
                break;
            }
        }

        return points;
    }

    public static List<Vector2> BuildCheckpoints(IReadOnlyList<Vector2> path, int count)
    {
        var checkpoints = new List<Vector2>();
        if (path.Count < 2)
            return checkpoints;

        var total = Math.Clamp(count, 2, 16);
        if (path.Count == total)
        {
            for (var i = 0; i < path.Count; i++)
            {
                checkpoints.Add(path[i]);
            }

            return checkpoints;
        }

        var totalLength = PolylineLength(path);
        if (totalLength <= 1e-6f)
            return checkpoints;

        for (var i = 0; i < total; i++)
        {
            var targetDist = totalLength * (i / (float) (total - 1));
            checkpoints.Add(SampleAtDistance(path, targetDist));
        }

        return checkpoints;
    }

    public static float PolylineLength(IReadOnlyList<Vector2> path)
    {
        var len = 0f;
        for (var i = 0; i < path.Count - 1; i++)
        {
            len += Vector2.Distance(path[i], path[i + 1]);
        }

        return len;
    }

    private static Vector2 SampleAtDistance(IReadOnlyList<Vector2> path, float distance)
    {
        var walked = 0f;
        for (var i = 0; i < path.Count - 1; i++)
        {
            var seg = Vector2.Distance(path[i], path[i + 1]);
            if (walked + seg >= distance && seg > 1e-6f)
            {
                var t = (distance - walked) / seg;
                return Vector2.Lerp(path[i], path[i + 1], t);
            }

            walked += seg;
        }

        return path[^1];
    }
}

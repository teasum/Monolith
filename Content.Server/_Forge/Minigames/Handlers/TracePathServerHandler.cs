using System.Numerics;
using Content.Shared._Forge.Minigames;

namespace Content.Server._Forge.Minigames.Handlers;

public sealed class TracePathServerHandler : ForgeMinigameServerHandler<TracePathMinigameConfig>
{
    private const float MaxNormalizedSpeed = 8.5f;

    protected override ForgeMinigameValidationResult Validate(
        ForgeMinigameSession session,
        TracePathMinigameConfig config,
        ForgeMinigameFinishNetworkEvent request)
    {
        if (request.Proof is not TracePathProof proof)
            return ForgeMinigameValidationResult.Reject("Missing TracePathProof.");

        if (proof.Samples.Count == 0 || proof.Samples.Count > TracePathMath.MaxProofSamples)
            return ForgeMinigameValidationResult.Reject("Invalid trace sample count.");

        var path = TracePathMath.BuildPath(session.Seed, config, session.DifficultyMultiplier);
        if (path.Count < 2)
            return ForgeMinigameValidationResult.Reject("Configured path has fewer than two points.");

        var corridor = TracePathMath.EffectiveCorridorRadius(config, session.DifficultyMultiplier);
        var checkpoints = TracePathMath.BuildCheckpoints(path, config.Checkpoints);
        var checkpointRadius = corridor * 1.45f;
        var nextCheckpoint = 0;

        var totalDistError = 0f;
        var insideCount = 0;
        var lastTime = -1f;
        Vector2? lastPos = null;

        for (var i = 0; i < proof.Samples.Count; i++)
        {
            var sample = proof.Samples[i];
            if (!MinigameMath.IsFinite(sample.X) || !MinigameMath.IsFinite(sample.Y) || !MinigameMath.IsFinite(sample.TimeSeconds))
                return ForgeMinigameValidationResult.Reject("Non-finite trace sample.");

            if (sample.TimeSeconds < 0f || sample.TimeSeconds < lastTime - 0.001f)
                return ForgeMinigameValidationResult.Reject("Non-monotonic trace sample time.");

            var pos = new Vector2(sample.X, sample.Y);
            if (lastPos is { } prev && sample.TimeSeconds - lastTime > 0.01f)
            {
                var dt = sample.TimeSeconds - lastTime;
                var speed = Vector2.Distance(prev, pos) / dt;
                if (speed > MaxNormalizedSpeed)
                    return ForgeMinigameValidationResult.Reject($"Trace cursor speed exceeded limit ({speed:0.0}).");
            }

            var dist = MinigameMath.DistanceToPolyline(pos, path);
            totalDistError += dist;
            if (dist <= corridor)
                insideCount++;

            while (nextCheckpoint < checkpoints.Count && Vector2.Distance(pos, checkpoints[nextCheckpoint]) <= checkpointRadius)
            {
                nextCheckpoint++;
            }

            lastTime = sample.TimeSeconds;
            lastPos = pos;
        }

        var coverage = insideCount / (float) proof.Samples.Count;
        var avgError = totalDistError / proof.Samples.Count;
        var checkpointsRatio = checkpoints.Count > 0 ? nextCheckpoint / (float) checkpoints.Count : 1f;
        var allCheckpoints = nextCheckpoint >= checkpoints.Count;

        var minCoverage = Math.Clamp(config.MinCoverage, 0.2f, 0.98f);
        var succeeded = allCheckpoints && coverage >= minCoverage;

        var errorFactor = MinigameMath.Clamp01(1f - avgError / (corridor * 1.6f));
        var quality = succeeded
            ? MinigameMath.Clamp01(0.5f * coverage + 0.5f * errorFactor)
            : 0f;

        var score = (int) MathF.Round(quality * 1000f * checkpointsRatio);
        var metrics = new Dictionary<string, float>
        {
            ["coverage"] = coverage,
            ["checkpoints"] = nextCheckpoint,
            ["checkpointsTotal"] = checkpoints.Count,
            ["avgError"] = avgError,
        };

        return ForgeMinigameValidationResult.Accept(
            succeeded ? ForgeMinigameOutcome.Succeeded : ForgeMinigameOutcome.Failed,
            quality,
            score,
            null,
            metrics);
    }
}

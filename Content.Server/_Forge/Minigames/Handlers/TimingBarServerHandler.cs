using Content.Shared._Forge.Minigames;

namespace Content.Server._Forge.Minigames.Handlers;

public sealed class TimingBarServerHandler : ForgeMinigameServerHandler<TimingBarMinigameConfig>
{
    protected override ForgeMinigameValidationResult Validate(
        ForgeMinigameSession session,
        TimingBarMinigameConfig config,
        ForgeMinigameFinishNetworkEvent request)
    {
        if (request.Proof is not TimingBarProof proof)
            return ForgeMinigameValidationResult.Reject("Missing TimingBarProof.");

        var stages = Math.Clamp(config.Stages, 1, 12);
        var maxMisses = Math.Clamp(config.MaxMisses, 0, 10);
        var maxEntries = stages + maxMisses + 1;

        if (proof.Hits.Count > maxEntries)
            return ForgeMinigameValidationResult.Reject("Too many timing hit entries.");

        var cleared = 0;
        var misses = 0;
        var perfects = 0;
        var totalScore = 0;
        var lastTime = -1f;
        var failedByMisses = false;

        foreach (var hit in proof.Hits)
        {
            if (hit.Stage < 0 || hit.Stage >= stages)
                return ForgeMinigameValidationResult.Reject("Hit stage index out of range.");

            if (!MinigameMath.IsFinite(hit.StageElapsedSeconds) || hit.StageElapsedSeconds < 0f)
                return ForgeMinigameValidationResult.Reject("Invalid hit timestamp.");

            if (hit.Stage == cleared && hit.StageElapsedSeconds < lastTime - 0.001f)
                return ForgeMinigameValidationResult.Reject("Non-monotonic hit timestamp.");

            if (hit.Stage != cleared)
                return ForgeMinigameValidationResult.Reject("Out-of-order timing stage.");

            if (failedByMisses)
                return ForgeMinigameValidationResult.Reject("Unexpected timing hit after max misses exceeded.");

            var grade = TimingBarMath.EvaluateHit(
                session.Seed,
                config,
                session.DifficultyMultiplier,
                hit.Stage,
                hit.StageElapsedSeconds);

            if (grade == TimingBarHitGrade.Perfect)
            {
                perfects++;
                totalScore += 200;
                cleared++;
                lastTime = -1f;
            }
            else if (grade == TimingBarHitGrade.Good)
            {
                totalScore += 100;
                cleared++;
                lastTime = -1f;
            }
            else
            {
                misses++;
                lastTime = hit.StageElapsedSeconds;
                if (misses > maxMisses)
                    failedByMisses = true;
            }
        }

        if (failedByMisses)
        {
            var failMetrics = new Dictionary<string, float>
            {
                ["cleared"] = cleared,
                ["misses"] = misses,
                ["perfects"] = perfects,
            };
            return ForgeMinigameValidationResult.Accept(ForgeMinigameOutcome.Failed, 0f, totalScore, null, failMetrics);
        }

        var succeeded = cleared >= stages;
        var quality = succeeded
            ? MinigameMath.Clamp01(0.55f + 0.45f * (perfects / (float) stages) - 0.12f * misses)
            : 0f;

        var metrics = new Dictionary<string, float>
        {
            ["cleared"] = cleared,
            ["misses"] = misses,
            ["perfects"] = perfects,
        };

        return ForgeMinigameValidationResult.Accept(
            succeeded ? ForgeMinigameOutcome.Succeeded : ForgeMinigameOutcome.Failed,
            quality,
            totalScore,
            null,
            metrics);
    }
}

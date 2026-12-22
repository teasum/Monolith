using Content.Shared._Forge.Minigames;

namespace Content.Server._Forge.Minigames.Handlers;

public sealed class BalanceGaugeServerHandler : ForgeMinigameServerHandler<BalanceGaugeMinigameConfig>
{
    protected override ForgeMinigameValidationResult Validate(
        ForgeMinigameSession session,
        BalanceGaugeMinigameConfig config,
        ForgeMinigameFinishNetworkEvent request)
    {
        if (request.Proof is not BalanceGaugeProof proof)
            return ForgeMinigameValidationResult.Reject("Missing BalanceGaugeProof.");

        if (proof.Samples.Count < 2 || proof.Samples.Count > BalanceMath.MaxProofSamples)
            return ForgeMinigameValidationResult.Reject("Invalid balance sample count.");

        var wave = BalanceMath.CreateWaveParams(session.Seed, config, session.DifficultyMultiplier);
        var charge = Math.Clamp(config.StartCharge, 0f, config.TargetCharge);
        var lastTime = -1f;
        var insideTime = 0f;
        var totalTime = 0f;
        var maxExpectedSpeed = MathF.Max(1.0f, config.MaxVelocity * 1.8f);
        BalanceSample? prev = null;

        for (var i = 0; i < proof.Samples.Count; i++)
        {
            var s = proof.Samples[i];
            if (!float.IsFinite(s.TimeSeconds) || !float.IsFinite(s.MarkerPos))
                return ForgeMinigameValidationResult.Reject("Non-finite balance sample.");

            if (s.TimeSeconds < 0f || s.TimeSeconds < lastTime - 0.001f)
                return ForgeMinigameValidationResult.Reject("Non-monotonic balance timestamp.");

            if (s.MarkerPos < -0.05f || s.MarkerPos > 1.05f)
                return ForgeMinigameValidationResult.Reject("Marker position out of bounds.");

            if (prev is { } p)
            {
                var dt = s.TimeSeconds - p.TimeSeconds;
                if (dt > 0.005f)
                {
                    var speed = MathF.Abs(s.MarkerPos - p.MarkerPos) / dt;
                    if (speed > maxExpectedSpeed)
                        return ForgeMinigameValidationResult.Reject("Balance marker moved faster than physics limit.");

                    var midT = (p.TimeSeconds + s.TimeSeconds) * 0.5f;
                    var midPos = (p.MarkerPos + s.MarkerPos) * 0.5f;
                    totalTime += dt;

                    if (BalanceMath.IsInsideZone(in wave, midT, midPos))
                    {
                        insideTime += dt;
                        charge = MathF.Min(config.TargetCharge, charge + config.ChargeRate * dt);
                    }
                    else
                    {
                        charge = MathF.Max(0f, charge - config.DrainRate * dt);
                    }
                }
            }

            lastTime = s.TimeSeconds;
            prev = s;
        }

        var succeeded = charge >= config.TargetCharge * 0.94f;
        var ratio = totalTime > 1e-4f ? MinigameMath.Clamp01(insideTime / totalTime) : 0f;
        var quality = succeeded ? BalanceMath.ComputeQuality(ratio) : 0f;
        var score = BalanceMath.ComputeScore(quality);

        return ForgeMinigameValidationResult.Accept(
            succeeded ? ForgeMinigameOutcome.Succeeded : ForgeMinigameOutcome.Failed,
            quality,
            score,
            null,
            new Dictionary<string, float>
            {
                ["charge"] = charge,
                ["insideRatio"] = ratio,
            });
    }
}

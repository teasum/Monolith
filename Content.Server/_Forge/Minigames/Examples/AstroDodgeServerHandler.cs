using Content.Shared._Forge.Minigames;

namespace Content.Server._Forge.Minigames.Examples;

/// <summary>
/// Server replay validator for the reference AstroDodge 2D arcade minigame.
/// Re-simulates the player's RLE input log from the session seed and enforces the authoritative score and outcome.
/// </summary>
public sealed class AstroDodgeServerHandler : ForgeMinigameServerHandler<AstroDodgeConfig>
{
    protected override ForgeMinigameValidationResult Validate(
        ForgeMinigameSession session,
        AstroDodgeConfig config,
        ForgeMinigameFinishNetworkEvent request)
    {
        if (request.Proof is not AstroDodgeProof proof)
            return ForgeMinigameValidationResult.Reject("Missing AstroDodgeProof.");

        if (!AstroDodgeSim.Replay(session.Seed, config, session.DifficultyMultiplier, proof, out var sim, out var error))
            return ForgeMinigameValidationResult.Reject(error ?? "AstroDodge replay failed.");

        var outcome = sim.Won ? ForgeMinigameOutcome.Succeeded : ForgeMinigameOutcome.Failed;
        var quality = AstroDodgeSim.ComputeQuality(config, sim.Won, sim.Score);

        return ForgeMinigameValidationResult.Accept(
            outcome,
            quality,
            sim.Score,
            null,
            new Dictionary<string, float>
            {
                ["wave"] = sim.Wave,
                ["ticks"] = sim.Tick,
                ["lives"] = sim.Lives,
            });
    }
}

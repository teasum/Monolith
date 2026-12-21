using Content.Shared._Forge.Minigames;

namespace Content.Server._Forge.Minigames;

/// <summary>
/// Automatic fallback validator used for any <see cref="ForgeMinigameAuthorityMode.ClientSimulatedValidated"/> game
/// that does not register a custom <see cref="ForgeMinigameServerHandler{TConfig}"/>.
/// Session ownership, duplicate submission, interrupts, and timing windows are already enforced by <see cref="ServerForgeMinigameSystem"/>.
/// </summary>
public sealed class DefaultForgeMinigameServerHandler : IForgeMinigameServerHandler
{
    public static readonly DefaultForgeMinigameServerHandler Instance = new();

    public Type ConfigType => typeof(ForgeMinigameConfig);

    public ForgeMinigameValidationResult ValidateClientFinish(
        ForgeMinigameSession session,
        ForgeMinigameFinishNetworkEvent request)
    {
        return ValidateBasic(session.Config, request);
    }

    public IForgeMinigameAuthoritativeInstance? CreateAuthoritativeInstance(ForgeMinigameSession session)
    {
        return null;
    }

    public static ForgeMinigameValidationResult ValidateBasic(
        ForgeMinigameConfig config,
        ForgeMinigameFinishNetworkEvent request)
    {
        if (request.ClaimedOutcome is not (ForgeMinigameOutcome.Succeeded or ForgeMinigameOutcome.Failed))
            return ForgeMinigameValidationResult.Reject("Invalid claimed outcome.");

        if (!MinigameMath.IsFinite(request.ClaimedQuality))
            return ForgeMinigameValidationResult.Reject("Non-finite quality.");

        var quality = MinigameMath.Clamp01(request.ClaimedQuality);
        var maxScore = Math.Max(0, config.MaxScore);
        var score = Math.Clamp(request.ClaimedScore, 0, maxScore);
        return ForgeMinigameValidationResult.Accept(request.ClaimedOutcome, quality, score);
    }
}

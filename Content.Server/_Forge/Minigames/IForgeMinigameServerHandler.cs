using Content.Shared._Forge.Minigames;

namespace Content.Server._Forge.Minigames;

/// <summary>
/// Server validation outcome produced when a client submits a completed <see cref="ForgeMinigameAuthorityMode.ClientSimulatedValidated"/> game.
/// </summary>
public readonly struct ForgeMinigameValidationResult
{
    public readonly bool Accepted;
    public readonly ForgeMinigameOutcome Outcome;
    public readonly float Quality;
    public readonly int Score;
    public readonly string? Reason;
    public readonly string? SummaryText;
    public readonly Dictionary<string, float>? Metrics;
    public readonly ForgeMinigamePayload? ResultPayload;

    public ForgeMinigameValidationResult(
        bool accepted,
        ForgeMinigameOutcome outcome,
        float quality,
        int score,
        string? reason = null,
        string? summaryText = null,
        Dictionary<string, float>? metrics = null,
        ForgeMinigamePayload? resultPayload = null)
    {
        Accepted = accepted;
        Outcome = outcome;
        Quality = MinigameMath.Clamp01(quality);
        Score = Math.Max(0, score);
        Reason = reason;
        SummaryText = summaryText;
        Metrics = metrics;
        ResultPayload = resultPayload;
    }

    public static ForgeMinigameValidationResult Accept(
        ForgeMinigameOutcome outcome,
        float quality,
        int score = 0,
        string? summaryText = null,
        Dictionary<string, float>? metrics = null,
        ForgeMinigamePayload? resultPayload = null)
    {
        return new ForgeMinigameValidationResult(true, outcome, quality, score, null, summaryText, metrics, resultPayload);
    }

    public static ForgeMinigameValidationResult Reject(string reason)
    {
        return new ForgeMinigameValidationResult(false, ForgeMinigameOutcome.Rejected, 0f, 0, reason);
    }
}

/// <summary>
/// Server-side runtime instance for a <see cref="ForgeMinigameAuthorityMode.ServerAuthoritative"/> game.
/// </summary>
public interface IForgeMinigameAuthoritativeInstance
{
    bool IsFinished { get; }
    ForgeMinigameOutcome Outcome { get; }
    float Quality { get; }
    int Score { get; }
    string? SummaryText { get; }

    ForgeMinigameStateSnapshot GetSnapshot();
    void HandleInput(ForgeMinigameInput input);
    void Tick(float dt, out bool dirty);
}

/// <summary>
/// Optional per-config server validator and/or authoritative runner. Discovered automatically via <c>IReflectionManager</c>.
/// Games without a handler automatically fall back to <see cref="DefaultForgeMinigameServerHandler"/>.
/// </summary>
public interface IForgeMinigameServerHandler
{
    Type ConfigType { get; }
    ForgeMinigameValidationResult ValidateClientFinish(ForgeMinigameSession session, ForgeMinigameFinishNetworkEvent request);
    IForgeMinigameAuthoritativeInstance? CreateAuthoritativeInstance(ForgeMinigameSession session);
}

/// <summary>
/// Strongly typed base class for server minigame handlers. Override <see cref="Validate"/> for
/// <see cref="ForgeMinigameAuthorityMode.ClientSimulatedValidated"/> and/or <see cref="CreateInstance"/> for
/// <see cref="ForgeMinigameAuthorityMode.ServerAuthoritative"/>.
/// </summary>
public abstract class ForgeMinigameServerHandler<TConfig> : IForgeMinigameServerHandler
    where TConfig : ForgeMinigameConfig
{
    public Type ConfigType => typeof(TConfig);

    public ForgeMinigameValidationResult ValidateClientFinish(
        ForgeMinigameSession session,
        ForgeMinigameFinishNetworkEvent request)
    {
        if (session.Config is not TConfig config)
            return ForgeMinigameValidationResult.Reject($"Config type mismatch (expected {typeof(TConfig).Name}).");

        return Validate(session, config, request);
    }

    public IForgeMinigameAuthoritativeInstance? CreateAuthoritativeInstance(ForgeMinigameSession session)
    {
        if (session.Config is not TConfig config)
            return null;

        return CreateInstance(session, config);
    }

    protected virtual ForgeMinigameValidationResult Validate(
        ForgeMinigameSession session,
        TConfig config,
        ForgeMinigameFinishNetworkEvent request)
    {
        return DefaultForgeMinigameServerHandler.ValidateBasic(config, request);
    }

    protected virtual IForgeMinigameAuthoritativeInstance? CreateInstance(
        ForgeMinigameSession session,
        TConfig config)
    {
        return null;
    }
}

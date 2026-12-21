using Robust.Shared.Prototypes;

namespace Content.Shared._Forge.Minigames;

/// <summary>
/// Raised before a minigame session starts on the user (and distinct target/used/host entities).
/// Traits, skills, injuries, or upgraded tools can scale difficulty/time, alter interrupts, cancel launch,
/// or auto-pass the minigame without touching the minigame's own code.
/// </summary>
public sealed class ForgeMinigameModifyEvent : CancellableEntityEventArgs
{
    public readonly ProtoId<ForgeMinigamePrototype> PrototypeId;
    public readonly IReadOnlySet<string> Tags;
    public readonly EntityUid User;
    public readonly EntityUid? Target;
    public readonly EntityUid? Used;
    public readonly EntityUid? Host;

    public float DifficultyMultiplier = 1f;
    public float TimeLimitSeconds;
    public ForgeMinigameInterruptRules Interrupts;
    public bool AutoPass;
    public float AutoPassQuality = 1f;
    public string? CancelPopup;

    public ForgeMinigameModifyEvent(
        ProtoId<ForgeMinigamePrototype> prototypeId,
        IReadOnlySet<string> tags,
        EntityUid user,
        EntityUid? target,
        EntityUid? used,
        EntityUid? host,
        float timeLimitSeconds,
        ForgeMinigameInterruptRules interrupts)
    {
        PrototypeId = prototypeId;
        Tags = tags;
        User = user;
        Target = target;
        Used = used;
        Host = host;
        TimeLimitSeconds = timeLimitSeconds;
        Interrupts = interrupts;
    }
}

/// <summary>
/// Raised when an active minigame reports an intermediate stage or checkpoint (e.g., one bandage wrap or one lock pin).
/// </summary>
public sealed class ForgeMinigameProgressEvent : EntityEventArgs
{
    public readonly ForgeMinigameSessionId SessionId;
    public readonly ProtoId<ForgeMinigamePrototype> PrototypeId;
    public readonly EntityUid User;
    public readonly EntityUid? Target;
    public readonly EntityUid? Used;
    public readonly EntityUid? Host;
    public readonly int StageIndex;
    public readonly int StageCount;
    public readonly float StageQuality;
    public readonly ForgeMinigamePayload? Payload;

    public ForgeMinigameProgressEvent(
        ForgeMinigameSessionId sessionId,
        ProtoId<ForgeMinigamePrototype> prototypeId,
        EntityUid user,
        EntityUid? target,
        EntityUid? used,
        EntityUid? host,
        int stageIndex,
        int stageCount,
        float stageQuality,
        ForgeMinigamePayload? payload)
    {
        SessionId = sessionId;
        PrototypeId = prototypeId;
        User = user;
        Target = target;
        Used = used;
        Host = host;
        StageIndex = stageIndex;
        StageCount = stageCount;
        StageQuality = stageQuality;
        Payload = payload;
    }
}

/// <summary>
/// Base event raised on the caller's <c>EventTarget</c> (or broadcast) when a minigame finishes.
/// Mirror of <c>DoAfterEvent</c>: callers can subclass it to attach arbitrary gameplay context.
/// </summary>
public abstract partial class ForgeMinigameResultEvent : HandledEntityEventArgs
{
    public ForgeMinigameSessionId SessionId;
    public ProtoId<ForgeMinigamePrototype> PrototypeId;
    public ForgeMinigameOutcome Outcome;
    public ForgeMinigameCancelReason CancelReason;
    public float Quality;
    public int Score;
    public EntityUid User;
    public EntityUid? Target;
    public EntityUid? Used;
    public EntityUid? Host;

    /// <summary>
    /// If set to true while handling a <see cref="ForgeMinigameOutcome.Succeeded"/> result,
    /// the session restarts immediately with a fresh seed (matching <c>DoAfterEvent.Repeat</c>).
    /// </summary>
    public bool Repeat;

    public Dictionary<string, float> Metrics = new();
    public ForgeMinigamePayload? ResultPayload;
}

/// <summary>
/// Convenience result event for callers that do not need extra state fields.
/// </summary>
public sealed partial class SimpleForgeMinigameResultEvent : ForgeMinigameResultEvent
{
}

/// <summary>
/// Raised on a host entity (e.g., arcade cabinet, console, PDA loader) when a hosted minigame finishes.
/// Used for high scores, feedback audio, and rewards.
/// </summary>
public sealed class ForgeMinigameEndedEvent : EntityEventArgs
{
    public readonly ForgeMinigameSessionId SessionId;
    public readonly ProtoId<ForgeMinigamePrototype> PrototypeId;
    public readonly EntityUid User;
    public readonly ForgeMinigameOutcome Outcome;
    public readonly ForgeMinigameCancelReason CancelReason;
    public readonly float Quality;
    public readonly int Score;
    public bool IsNewHighScore;

    public ForgeMinigameEndedEvent(
        ForgeMinigameSessionId sessionId,
        ProtoId<ForgeMinigamePrototype> prototypeId,
        EntityUid user,
        ForgeMinigameOutcome outcome,
        ForgeMinigameCancelReason cancelReason,
        float quality,
        int score)
    {
        SessionId = sessionId;
        PrototypeId = prototypeId;
        User = user;
        Outcome = outcome;
        CancelReason = cancelReason;
        Quality = quality;
        Score = score;
    }
}

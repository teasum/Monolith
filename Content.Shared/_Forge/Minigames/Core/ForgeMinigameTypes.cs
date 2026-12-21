using Robust.Shared.Serialization;

namespace Content.Shared._Forge.Minigames;

/// <summary>
/// Unique identifier for an active minigame session.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct ForgeMinigameSessionId(int Value)
{
    public override string ToString()
    {
        return $"MG#{Value}";
    }
}

/// <summary>
/// Determines where a minigame's simulation logic executes and how results are trusted.
/// </summary>
[Serializable, NetSerializable]
public enum ForgeMinigameAuthorityMode : byte
{
    /// <summary>
    /// Simulation runs locally at 60 FPS using a server-supplied deterministic seed.
    /// On completion, the client submits a proof that the server validates (or accepts via the fallback handler).
    /// </summary>
    ClientSimulatedValidated,

    /// <summary>
    /// State, secrets, and win/loss logic live strictly on the server.
    /// The client sends inputs and renders authoritative snapshots (also streamed to spectators).
    /// </summary>
    ServerAuthoritative,
}

/// <summary>
/// Selects which client UI container hosts a running minigame.
/// </summary>
[Serializable, NetSerializable]
public enum ForgeMinigameDisplayMode : byte
{
    /// <summary>
    /// Compact floating widget docked above the hotbar so the player keeps view of the world.
    /// </summary>
    CompactOverlay,

    /// <summary>
    /// Lightweight centered window for action-bound minigames that need more space.
    /// </summary>
    ActionWindow,

    /// <summary>
    /// Full standalone arcade window with score, high score, pause/restart, and spectator banner.
    /// </summary>
    StandaloneWindow,
}

/// <summary>
/// Authoritative terminal outcome of a minigame session.
/// </summary>
[Serializable, NetSerializable]
public enum ForgeMinigameOutcome : byte
{
    Succeeded,
    Failed,
    Cancelled,
    TimedOut,
    Rejected,
}

/// <summary>
/// Reason a minigame session was interrupted or rejected.
/// </summary>
[Serializable, NetSerializable]
public enum ForgeMinigameCancelReason : byte
{
    None,
    PlayerClosed,
    Moved,
    OutOfRange,
    Damaged,
    HandChanged,
    ItemDropped,
    CannotInteract,
    Incapacitated,
    HostLostPower,
    EntityDeleted,
    Disconnected,
    Replaced,
    TimedOut,
    ValidationFailed,
}

/// <summary>
/// How <c>TryStart</c> behaves when the player already has an active minigame session.
/// </summary>
public enum ForgeMinigameDuplicatePolicy : byte
{
    Reject,
    CancelExisting,
}

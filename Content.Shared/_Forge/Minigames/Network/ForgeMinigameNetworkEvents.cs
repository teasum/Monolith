using System.Numerics;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Forge.Minigames;

// Non-generic abstract bases are required because RobustToolbox NetSerializer cannot serialize generic types.

/// <summary>Arbitrary game-specific payload sent on session start, stage progress, or result.</summary>
[Serializable, NetSerializable]
public abstract class ForgeMinigamePayload;

/// <summary>Client input command sent to a <see cref="ForgeMinigameAuthorityMode.ServerAuthoritative"/> game.</summary>
[Serializable, NetSerializable]
public abstract class ForgeMinigameInput;

/// <summary>Authoritative state snapshot pushed to the player and spectators.</summary>
[Serializable, NetSerializable]
public abstract class ForgeMinigameStateSnapshot;

/// <summary>Compact proof submitted by a <see cref="ForgeMinigameAuthorityMode.ClientSimulatedValidated"/> game.</summary>
[Serializable, NetSerializable]
public abstract class ForgeMinigameProof;

#region Server -> Client

[Serializable, NetSerializable]
public sealed class ForgeMinigameStartNetworkEvent : EntityEventArgs
{
    public required ForgeMinigameSessionId SessionId;
    public required ProtoId<ForgeMinigamePrototype> PrototypeId;
    public required int Seed;
    public required ForgeMinigameAuthorityMode Authority;
    public required ForgeMinigameDisplayMode Display;
    public bool CaptureKeyboard;
    public bool AllowPause;
    public bool AllowRestart;
    public float TimeLimitSeconds;
    public Vector2 PreferredSize;
    public required string Title;
    public string? Hint;
    public float DifficultyMultiplier = 1f;
    public ForgeMinigameConfig? ConfigOverride;
    public ForgeMinigamePayload? InitialPayload;
    public ForgeMinigameStateSnapshot? InitialSnapshot;
    public bool IsSpectator;
    public int HighScore;
}

[Serializable, NetSerializable]
public sealed class ForgeMinigameStateNetworkEvent : EntityEventArgs
{
    public ForgeMinigameSessionId SessionId;
    public ForgeMinigameStateSnapshot Snapshot;

    public ForgeMinigameStateNetworkEvent(ForgeMinigameSessionId sessionId, ForgeMinigameStateSnapshot snapshot)
    {
        SessionId = sessionId;
        Snapshot = snapshot;
    }
}

[Serializable, NetSerializable]
public sealed class ForgeMinigameEndNetworkEvent : EntityEventArgs
{
    public ForgeMinigameSessionId SessionId;
    public ForgeMinigameOutcome Outcome;
    public ForgeMinigameCancelReason CancelReason;
    public float Quality;
    public int Score;
    public bool IsNewHighScore;
    public string? SummaryText;

    public ForgeMinigameEndNetworkEvent(
        ForgeMinigameSessionId sessionId,
        ForgeMinigameOutcome outcome,
        ForgeMinigameCancelReason cancelReason,
        float quality,
        int score,
        bool isNewHighScore,
        string? summaryText = null)
    {
        SessionId = sessionId;
        Outcome = outcome;
        CancelReason = cancelReason;
        Quality = quality;
        Score = score;
        IsNewHighScore = isNewHighScore;
        SummaryText = summaryText;
    }
}

[Serializable, NetSerializable]
public sealed class ForgeMinigameCatalogEntry
{
    public ProtoId<ForgeMinigamePrototype> PrototypeId;
    public string Title;
    public int BestScore;
    public string? BestPlayer;
    public bool CanSpectate;

    public ForgeMinigameCatalogEntry(
        ProtoId<ForgeMinigamePrototype> prototypeId,
        string title,
        int bestScore,
        string? bestPlayer,
        bool canSpectate)
    {
        PrototypeId = prototypeId;
        Title = title;
        BestScore = bestScore;
        BestPlayer = bestPlayer;
        CanSpectate = canSpectate;
    }
}

[Serializable, NetSerializable]
public sealed class ForgeMinigameCatalogOpenNetworkEvent : EntityEventArgs
{
    public NetEntity HostNetEntity;
    public string Title;
    public List<ForgeMinigameCatalogEntry> Games;

    public ForgeMinigameCatalogOpenNetworkEvent(
        NetEntity hostNetEntity,
        string title,
        List<ForgeMinigameCatalogEntry> games)
    {
        HostNetEntity = hostNetEntity;
        Title = title;
        Games = games;
    }
}

#endregion

#region Client -> Server

[Serializable, NetSerializable]
public sealed class ForgeMinigameInputNetworkEvent : EntityEventArgs
{
    public ForgeMinigameSessionId SessionId;
    public ForgeMinigameInput Input;

    public ForgeMinigameInputNetworkEvent(ForgeMinigameSessionId sessionId, ForgeMinigameInput input)
    {
        SessionId = sessionId;
        Input = input;
    }
}

[Serializable, NetSerializable]
public sealed class ForgeMinigameProgressNetworkEvent : EntityEventArgs
{
    public ForgeMinigameSessionId SessionId;
    public int StageIndex;
    public int StageCount;
    public float StageQuality;
    public ForgeMinigamePayload? Payload;

    public ForgeMinigameProgressNetworkEvent(
        ForgeMinigameSessionId sessionId,
        int stageIndex,
        int stageCount,
        float stageQuality,
        ForgeMinigamePayload? payload = null)
    {
        SessionId = sessionId;
        StageIndex = stageIndex;
        StageCount = stageCount;
        StageQuality = stageQuality;
        Payload = payload;
    }
}

[Serializable, NetSerializable]
public sealed class ForgeMinigameFinishNetworkEvent : EntityEventArgs
{
    public ForgeMinigameSessionId SessionId;
    public ForgeMinigameOutcome ClaimedOutcome;
    public float ClaimedQuality;
    public int ClaimedScore;
    public ForgeMinigameProof? Proof;

    public ForgeMinigameFinishNetworkEvent(
        ForgeMinigameSessionId sessionId,
        ForgeMinigameOutcome claimedOutcome,
        float claimedQuality,
        int claimedScore,
        ForgeMinigameProof? proof = null)
    {
        SessionId = sessionId;
        ClaimedOutcome = claimedOutcome;
        ClaimedQuality = claimedQuality;
        ClaimedScore = claimedScore;
        Proof = proof;
    }
}

[Serializable, NetSerializable]
public sealed class ForgeMinigameCancelNetworkEvent : EntityEventArgs
{
    public ForgeMinigameSessionId SessionId;

    public ForgeMinigameCancelNetworkEvent(ForgeMinigameSessionId sessionId)
    {
        SessionId = sessionId;
    }
}

[Serializable, NetSerializable]
public sealed class ForgeMinigamePauseNetworkEvent : EntityEventArgs
{
    public ForgeMinigameSessionId SessionId;
    public bool Paused;

    public ForgeMinigamePauseNetworkEvent(ForgeMinigameSessionId sessionId, bool paused)
    {
        SessionId = sessionId;
        Paused = paused;
    }
}

[Serializable, NetSerializable]
public sealed class ForgeMinigameRestartNetworkEvent : EntityEventArgs
{
    public ForgeMinigameSessionId SessionId;

    public ForgeMinigameRestartNetworkEvent(ForgeMinigameSessionId sessionId)
    {
        SessionId = sessionId;
    }
}

[Serializable, NetSerializable]
public sealed class ForgeMinigameHostLaunchNetworkEvent : EntityEventArgs
{
    public NetEntity HostNetEntity;
    public ProtoId<ForgeMinigamePrototype> PrototypeId;
    public bool Spectate;

    public ForgeMinigameHostLaunchNetworkEvent(
        NetEntity hostNetEntity,
        ProtoId<ForgeMinigamePrototype> prototypeId,
        bool spectate = false)
    {
        HostNetEntity = hostNetEntity;
        PrototypeId = prototypeId;
        Spectate = spectate;
    }
}

#endregion

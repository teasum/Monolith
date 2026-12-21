using Content.Shared._Forge.Minigames;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Server._Forge.Minigames;

/// <summary>
/// Live server-owned state for a single running minigame session.
/// </summary>
public sealed class ForgeMinigameSession
{
    public required ForgeMinigameSessionId Id;
    public required ForgeMinigamePrototype Prototype;
    public required ForgeMinigameConfig Config;
    public required int Seed;
    public required float DifficultyMultiplier;
    public required ForgeMinigameAuthorityMode Authority;
    public required ForgeMinigameDisplayMode Display;
    public required TimeSpan StartedAt;
    public required float TimeLimitSeconds;
    public required EntityUid User;
    public required ICommonSession PlayerSession;
    public required ForgeMinigameInterruptRules Interrupts;
    public required EntityCoordinates InitialUserCoords;
    public required ForgeMinigameResultEvent ResultEvent;
    public required IForgeMinigameServerHandler Handler;

    public EntityUid? Target;
    public EntityUid? Used;
    public EntityUid? Host;
    public EntityUid? EventTarget;
    public bool Broadcast;
    public float? InitialTargetDistance;
    public string? InitialHand;
    public EntityUid? InitialHeldItem;
    public bool AllowSpectators;
    public int HighScore;
    public ForgeMinigamePayload? InitialPayload;
    public ForgeMinigameConfig? ConfigOverride;

    public TimeSpan? PausedAt;
    public TimeSpan PausedAccumulated;
    public bool Settled;
    public int LastProgressStage = -1;
    public int ProgressEventsReceived;
    public TimeSpan LastProgressAt;

    public List<ICommonSession> Spectators = new();
    public IForgeMinigameAuthoritativeInstance? AuthoritativeInstance;

    public bool IsPaused => PausedAt != null;

    public float ActiveElapsedSeconds(TimeSpan now)
    {
        var total = now - StartedAt - PausedAccumulated;
        if (PausedAt is { } pausedAt)
            total -= now - pausedAt;

        return MathF.Max(0f, (float) total.TotalSeconds);
    }
}

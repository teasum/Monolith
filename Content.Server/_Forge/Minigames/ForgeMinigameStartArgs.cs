using Content.Shared._Forge.Minigames;
using Robust.Shared.Prototypes;

namespace Content.Server._Forge.Minigames;

/// <summary>
/// Launch parameters passed to <see cref="ServerForgeMinigameSystem.TryStart"/>.
/// Mirrors <c>DoAfterArgs</c> ergonomics while supporting standalone arcades and catalogs.
/// </summary>
public sealed class ForgeMinigameStartArgs
{
    public EntityUid User;
    public ProtoId<ForgeMinigamePrototype> PrototypeId;
    public ForgeMinigameResultEvent? ResultEvent;
    public EntityUid? EventTarget;
    public bool Broadcast;
    public EntityUid? Target;
    public EntityUid? Used;
    public EntityUid? Host;
    public ForgeMinigameDisplayMode? DisplayOverride;
    public float? TimeLimitOverride;
    public ForgeMinigameInterruptRules? InterruptsOverride;
    public ForgeMinigameConfig? ConfigOverride;
    public ForgeMinigamePayload? InitialPayload;
    public ForgeMinigameDuplicatePolicy DuplicatePolicy = ForgeMinigameDuplicatePolicy.CancelExisting;
    public bool AllowSpectators;
    public float DifficultyMultiplier = 1f;
    public int HighScore;

    public ForgeMinigameStartArgs(
        EntityUid user,
        ProtoId<ForgeMinigamePrototype> prototypeId,
        ForgeMinigameResultEvent? resultEvent = null,
        EntityUid? eventTarget = null,
        EntityUid? target = null,
        EntityUid? used = null,
        EntityUid? host = null)
    {
        User = user;
        PrototypeId = prototypeId;
        ResultEvent = resultEvent;
        EventTarget = eventTarget;
        Target = target;
        Used = used;
        Host = host;
    }
}

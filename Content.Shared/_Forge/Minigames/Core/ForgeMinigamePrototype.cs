using System.Numerics;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Forge.Minigames;

/// <summary>
/// Declarative definition of a minigame. Pairs lifecycle, display, interrupt rules, and a polymorphic
/// <see cref="ForgeMinigameConfig"/> (either a built-in template, a custom config class, or <see cref="CustomMinigameConfig"/>).
/// </summary>
[Prototype]
public sealed partial class ForgeMinigamePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField]
    public LocId Title = "forge-minigame-default-title";

    [DataField]
    public LocId? Hint;

    [DataField]
    public ForgeMinigameAuthorityMode Authority = ForgeMinigameAuthorityMode.ClientSimulatedValidated;

    [DataField]
    public ForgeMinigameDisplayMode Display = ForgeMinigameDisplayMode.CompactOverlay;

    /// <summary>
    /// When false, movement keys (WASD) remain unbound so the player can step away during action minigames.
    /// </summary>
    [DataField]
    public bool CaptureKeyboard;

    [DataField]
    public bool AllowPause;

    [DataField]
    public bool AllowRestart;

    [DataField]
    public float MinDurationSeconds = 0.25f;

    /// <summary>
    /// Maximum active (unpaused) duration in seconds. Zero or negative disables the timeout.
    /// </summary>
    [DataField]
    public float MaxDurationSeconds = 15f;

    [DataField]
    public Vector2 PreferredSize = new(360f, 220f);

    /// <summary>
    /// Arbitrary tags (for example <c>Medical</c>, <c>Hacking</c>, <c>Arcade</c>) used by modifier event subscribers.
    /// </summary>
    [DataField]
    public HashSet<string> Tags = new();

    [DataField]
    public ForgeMinigameInterruptRules Interrupts = new();

    [DataField(required: true)]
    public ForgeMinigameConfig Config = default!;
}

/// <summary>
/// Polymorphic configuration base for all minigames. Subclasses are referenced in YAML via <c>!type:MyConfig</c>
/// and automatically discovered by the client view and server handler registries.
/// </summary>
[ImplicitDataDefinitionForInheritors]
[Serializable, NetSerializable]
public abstract partial class ForgeMinigameConfig
{
    /// <summary>
    /// Base difficulty multiplier (1.0 = normal). Scaled by <see cref="ForgeMinigameModifyEvent"/> at runtime.
    /// </summary>
    [DataField]
    public float Difficulty = 1f;

    /// <summary>
    /// Upper clamp applied by the default fallback server validator for client-reported scores.
    /// </summary>
    [DataField]
    public int MaxScore = 1_000_000;
}

/// <summary>
/// Zero-boilerplate config for custom client-side minigames registered with <c>[ForgeMinigameId("...")]</c>.
/// No custom config class or server handler is required.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class CustomMinigameConfig : ForgeMinigameConfig
{
    [DataField(required: true)]
    public string ViewId = string.Empty;
}

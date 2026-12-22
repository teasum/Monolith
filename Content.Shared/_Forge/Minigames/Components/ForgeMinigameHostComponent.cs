using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Forge.Minigames;

[Serializable, NetSerializable]
public readonly record struct ForgeMinigameHighScoreEntry(string PlayerName, int Score);

/// <summary>
/// Attach to any arcade cabinet, console, terminal, or handheld device to host one or more minigames
/// with optional power checks, spectator support, and per-game high scores.
/// </summary>
[RegisterComponent]
public sealed partial class ForgeMinigameHostComponent : Component
{
    [DataField(required: true)]
    public List<ProtoId<ForgeMinigamePrototype>> Games = new();

    [DataField]
    public bool RequirePower = true;

    [DataField]
    public bool AllowSpectators = true;

    [DataField]
    public bool SinglePlayerLock;

    [DataField]
    public bool OpenOnActivate = true;

    [DataField]
    public bool OpenOnUseInHand;

    [DataField]
    public int MaxHighScores = 5;

    [DataField]
    public LocId CatalogTitle = "forge-minigame-catalog-title";

    [DataField]
    public SoundSpecifier WinSound = new SoundPathSpecifier("/Audio/Effects/kaching.ogg");

    [DataField]
    public SoundSpecifier LoseSound = new SoundPathSpecifier("/Audio/Machines/buzz-two.ogg");

    public Dictionary<string, List<ForgeMinigameHighScoreEntry>> HighScores = new();
}

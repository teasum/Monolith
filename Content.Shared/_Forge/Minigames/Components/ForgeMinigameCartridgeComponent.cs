using Content.Shared.CartridgeLoader;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Forge.Minigames;

/// <summary>
/// PDA cartridge component that launches a Forge minigame from the PDA screen.
/// </summary>
[RegisterComponent]
public sealed partial class ForgeMinigameCartridgeComponent : Component
{
    [DataField(required: true)]
    public ProtoId<ForgeMinigamePrototype> Minigame;
}

[Serializable, NetSerializable]
public sealed class ForgeMinigameCartridgeLaunchEvent : CartridgeMessageEvent
{
}

[Serializable, NetSerializable]
public sealed class ForgeMinigameCartridgeUiState : BoundUserInterfaceState
{
    public string Title;
    public int HighScore;
    public bool IsRunning;

    public ForgeMinigameCartridgeUiState(string title, int highScore, bool isRunning)
    {
        Title = title;
        HighScore = highScore;
        IsRunning = isRunning;
    }
}

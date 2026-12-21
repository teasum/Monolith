using Robust.Shared.Prototypes;

namespace Content.Shared._Forge.Minigames;

/// <summary>
/// Marker component for the training bandage item used to test the bandaging action minigame on any entity.
/// </summary>
[RegisterComponent]
public sealed partial class ForgeTrainingBandageComponent : Component
{
    [DataField]
    public ProtoId<ForgeMinigamePrototype> Minigame = "ForgeMinigameBandage";
}

using Content.Shared._Forge.Minigames;

namespace Content.Server._Forge.Minigames;

/// <summary>
/// Server-side marker holding the active minigame session for a player entity.
/// Added on launch and removed with <c>RemCompDeferred</c> when the session finishes so idle players incur zero tick cost.
/// </summary>
[RegisterComponent]
public sealed partial class ActiveForgeMinigameComponent : Component
{
    [ViewVariables]
    public ForgeMinigameSession? Session;
}

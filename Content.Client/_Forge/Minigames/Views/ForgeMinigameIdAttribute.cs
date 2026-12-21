namespace Content.Client._Forge.Minigames;

/// <summary>
/// Registers a zero-config client minigame view for use with <see cref="Content.Shared._Forge.Minigames.CustomMinigameConfig"/>.
/// Example: <c>[ForgeMinigameId("snake")] public sealed class SnakeView : ForgeMinigameSceneView</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ForgeMinigameIdAttribute : Attribute
{
    public string Id { get; }

    public ForgeMinigameIdAttribute(string id)
    {
        Id = id;
    }
}

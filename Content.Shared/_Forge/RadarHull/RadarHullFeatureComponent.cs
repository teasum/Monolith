namespace Content.Shared._Forge.RadarHull;

/// <summary>
/// Optional explicit override telling the server radar hull scanner how to classify this entity.
/// </summary>
[RegisterComponent]
public sealed partial class RadarHullFeatureComponent : Component
{
    [DataField]
    public RadarHullCellKind Kind = RadarHullCellKind.Deck;

    [DataField]
    public int Priority = 100;

    [DataField]
    public bool IncludeRotation = true;
}

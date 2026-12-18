using Robust.Shared.GameStates;

namespace Content.Shared._Forge.RadarHull;

/// <summary>
/// Replicated RLE snapshot of a shuttle/station grid's interior features for client-side radar hull texturing.
/// Stored directly on the grid so consoles can render interior patterns without entity PVS visibility.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(fieldDeltas: true, raiseAfterAutoHandleState: true), UnsavedComponent]
public sealed partial class ForgeRadarHullMapComponent : Component
{
    [ViewVariables, AutoNetworkedField]
    public ushort Version;

    [ViewVariables, AutoNetworkedField]
    public Vector2i Origin;

    [ViewVariables, AutoNetworkedField]
    public ushort Width;

    [ViewVariables, AutoNetworkedField]
    public ushort Height;

    [ViewVariables, AutoNetworkedField]
    public byte[] RleData = Array.Empty<byte>();
}

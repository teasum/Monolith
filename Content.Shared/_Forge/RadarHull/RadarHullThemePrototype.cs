using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._Forge.RadarHull;

/// <summary>
/// Data-driven atlas and pattern configuration for rendering interior-based ship hulls on radar.
/// </summary>
[Prototype("radarHullTheme")]
public sealed partial class RadarHullThemePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; set; } = default!;

    [DataField(required: true)]
    public ResPath AtlasTexture { get; set; }

    [DataField]
    public Vector2i AtlasSize { get; set; } = new(256, 256);

    [DataField]
    public int TilePixelSize { get; set; } = 16;

    [DataField]
    public float HullTintStrength { get; set; } = 0.58f;

    [DataField]
    public float OuterHullBrightness { get; set; } = 0.92f;

    [DataField]
    public float BulkheadBrightness { get; set; } = 0.80f;

    [DataField]
    public float DeckBrightness { get; set; } = 0.72f;

    [DataField]
    public RadarHullCornerSet OuterHullCorners { get; set; } = new();

    [DataField]
    public RadarHullCornerSet BulkheadCorners { get; set; } = new();

    [DataField]
    public List<RadarHullDeckPattern> DeckPatterns { get; set; } = new();

    [DataField]
    public Dictionary<RadarHullCellKind, RadarHullModuleStyle> ModuleStyles { get; set; } = new();
}

/// <summary>
/// Atlas pixel origins (top-left of a TilePixelSize x TilePixelSize cell) for 4-quadrant corner autotiling.
/// </summary>
[DataDefinition]
public sealed partial class RadarHullCornerSet
{
    [DataField]
    public Vector2i OuterCorner;

    [DataField]
    public Vector2i HorizontalEdge;

    [DataField]
    public Vector2i VerticalEdge;

    [DataField]
    public Vector2i InnerCorner;

    [DataField]
    public Vector2i Interior;
}

/// <summary>
/// Multi-tile or single-tile interior deck pattern entry in the radar hull atlas.
/// </summary>
[DataDefinition]
public sealed partial class RadarHullDeckPattern
{
    [DataField(required: true)]
    public string Id = string.Empty;

    [DataField]
    public Vector2i Size = Vector2i.One;

    [DataField]
    public bool AllowRotate = true;

    [DataField]
    public int Priority;

    [DataField]
    public int Weight = 10;

    [DataField]
    public Vector2i AtlasPos;
}

/// <summary>
/// Visual style for a highlighted ship subsystem on radar (thrusters, weapons, reactors, shields, bridge).
/// </summary>
[DataDefinition]
public sealed partial class RadarHullModuleStyle
{
    [DataField]
    public Color Color = Color.White;

    [DataField]
    public Color? ActiveColor;

    [DataField]
    public Vector2i AtlasPos;

    [DataField]
    public Vector2i? ActiveAtlasPos;

    [DataField]
    public Vector2i? ClusterSize;

    [DataField]
    public Vector2i? ClusterAtlasPos;

    [DataField]
    public bool RotateWithEntity = true;
}

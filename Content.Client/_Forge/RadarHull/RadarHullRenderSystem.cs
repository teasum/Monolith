using Content.Shared._Forge.CCVars;
using Content.Shared._Forge.RadarHull;
using Content.Shared.Maps;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Forge.RadarHull;

/// <summary>
/// Manages radar hull atlas loading, client quality CVars, and per-grid <see cref="RadarHullMesh"/> caching.
/// </summary>
public sealed class RadarHullRenderSystem : EntitySystem
{
    private static readonly ProtoId<RadarHullThemePrototype> DefaultThemeId = "Default";

    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly IResourceCache _resources = default!;
    [Dependency] private readonly ITileDefinitionManager _tileDefs = default!;
    [Dependency] private readonly SharedMapSystem _map = default!;

    private readonly Dictionary<EntityUid, CachedGridHull> _cache = new();

    private RadarHullThemePrototype? _theme;
    private Texture? _atlasTexture;
    private bool _themeLoaded;

    public RadarHullRenderMode RenderMode { get; private set; } = RadarHullRenderMode.Full;
    public float MinScale { get; private set; } = 0.15f;

    public RadarHullThemePrototype? Theme
    {
        get
        {
            EnsureThemeLoaded();
            return _theme;
        }
    }

    public Texture? AtlasTexture
    {
        get
        {
            EnsureThemeLoaded();
            return _atlasTexture;
        }
    }

    private sealed class CachedGridHull
    {
        public ushort Version;
        public GameTick LastTileTick;
        public RadarHullMesh Mesh = new();
    }

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_cfg, ForgeCCVars.RadarHullRenderMode, OnRenderModeChanged, invokeImmediately: true);
        Subs.CVar(_cfg, ForgeCCVars.RadarHullMinScale, OnMinScaleChanged, invokeImmediately: true);

        _proto.PrototypesReloaded += OnPrototypesReloaded;

        SubscribeLocalEvent<EntityTerminatingEvent>(OnEntityTerminating);
        SubscribeLocalEvent<ForgeRadarHullMapComponent, ComponentShutdown>(OnHullMapShutdown);
        SubscribeLocalEvent<ForgeRadarHullMapComponent, AfterAutoHandleStateEvent>(OnHullMapState);
    }

    public override void Shutdown()
    {
        _proto.PrototypesReloaded -= OnPrototypesReloaded;
        _cache.Clear();
        base.Shutdown();
    }

    private void OnRenderModeChanged(int value)
    {
        RenderMode = Enum.IsDefined(typeof(RadarHullRenderMode), (byte) value)
            ? (RadarHullRenderMode) value
            : RadarHullRenderMode.Full;
    }

    private void OnMinScaleChanged(float value)
    {
        MinScale = MathF.Max(0.05f, value);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (!args.ByType.ContainsKey(typeof(RadarHullThemePrototype)))
            return;

        _themeLoaded = false;
        _theme = null;
        _atlasTexture = null;
        _cache.Clear();
    }

    private void OnHullMapShutdown(Entity<ForgeRadarHullMapComponent> ent, ref ComponentShutdown args)
    {
        _cache.Remove(ent.Owner);
    }

    private void OnEntityTerminating(ref EntityTerminatingEvent args)
    {
        _cache.Remove(args.Entity.Owner);
    }

    private void OnHullMapState(Entity<ForgeRadarHullMapComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        _cache.Remove(ent.Owner);
    }

    public bool TryGetMesh(Entity<MapGridComponent> grid, out RadarHullMesh mesh)
    {
        mesh = null!;

        EnsureThemeLoaded();
        if (_theme == null)
            return false;

        if (!TryComp<ForgeRadarHullMapComponent>(grid.Owner, out var hullMap) ||
            hullMap.Width == 0 ||
            hullMap.Height == 0 ||
            hullMap.RleData.Length == 0)
        {
            return false;
        }

        if (_cache.TryGetValue(grid.Owner, out var cached) &&
            cached.Version == hullMap.Version &&
            cached.LastTileTick >= grid.Comp.LastTileModifiedTick)
        {
            mesh = cached.Mesh;
            return true;
        }

        var totalCells = hullMap.Width * hullMap.Height;
        if (totalCells <= 0 || totalCells > RadarHullEncoding.MaxCells)
            return false;

        var decoded = RadarHullEncoding.Decode(hullMap.RleData, totalCells);
        var seed = unchecked(hullMap.Origin.X * 73856093 ^ hullMap.Origin.Y * 19349663);
        var layout = RadarHullPatternSolver.Solve(decoded, hullMap.Origin, hullMap.Width, hullMap.Height, _theme, seed);

        var built = RadarHullMeshBuilder.Build(
            layout,
            _theme,
            grid.Comp.TileSize,
            tilePos =>
            {
                if (!_map.TryGetTileRef(grid.Owner, grid.Comp, tilePos, out var tileRef) || tileRef.Tile.IsEmpty)
                    return null;

                return ((ContentTileDefinition) _tileDefs[tileRef.Tile.TypeId]).Vertices;
            });

        cached ??= new CachedGridHull();
        cached.Version = hullMap.Version;
        cached.LastTileTick = grid.Comp.LastTileModifiedTick;
        cached.Mesh = built;
        _cache[grid.Owner] = cached;

        mesh = built;
        return true;
    }

    private void EnsureThemeLoaded()
    {
        if (_themeLoaded)
            return;

        if (!_proto.TryIndex(DefaultThemeId, out var theme))
            return;

        _theme = theme;
        if (_resources.TryGetResource<TextureResource>(theme.AtlasTexture, out var texRes))
        {
            _atlasTexture = texRes.Texture;
        }

        _themeLoaded = true;
    }
}

using Content.Server.Atmos.Components;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Shared._Crescent.ShipShields;
using Content.Shared._Forge.CCVars;
using Content.Shared._Forge.RadarHull;
using Content.Shared._Mono.ShipGuns;
using Content.Shared._WF.AsteroidMining;
using Content.Shared.Doors.Components;
using Content.Shared.Maps;
using Content.Shared.Shuttles.Components;
using Content.Shared.Tag;
using Robust.Shared.Configuration;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Forge.RadarHull;

/// <summary>
/// Scans eligible ship and station grids on the server and replicates compact RLE interior feature maps
/// (<see cref="ForgeRadarHullMapComponent"/>) for client radar hull rendering.
/// </summary>
public sealed class RadarHullMapSystem : EntitySystem
{
    private const int MinGridTiles = 4;
    private const float ReactorPowerThreshold = 15000f;

    private static readonly ProtoId<TagPrototype> WallTag = "Wall";
    private static readonly ProtoId<TagPrototype> WindowTag = "Window";

    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly SharedMapSystem _map = default!;
    [Dependency] private readonly TagSystem _tag = default!;

    private EntityQuery<AirtightComponent> _airtightQuery;
    private EntityQuery<DoorComponent> _doorQuery;
    private EntityQuery<ForgeRadarHullMapComponent> _hullMapQuery;
    private EntityQuery<IFFComponent> _iffQuery;
    private EntityQuery<MapComponent> _mapQuery;
    private EntityQuery<MapGridComponent> _gridQuery;
    private EntityQuery<PowerSupplierComponent> _powerSupplierQuery;
    private EntityQuery<RadarHullFeatureComponent> _featureQuery;
    private EntityQuery<ShipGunClassComponent> _gunClassQuery;
    private EntityQuery<ShipGunTypeComponent> _gunTypeQuery;
    private EntityQuery<ShipShieldEmitterComponent> _shieldQuery;
    private EntityQuery<ShuttleComponent> _shuttleQuery;
    private EntityQuery<ShuttleConsoleComponent> _consoleQuery;
    private EntityQuery<ThrusterComponent> _thrusterQuery;
    private EntityQuery<TransformComponent> _xformQuery;
    private EntityQuery<WFAsteroidComponent> _asteroidQuery;

    private readonly Dictionary<EntityUid, TimeSpan> _dirtyGrids = new();
    private readonly List<EntityUid> _readyBuffer = new();
    private readonly List<Vector2i> _tileIndicesBuffer = new();
    private float _discoveryAccumulator;

    public override void Initialize()
    {
        base.Initialize();

        _airtightQuery = GetEntityQuery<AirtightComponent>();
        _doorQuery = GetEntityQuery<DoorComponent>();
        _hullMapQuery = GetEntityQuery<ForgeRadarHullMapComponent>();
        _iffQuery = GetEntityQuery<IFFComponent>();
        _mapQuery = GetEntityQuery<MapComponent>();
        _gridQuery = GetEntityQuery<MapGridComponent>();
        _powerSupplierQuery = GetEntityQuery<PowerSupplierComponent>();
        _featureQuery = GetEntityQuery<RadarHullFeatureComponent>();
        _gunClassQuery = GetEntityQuery<ShipGunClassComponent>();
        _gunTypeQuery = GetEntityQuery<ShipGunTypeComponent>();
        _shieldQuery = GetEntityQuery<ShipShieldEmitterComponent>();
        _shuttleQuery = GetEntityQuery<ShuttleComponent>();
        _consoleQuery = GetEntityQuery<ShuttleConsoleComponent>();
        _thrusterQuery = GetEntityQuery<ThrusterComponent>();
        _xformQuery = GetEntityQuery<TransformComponent>();
        _asteroidQuery = GetEntityQuery<WFAsteroidComponent>();

        SubscribeLocalEvent<ForgeRadarHullMapComponent, ComponentShutdown>(OnHullMapShutdown);
        SubscribeLocalEvent<GridSplitEvent>(OnGridSplit);
        SubscribeLocalEvent<TileChangedEvent>(OnTileChanged);
        SubscribeLocalEvent<AnchorStateChangedEvent>(OnAnchorStateChanged);
        SubscribeLocalEvent<EntityTerminatingEvent>(OnAnyEntityTerminating);

        SubscribeLocalEvent<RadarHullFeatureComponent, ComponentStartup>(OnFeatureStartup);
        SubscribeLocalEvent<RadarHullFeatureComponent, ComponentShutdown>(OnFeatureShutdown);
    }

    private void OnHullMapShutdown(Entity<ForgeRadarHullMapComponent> ent, ref ComponentShutdown args)
    {
        _dirtyGrids.Remove(ent.Owner);
    }

    private void OnAnyEntityTerminating(ref EntityTerminatingEvent ev)
    {
        var uid = ev.Entity.Owner;
        _dirtyGrids.Remove(uid);

        if (!IsFeatureEntity(uid))
            return;

        if (!_xformQuery.TryComp(uid, out var xform) || !xform.Anchored || xform.GridUid is not { } gridUid)
            return;

        if (TerminatingOrDeleted(gridUid))
            return;

        MarkGridDirty(gridUid);
    }

    private void OnGridSplit(ref GridSplitEvent args)
    {
        MarkGridDirty(args.Grid);
        foreach (var newGrid in args.NewGrids)
        {
            MarkGridDirty(newGrid);
        }
    }

    private void OnTileChanged(ref TileChangedEvent ev)
    {
        MarkGridDirty(ev.Entity);
    }

    private void OnAnchorStateChanged(ref AnchorStateChangedEvent ev)
    {
        if (!IsFeatureEntity(ev.Entity))
            return;

        if (!_xformQuery.TryComp(ev.Entity, out var xform) || xform.GridUid is not { } gridUid)
            return;

        MarkGridDirty(gridUid);
    }

    private void OnFeatureStartup<T>(Entity<T> ent, ref ComponentStartup args) where T : IComponent
    {
        if (!_xformQuery.TryComp(ent.Owner, out var xform) || !xform.Anchored || xform.GridUid is not { } gridUid)
            return;

        MarkGridDirty(gridUid);
    }

    private void OnFeatureShutdown<T>(Entity<T> ent, ref ComponentShutdown args) where T : IComponent
    {
        if (TerminatingOrDeleted(ent.Owner))
            return;

        if (!_xformQuery.TryComp(ent.Owner, out var xform) || xform.GridUid is not { } gridUid)
            return;

        if (TerminatingOrDeleted(gridUid))
            return;

        MarkGridDirty(gridUid);
    }

    private bool IsFeatureEntity(EntityUid uid)
    {
        return _featureQuery.HasComp(uid)
               || _thrusterQuery.HasComp(uid)
               || _gunTypeQuery.HasComp(uid)
               || _gunClassQuery.HasComp(uid)
               || _shieldQuery.HasComp(uid)
               || _consoleQuery.HasComp(uid)
               || _powerSupplierQuery.HasComp(uid)
               || _airtightQuery.HasComp(uid)
               || _tag.HasTag(uid, WallTag)
               || _tag.HasTag(uid, WindowTag);
    }

    private bool IsEligibleGrid(EntityUid gridUid)
    {
        if (TerminatingOrDeleted(gridUid))
            return false;

        if (!_gridQuery.HasComp(gridUid) || _mapQuery.HasComp(gridUid) || _asteroidQuery.HasComp(gridUid))
            return false;

        return _shuttleQuery.HasComp(gridUid) || _iffQuery.HasComp(gridUid);
    }

    private void MarkGridDirty(EntityUid gridUid)
    {
        if (!IsEligibleGrid(gridUid))
            return;

        if (_dirtyGrids.ContainsKey(gridUid))
            return;

        var interval = MathF.Max(0.1f, _cfg.GetCVar(ForgeCCVars.RadarHullScanInterval));
        _dirtyGrids[gridUid] = _timing.CurTime + TimeSpan.FromSeconds(interval);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _discoveryAccumulator += frameTime;
        if (_discoveryAccumulator >= 1f)
        {
            _discoveryAccumulator = 0f;
            DiscoverNewEligibleGrids();
        }

        if (_dirtyGrids.Count == 0)
            return;

        var now = _timing.CurTime;
        var maxPerTick = Math.Max(1, _cfg.GetCVar(ForgeCCVars.RadarHullMaxRebuildsPerTick));

        _readyBuffer.Clear();
        foreach (var (gridUid, readyAt) in _dirtyGrids)
        {
            if (now < readyAt)
                continue;

            _readyBuffer.Add(gridUid);
            if (_readyBuffer.Count >= maxPerTick)
                break;
        }

        foreach (var gridUid in _readyBuffer)
        {
            _dirtyGrids.Remove(gridUid);
            RebuildGrid(gridUid);
        }
    }

    private void DiscoverNewEligibleGrids()
    {
        var shuttleQuery = EntityQueryEnumerator<ShuttleComponent, MapGridComponent>();
        while (shuttleQuery.MoveNext(out var gridUid, out _, out _))
        {
            if (!_hullMapQuery.HasComp(gridUid) && !_dirtyGrids.ContainsKey(gridUid))
                MarkGridDirty(gridUid);
        }

        var iffQuery = EntityQueryEnumerator<IFFComponent, MapGridComponent>();
        while (iffQuery.MoveNext(out var gridUid, out _, out _))
        {
            if (!_hullMapQuery.HasComp(gridUid) && !_dirtyGrids.ContainsKey(gridUid))
                MarkGridDirty(gridUid);
        }
    }

    private void RebuildGrid(EntityUid gridUid)
    {
        if (!_gridQuery.TryComp(gridUid, out var grid) || !IsEligibleGrid(gridUid))
            return;

        _tileIndicesBuffer.Clear();
        var minX = int.MaxValue;
        var minY = int.MaxValue;
        var maxX = int.MinValue;
        var maxY = int.MinValue;

        var tileEnumerator = _map.GetAllTiles(gridUid, grid, true);
        while (tileEnumerator.MoveNext(out var tileRef))
        {
            var idx = tileRef.Value.GridIndices;
            _tileIndicesBuffer.Add(idx);

            if (idx.X < minX)
                minX = idx.X;
            if (idx.Y < minY)
                minY = idx.Y;
            if (idx.X > maxX)
                maxX = idx.X;
            if (idx.Y > maxY)
                maxY = idx.Y;
        }

        var tileCount = _tileIndicesBuffer.Count;
        if (tileCount < MinGridTiles)
        {
            ClearHullMap(gridUid);
            return;
        }

        var widthLong = (long) maxX - minX + 1;
        var heightLong = (long) maxY - minY + 1;
        if (widthLong <= 0 || heightLong <= 0 || widthLong > ushort.MaxValue || heightLong > ushort.MaxValue ||
            widthLong * heightLong > RadarHullEncoding.MaxCells)
        {
            ClearHullMap(gridUid);
            return;
        }

        var width = (ushort) widthLong;
        var height = (ushort) heightLong;
        var origin = new Vector2i(minX, minY);
        var cells = new byte[width * height];

        for (var i = 0; i < _tileIndicesBuffer.Count; i++)
        {
            var idx = _tileIndicesBuffer[i];
            var cellIndex = (idx.Y - minY) * width + (idx.X - minX);
            cells[cellIndex] = ClassifyTile(gridUid, grid, idx);
        }

        var encoded = RadarHullEncoding.Encode(cells);
        var comp = EnsureComp<ForgeRadarHullMapComponent>(gridUid);

        if (comp.Origin == origin &&
            comp.Width == width &&
            comp.Height == height &&
            RadarHullEncoding.BytesEqual(comp.RleData, encoded))
        {
            return;
        }

        comp.Origin = origin;
        comp.Width = width;
        comp.Height = height;
        comp.RleData = encoded;
        comp.Version = unchecked((ushort) (comp.Version + 1));
        if (comp.Version == 0)
            comp.Version = 1;

        Dirty(gridUid, comp);
    }

    private void ClearHullMap(EntityUid gridUid)
    {
        if (!TryComp<ForgeRadarHullMapComponent>(gridUid, out var comp))
            return;

        if (comp.Width == 0 && comp.Height == 0 && comp.RleData.Length == 0)
            return;

        comp.Width = 0;
        comp.Height = 0;
        comp.RleData = Array.Empty<byte>();
        comp.Version = unchecked((ushort) (comp.Version + 1));
        if (comp.Version == 0)
            comp.Version = 1;

        Dirty(gridUid, comp);
    }

    private byte ClassifyTile(EntityUid gridUid, MapGridComponent grid, Vector2i tileIdx)
    {
        var bestKind = RadarHullCellKind.Deck;
        var bestPriority = 0;
        var bestDir = RadarHullDir.South;
        var bestActive = false;

        var anchored = _map.GetAnchoredEntitiesEnumerator(gridUid, grid, tileIdx);
        while (anchored.MoveNext(out var ent))
        {
            if (TerminatingOrDeleted(ent.Value))
                continue;

            var kind = RadarHullCellKind.Deck;
            var priority = 0;
            var includeRotation = false;
            var active = false;

            if (_featureQuery.TryComp(ent.Value, out var feature))
            {
                kind = feature.Kind;
                priority = feature.Priority;
                includeRotation = feature.IncludeRotation;
            }
            else if (_powerSupplierQuery.TryComp(ent.Value, out var supplier) && supplier.MaxSupply >= ReactorPowerThreshold)
            {
                kind = RadarHullCellKind.Reactor;
                priority = 80;
                active = supplier.Enabled && supplier.CurrentSupply > 0f;
            }
            else if (_shieldQuery.TryComp(ent.Value, out var shield))
            {
                kind = RadarHullCellKind.Shield;
                priority = 75;
                active = shield.Shield != null;
            }
            else if (_gunTypeQuery.HasComp(ent.Value) || _gunClassQuery.HasComp(ent.Value))
            {
                kind = RadarHullCellKind.Weapon;
                priority = 70;
                includeRotation = true;
            }
            else if (_thrusterQuery.TryComp(ent.Value, out var thruster))
            {
                kind = RadarHullCellKind.Thruster;
                priority = 65;
                includeRotation = true;
                active = thruster.IsOn;
            }
            else if (_consoleQuery.HasComp(ent.Value))
            {
                kind = RadarHullCellKind.Bridge;
                priority = 60;
            }
            else if (!_doorQuery.HasComp(ent.Value) &&
                     (_tag.HasTag(ent.Value, WallTag) || _tag.HasTag(ent.Value, WindowTag) || _airtightQuery.HasComp(ent.Value)))
            {
                kind = RadarHullCellKind.Bulkhead;
                priority = 20;
            }

            if (priority <= bestPriority)
                continue;

            bestPriority = priority;
            bestKind = kind;
            bestActive = active;

            if (includeRotation && _xformQuery.TryComp(ent.Value, out var entXform))
            {
                bestDir = RadarHullCellPacking.FromAngle(entXform.LocalRotation);
            }
            else
            {
                bestDir = RadarHullDir.South;
            }
        }

        return RadarHullCellPacking.Pack(bestKind, bestDir, bestActive);
    }
}

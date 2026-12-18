using Content.Shared._Forge.RadarHull;

namespace Content.Client._Forge.RadarHull;

/// <summary>
/// 4-quadrant autotiling state for a single corner of an outer hull or bulkhead tile.
/// </summary>
public enum RadarHullCornerState : byte
{
    OuterCorner = 0,
    HorizontalEdge = 1,
    VerticalEdge = 2,
    InnerCorner = 3,
    Interior = 4,
}

/// <summary>
/// Corner-autotiled tile entry (outer hull rim or interior bulkhead).
/// Quadrants are ordered: [0]=SW, [1]=SE, [2]=NW, [3]=NE.
/// </summary>
public readonly record struct RadarHullCornerPlacement(
    Vector2i GridPos,
    int LocalX,
    int LocalY,
    bool IsOuterHull,
    RadarHullCornerState Sw,
    RadarHullCornerState Se,
    RadarHullCornerState Nw,
    RadarHullCornerState Ne);

/// <summary>
/// Multi-tile or single-tile interior deck pattern placement.
/// </summary>
public readonly record struct RadarHullDeckPlacement(
    Vector2i GridOrigin,
    int LocalX,
    int LocalY,
    int SizeX,
    int SizeY,
    bool Rotated,
    RadarHullDeckPattern Pattern);

/// <summary>
/// Highlighted subsystem placement (1x1 or clustered).
/// </summary>
public readonly record struct RadarHullModulePlacement(
    Vector2i GridOrigin,
    int SizeX,
    int SizeY,
    RadarHullCellKind Kind,
    RadarHullDir Dir,
    bool Active,
    bool IsCluster,
    RadarHullModuleStyle Style);

/// <summary>
/// Complete solved radar hull layout for one grid snapshot.
/// </summary>
public sealed class RadarHullLayout
{
    public readonly List<RadarHullCornerPlacement> Corners = new();
    public readonly List<RadarHullDeckPlacement> DeckPatterns = new();
    public readonly List<RadarHullModulePlacement> Modules = new();
}

/// <summary>
/// Pure, deterministic solver converting a decoded <see cref="ForgeRadarHullMapComponent"/> cell array
/// into 4-quadrant autotiled hull/bulkhead corners, chunk-local multi-tile deck patterns (e.g. 2x6),
/// and clustered subsystem markers.
/// </summary>
public static class RadarHullPatternSolver
{
    public const int ChunkSize = 8;

    private static readonly RadarHullCellKind[] ModulePriorityOrder =
    {
        RadarHullCellKind.Reactor,
        RadarHullCellKind.Shield,
        RadarHullCellKind.Weapon,
        RadarHullCellKind.Thruster,
        RadarHullCellKind.Bridge,
    };

    public static RadarHullLayout Solve(
        ReadOnlySpan<byte> cells,
        Vector2i origin,
        int width,
        int height,
        RadarHullThemePrototype theme,
        int gridSeed = 0)
    {
        var layout = new RadarHullLayout();
        if (width <= 0 || height <= 0 || cells.Length < width * height)
            return layout;

        var isOuterHull = new bool[width * height];
        var consumed = new bool[width * height];

        // 1a. Identify outer hull tiles (any solid tile touching empty space cardinally) across the full grid first
        // so bulkhead connectivity checks see complete outer-hull flags in all directions.
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var idx = y * width + x;
                if (RadarHullCellPacking.GetKind(cells[idx]) == RadarHullCellKind.Empty)
                    continue;

                isOuterHull[idx] = !IsSolid(cells, width, height, x - 1, y)
                                   || !IsSolid(cells, width, height, x + 1, y)
                                   || !IsSolid(cells, width, height, x, y - 1)
                                   || !IsSolid(cells, width, height, x, y + 1);
            }
        }

        // 1b. Emit 4-quadrant autotiled placements for OuterHull and Bulkhead tiles.
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var idx = y * width + x;
                var kind = RadarHullCellPacking.GetKind(cells[idx]);
                if (kind == RadarHullCellKind.Empty)
                    continue;

                if (isOuterHull[idx])
                {
                    var corner = BuildCornerPlacement(cells, isOuterHull, origin, width, height, x, y, outerHull: true);
                    layout.Corners.Add(corner);
                    consumed[idx] = true;
                }
                else if (kind == RadarHullCellKind.Bulkhead)
                {
                    var corner = BuildCornerPlacement(cells, isOuterHull, origin, width, height, x, y, outerHull: false);
                    layout.Corners.Add(corner);
                    consumed[idx] = true;
                }
            }
        }

        // 2. Emit underlying deck base for interior module tiles (non-outer-hull modules) so sloped
        // tiles or icon edges always sit on solid deck plating, then place module clusters & singles.
        var moduleConsumed = new bool[width * height];
        var fallback1x1 = FindFallback1x1Pattern(theme.DeckPatterns);

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var idx = y * width + x;
                var kind = RadarHullCellPacking.GetKind(cells[idx]);
                if (!IsModuleKind(kind))
                    continue;

                if (!isOuterHull[idx])
                {
                    consumed[idx] = true;
                    if (fallback1x1 != null)
                    {
                        layout.DeckPatterns.Add(new RadarHullDeckPlacement(
                            origin + new Vector2i(x, y),
                            x,
                            y,
                            1,
                            1,
                            false,
                            fallback1x1));
                    }
                }
            }
        }

        foreach (var moduleKind in ModulePriorityOrder)
        {
            if (!theme.ModuleStyles.TryGetValue(moduleKind, out var style))
                continue;

            // 2a. Cluster pass (e.g., 2x2 Reactor or 2x1 Thruster/Weapon)
            if (style.ClusterSize is { } clusterSize &&
                style.ClusterAtlasPos != null &&
                (clusterSize.X > 1 || clusterSize.Y > 1))
            {
                for (var y = 0; y < height; y++)
                {
                    for (var x = 0; x < width; x++)
                    {
                        var idx = y * width + x;
                        if (moduleConsumed[idx])
                            continue;

                        var packed = cells[idx];
                        if (RadarHullCellPacking.GetKind(packed) != moduleKind)
                            continue;

                        var dir = RadarHullCellPacking.GetDir(packed);
                        var active = RadarHullCellPacking.IsActive(packed);

                        if (TryMatchModuleCluster(cells, moduleConsumed, width, height, x, y, moduleKind, dir, style.RotateWithEntity, clusterSize.X, clusterSize.Y, out var clusterActive))
                        {
                            MarkRect(moduleConsumed, width, x, y, clusterSize.X, clusterSize.Y);
                            layout.Modules.Add(new RadarHullModulePlacement(
                                origin + new Vector2i(x, y),
                                clusterSize.X,
                                clusterSize.Y,
                                moduleKind,
                                dir,
                                active || clusterActive,
                                true,
                                style));
                        }
                        else if (clusterSize.X != clusterSize.Y &&
                                 TryMatchModuleCluster(cells, moduleConsumed, width, height, x, y, moduleKind, dir, style.RotateWithEntity, clusterSize.Y, clusterSize.X, out clusterActive))
                        {
                            MarkRect(moduleConsumed, width, x, y, clusterSize.Y, clusterSize.X);
                            layout.Modules.Add(new RadarHullModulePlacement(
                                origin + new Vector2i(x, y),
                                clusterSize.Y,
                                clusterSize.X,
                                moduleKind,
                                dir,
                                active || clusterActive,
                                true,
                                style));
                        }
                    }
                }
            }

            // 2b. Single 1x1 module pass
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var idx = y * width + x;
                    if (moduleConsumed[idx])
                        continue;

                    var packed = cells[idx];
                    if (RadarHullCellPacking.GetKind(packed) != moduleKind)
                        continue;

                    moduleConsumed[idx] = true;
                    layout.Modules.Add(new RadarHullModulePlacement(
                        origin + new Vector2i(x, y),
                        1,
                        1,
                        moduleKind,
                        RadarHullCellPacking.GetDir(packed),
                        RadarHullCellPacking.IsActive(packed),
                        false,
                        style));
                }
            }
        }

        // 3. Chunk-local multi-tile Deck pattern stamping (8x8 chunks so battle damage stays strictly local).
        if (theme.DeckPatterns.Count == 0)
            return layout;

        var sortedPatterns = BuildSortedPatternBuckets(theme.DeckPatterns);
        var minWorldX = origin.X;
        var minWorldY = origin.Y;
        var maxWorldX = origin.X + width - 1;
        var maxWorldY = origin.Y + height - 1;

        var minChunkX = FloorDiv(minWorldX, ChunkSize);
        var minChunkY = FloorDiv(minWorldY, ChunkSize);
        var maxChunkX = FloorDiv(maxWorldX, ChunkSize);
        var maxChunkY = FloorDiv(maxWorldY, ChunkSize);

        var candidates = new List<(RadarHullDeckPattern Pattern, int SizeX, int SizeY, bool Rotated)>(8);

        for (var cy = minChunkY; cy <= maxChunkY; cy++)
        {
            var chunkWorldY0 = cy * ChunkSize;
            var chunkWorldY1 = chunkWorldY0 + ChunkSize - 1;

            for (var cx = minChunkX; cx <= maxChunkX; cx++)
            {
                var chunkWorldX0 = cx * ChunkSize;
                var chunkWorldX1 = chunkWorldX0 + ChunkSize - 1;

                var lxStart = Math.Max(0, chunkWorldX0 - origin.X);
                var lxEnd = Math.Min(width - 1, chunkWorldX1 - origin.X);
                var lyStart = Math.Max(0, chunkWorldY0 - origin.Y);
                var lyEnd = Math.Min(height - 1, chunkWorldY1 - origin.Y);

                for (var ly = lyStart; ly <= lyEnd; ly++)
                {
                    for (var lx = lxStart; lx <= lxEnd; lx++)
                    {
                        var idx = ly * width + lx;
                        if (consumed[idx])
                            continue;

                        if (RadarHullCellPacking.GetKind(cells[idx]) != RadarHullCellKind.Deck)
                            continue;

                        var worldX = origin.X + lx;
                        var worldY = origin.Y + ly;
                        var hash = HashCoords(gridSeed, worldX, worldY);
                        var placed = false;

                        for (var b = 0; b < sortedPatterns.Count; b++)
                        {
                            var bucket = sortedPatterns[b];
                            candidates.Clear();

                            for (var p = 0; p < bucket.Count; p++)
                            {
                                var pat = bucket[p];
                                var pw = Math.Max(1, pat.Size.X);
                                var ph = Math.Max(1, pat.Size.Y);

                                var fitsNormal = FitsUnconsumedDeck(cells, consumed, width, lx, ly, pw, ph, lxEnd, lyEnd);
                                var fitsRotated = pat.AllowRotate && pw != ph &&
                                                  FitsUnconsumedDeck(cells, consumed, width, lx, ly, ph, pw, lxEnd, lyEnd);

                                if (fitsNormal && fitsRotated)
                                {
                                    var useRotated = ((hash >> 3) & 1) == 1;
                                    candidates.Add((pat, useRotated ? ph : pw, useRotated ? pw : ph, useRotated));
                                }
                                else if (fitsNormal)
                                {
                                    candidates.Add((pat, pw, ph, false));
                                }
                                else if (fitsRotated)
                                {
                                    candidates.Add((pat, ph, pw, true));
                                }
                            }

                            if (candidates.Count == 0)
                                continue;

                            var chosen = PickWeightedCandidate(candidates, hash);
                            MarkRect(consumed, width, lx, ly, chosen.SizeX, chosen.SizeY);
                            layout.DeckPatterns.Add(new RadarHullDeckPlacement(
                                new Vector2i(worldX, worldY),
                                lx,
                                ly,
                                chosen.SizeX,
                                chosen.SizeY,
                                chosen.Rotated,
                                chosen.Pattern));
                            placed = true;
                            break;
                        }

                        if (!placed && fallback1x1 != null)
                        {
                            consumed[idx] = true;
                            layout.DeckPatterns.Add(new RadarHullDeckPlacement(
                                new Vector2i(worldX, worldY),
                                lx,
                                ly,
                                1,
                                1,
                                false,
                                fallback1x1));
                        }
                    }
                }
            }
        }

        return layout;
    }

    public static RadarHullCornerState ComputeCornerState(bool hMatch, bool vMatch, bool dMatch)
    {
        if (!hMatch && !vMatch)
            return RadarHullCornerState.OuterCorner;

        if (hMatch && !vMatch)
            return RadarHullCornerState.HorizontalEdge;

        if (!hMatch && vMatch)
            return RadarHullCornerState.VerticalEdge;

        return dMatch ? RadarHullCornerState.Interior : RadarHullCornerState.InnerCorner;
    }

    private static RadarHullCornerPlacement BuildCornerPlacement(
        ReadOnlySpan<byte> cells,
        bool[] isOuterHull,
        Vector2i origin,
        int width,
        int height,
        int x,
        int y,
        bool outerHull)
    {
        var w = MatchesCornerNeighbor(cells, isOuterHull, width, height, x - 1, y, outerHull);
        var e = MatchesCornerNeighbor(cells, isOuterHull, width, height, x + 1, y, outerHull);
        var s = MatchesCornerNeighbor(cells, isOuterHull, width, height, x, y - 1, outerHull);
        var n = MatchesCornerNeighbor(cells, isOuterHull, width, height, x, y + 1, outerHull);

        var swDiag = MatchesCornerNeighbor(cells, isOuterHull, width, height, x - 1, y - 1, outerHull);
        var seDiag = MatchesCornerNeighbor(cells, isOuterHull, width, height, x + 1, y - 1, outerHull);
        var nwDiag = MatchesCornerNeighbor(cells, isOuterHull, width, height, x - 1, y + 1, outerHull);
        var neDiag = MatchesCornerNeighbor(cells, isOuterHull, width, height, x + 1, y + 1, outerHull);

        return new RadarHullCornerPlacement(
            origin + new Vector2i(x, y),
            x,
            y,
            outerHull,
            ComputeCornerState(w, s, swDiag),
            ComputeCornerState(e, s, seDiag),
            ComputeCornerState(w, n, nwDiag),
            ComputeCornerState(e, n, neDiag));
    }

    private static bool MatchesCornerNeighbor(
        ReadOnlySpan<byte> cells,
        bool[] isOuterHull,
        int width,
        int height,
        int nx,
        int ny,
        bool outerHull)
    {
        if (nx < 0 || ny < 0 || nx >= width || ny >= height)
            return false;

        var nIdx = ny * width + nx;
        var kind = RadarHullCellPacking.GetKind(cells[nIdx]);
        if (kind == RadarHullCellKind.Empty)
            return false;

        if (outerHull)
            return true;

        return kind == RadarHullCellKind.Bulkhead || isOuterHull[nIdx];
    }

    private static bool IsSolid(ReadOnlySpan<byte> cells, int width, int height, int x, int y)
    {
        if (x < 0 || y < 0 || x >= width || y >= height)
            return false;

        return RadarHullCellPacking.GetKind(cells[y * width + x]) != RadarHullCellKind.Empty;
    }

    private static bool IsModuleKind(RadarHullCellKind kind)
    {
        return kind is RadarHullCellKind.Thruster
            or RadarHullCellKind.Weapon
            or RadarHullCellKind.Reactor
            or RadarHullCellKind.Shield
            or RadarHullCellKind.Bridge;
    }

    private static bool TryMatchModuleCluster(
        ReadOnlySpan<byte> cells,
        bool[] moduleConsumed,
        int width,
        int height,
        int startX,
        int startY,
        RadarHullCellKind kind,
        RadarHullDir dir,
        bool matchDir,
        int sizeX,
        int sizeY,
        out bool anyActive)
    {
        anyActive = false;
        if (startX + sizeX > width || startY + sizeY > height)
            return false;

        for (var dy = 0; dy < sizeY; dy++)
        {
            for (var dx = 0; dx < sizeX; dx++)
            {
                var idx = (startY + dy) * width + (startX + dx);
                if (moduleConsumed[idx])
                    return false;

                var packed = cells[idx];
                if (RadarHullCellPacking.GetKind(packed) != kind)
                    return false;

                if (matchDir && RadarHullCellPacking.GetDir(packed) != dir)
                    return false;

                if (RadarHullCellPacking.IsActive(packed))
                    anyActive = true;
            }
        }

        return true;
    }

    private static bool FitsUnconsumedDeck(
        ReadOnlySpan<byte> cells,
        bool[] consumed,
        int width,
        int startX,
        int startY,
        int sizeX,
        int sizeY,
        int chunkMaxX,
        int chunkMaxY)
    {
        if (startX + sizeX - 1 > chunkMaxX || startY + sizeY - 1 > chunkMaxY)
            return false;

        for (var dy = 0; dy < sizeY; dy++)
        {
            var rowOffset = (startY + dy) * width;
            for (var dx = 0; dx < sizeX; dx++)
            {
                var idx = rowOffset + (startX + dx);
                if (consumed[idx])
                    return false;

                if (RadarHullCellPacking.GetKind(cells[idx]) != RadarHullCellKind.Deck)
                    return false;
            }
        }

        return true;
    }

    private static void MarkRect(bool[] consumed, int width, int startX, int startY, int sizeX, int sizeY)
    {
        for (var dy = 0; dy < sizeY; dy++)
        {
            var rowOffset = (startY + dy) * width;
            for (var dx = 0; dx < sizeX; dx++)
            {
                consumed[rowOffset + startX + dx] = true;
            }
        }
    }

    private static List<List<RadarHullDeckPattern>> BuildSortedPatternBuckets(List<RadarHullDeckPattern> patterns)
    {
        var sorted = new List<RadarHullDeckPattern>(patterns.Count);
        for (var i = 0; i < patterns.Count; i++)
        {
            sorted.Add(patterns[i]);
        }

        sorted.Sort((a, b) =>
        {
            var prioCmp = b.Priority.CompareTo(a.Priority);
            if (prioCmp != 0)
                return prioCmp;

            var areaA = Math.Max(1, a.Size.X) * Math.Max(1, a.Size.Y);
            var areaB = Math.Max(1, b.Size.X) * Math.Max(1, b.Size.Y);
            return areaB.CompareTo(areaA);
        });

        var buckets = new List<List<RadarHullDeckPattern>>();
        for (var i = 0; i < sorted.Count; i++)
        {
            var p = sorted[i];
            var area = Math.Max(1, p.Size.X) * Math.Max(1, p.Size.Y);

            if (buckets.Count == 0)
            {
                buckets.Add(new List<RadarHullDeckPattern> { p });
                continue;
            }

            var last = buckets[^1];
            var lastArea = Math.Max(1, last[0].Size.X) * Math.Max(1, last[0].Size.Y);
            if (last[0].Priority == p.Priority && lastArea == area)
            {
                last.Add(p);
            }
            else
            {
                buckets.Add(new List<RadarHullDeckPattern> { p });
            }
        }

        return buckets;
    }

    private static RadarHullDeckPattern? FindFallback1x1Pattern(List<RadarHullDeckPattern> patterns)
    {
        for (var i = 0; i < patterns.Count; i++)
        {
            if (patterns[i].Size == Vector2i.One)
                return patterns[i];
        }

        return patterns.Count > 0 ? patterns[0] : null;
    }

    private static (RadarHullDeckPattern Pattern, int SizeX, int SizeY, bool Rotated) PickWeightedCandidate(
        List<(RadarHullDeckPattern Pattern, int SizeX, int SizeY, bool Rotated)> candidates,
        uint hash)
    {
        if (candidates.Count == 1)
            return candidates[0];

        var totalWeight = 0;
        for (var i = 0; i < candidates.Count; i++)
        {
            totalWeight += Math.Max(1, candidates[i].Pattern.Weight);
        }

        var roll = (int) (hash % (uint) totalWeight);
        var acc = 0;
        for (var i = 0; i < candidates.Count; i++)
        {
            acc += Math.Max(1, candidates[i].Pattern.Weight);
            if (roll < acc)
                return candidates[i];
        }

        return candidates[^1];
    }

    private static int FloorDiv(int value, int divisor)
    {
        var q = value / divisor;
        if ((value ^ divisor) < 0 && q * divisor != value)
            q--;

        return q;
    }

    private static uint HashCoords(int seed, int x, int y)
    {
        unchecked
        {
            var h = (uint) seed;
            h ^= (uint) x * 0x9E3779B1u;
            h = (h ^ (h >> 16)) * 0x85EBCA6Bu;
            h ^= (uint) y * 0xC2B2AE35u;
            h = (h ^ (h >> 13)) * 0x27D4EB2Fu;
            return h ^ (h >> 16);
        }
    }
}

using System.Numerics;
using Content.Shared._Forge.RadarHull;

namespace Content.Client._Forge.RadarHull;

/// <summary>
/// Cached grid-local vertex ready for transformation into radar screen space.
/// </summary>
public readonly record struct HullMeshVertex(Vector2 LocalPos, Vector2 UV, Color BaseColor, bool TintWithHull);

/// <summary>
/// Prebuilt textured and simplified triangle meshes for a single ship/station grid.
/// </summary>
public sealed class RadarHullMesh
{
    public HullMeshVertex[] FullVertices = Array.Empty<HullMeshVertex>();
    public HullMeshVertex[] SimplifiedModuleVertices = Array.Empty<HullMeshVertex>();
}

/// <summary>
/// Builds cached <see cref="RadarHullMesh"/> geometry from a solved <see cref="RadarHullLayout"/>,
/// tile convex polygons, and a <see cref="RadarHullThemePrototype"/>.
/// </summary>
public static class RadarHullMeshBuilder
{
    private const float UvPixelInset = 0.05f;

    private static readonly Vector2[] UnitSquareVertices =
    {
        new(0f, 0f),
        new(0f, 1f),
        new(1f, 1f),
        new(1f, 0f),
    };

    private static readonly Vector2 SimplifiedUv = new(0.5f, 0.5f);

    public static RadarHullMesh Build(
        RadarHullLayout layout,
        RadarHullThemePrototype theme,
        float tileSize,
        Func<Vector2i, IReadOnlyList<Vector2>?>? tilePolygonLookup = null)
    {
        var full = new List<HullMeshVertex>(
            layout.Corners.Count * 24 +
            layout.DeckPatterns.Count * 6 +
            layout.Modules.Count * 6);
        var simplified = new List<HullMeshVertex>(layout.Modules.Count * 6);

        var atlasW = Math.Max(1f, theme.AtlasSize.X);
        var atlasH = Math.Max(1f, theme.AtlasSize.Y);
        var cellPx = Math.Max(1, theme.TilePixelSize);

        var outerBrightness = Math.Clamp(theme.OuterHullBrightness, 0f, 1f);
        var bulkheadBrightness = Math.Clamp(theme.BulkheadBrightness, 0f, 1f);
        var deckBrightness = Math.Clamp(theme.DeckBrightness, 0f, 1f);

        var outerHullColor = new Color(outerBrightness, outerBrightness, outerBrightness, 1f);
        var bulkheadColor = new Color(bulkheadBrightness, bulkheadBrightness, bulkheadBrightness, 1f);
        var deckColor = new Color(deckBrightness, deckBrightness, deckBrightness, 1f);

        // 1. Deck patterns first (lowest layer under bulkheads/outer hull/modules)
        for (var i = 0; i < layout.DeckPatterns.Count; i++)
        {
            var placement = layout.DeckPatterns[i];
            var patW = Math.Max(1, placement.Pattern.Size.X) * cellPx;
            var patH = Math.Max(1, placement.Pattern.Size.Y) * cellPx;
            var atlasPos = placement.Pattern.AtlasPos;

            if (CanEmitSingleRect(placement.GridOrigin, placement.SizeX, placement.SizeY, tilePolygonLookup))
            {
                var min = new Vector2(placement.GridOrigin.X * tileSize, placement.GridOrigin.Y * tileSize);
                var max = new Vector2((placement.GridOrigin.X + placement.SizeX) * tileSize,
                    (placement.GridOrigin.Y + placement.SizeY) * tileSize);

                EmitPatternRect(full, min, max, atlasPos, patW, patH, atlasW, atlasH, placement.Rotated, deckColor, tintWithHull: true);
            }
            else
            {
                for (var dy = 0; dy < placement.SizeY; dy++)
                {
                    for (var dx = 0; dx < placement.SizeX; dx++)
                    {
                        var tilePos = placement.GridOrigin + new Vector2i(dx, dy);
                        var verts = tilePolygonLookup?.Invoke(tilePos) ?? UnitSquareVertices;
                        if (verts.Count < 3)
                            continue;

                        EmitClippedDeckTile(
                            full,
                            tilePos,
                            dx,
                            dy,
                            placement.SizeX,
                            placement.SizeY,
                            tileSize,
                            verts,
                            atlasPos,
                            patW,
                            patH,
                            atlasW,
                            atlasH,
                            placement.Rotated,
                            deckColor);
                    }
                }
            }
        }

        // 2. 4-quadrant autotiled OuterHull & Bulkheads
        for (var i = 0; i < layout.Corners.Count; i++)
        {
            var corner = layout.Corners[i];
            var set = corner.IsOuterHull ? theme.OuterHullCorners : theme.BulkheadCorners;
            var color = corner.IsOuterHull ? outerHullColor : bulkheadColor;
            var verts = tilePolygonLookup?.Invoke(corner.GridPos) ?? UnitSquareVertices;
            if (verts.Count < 3)
                continue;

            if (IsAxisAlignedUnitSquare(verts))
            {
                var bl = new Vector2(corner.GridPos.X * tileSize, corner.GridPos.Y * tileSize);
                var half = tileSize * 0.5f;

                EmitCornerQuadrant(full, bl, 0f, 0f, half, GetCornerOrigin(set, corner.Sw), 0f, 0.5f, 0f, 0.5f, cellPx, atlasW, atlasH, color);
                EmitCornerQuadrant(full, bl, half, 0f, half, GetCornerOrigin(set, corner.Se), 0.5f, 1f, 0f, 0.5f, cellPx, atlasW, atlasH, color);
                EmitCornerQuadrant(full, bl, 0f, half, half, GetCornerOrigin(set, corner.Nw), 0f, 0.5f, 0.5f, 1f, cellPx, atlasW, atlasH, color);
                EmitCornerQuadrant(full, bl, half, half, half, GetCornerOrigin(set, corner.Ne), 0.5f, 1f, 0.5f, 1f, cellPx, atlasW, atlasH, color);
            }
            else
            {
                // Sloped/diagonal hull tile: clip the outer-corner tile texture directly to the tile polygon.
                var originPx = set.OuterCorner;
                EmitClippedTile(full, corner.GridPos, tileSize, verts, originPx, cellPx, cellPx, atlasW, atlasH, RadarHullDir.South, color, tintWithHull: true);
            }
        }

        // 3. Highlighted module accents (Full + Simplified)
        for (var i = 0; i < layout.Modules.Count; i++)
        {
            var mod = layout.Modules[i];
            var style = mod.Style;
            var color = mod.Active && style.ActiveColor is { } activeColor ? activeColor : style.Color;
            var dir = style.RotateWithEntity ? mod.Dir : RadarHullDir.South;

            Vector2i atlasPos;
            int pxW;
            int pxH;

            if (mod.IsCluster && style.ClusterAtlasPos is { } clusterPos && style.ClusterSize is { } clusterSize)
            {
                atlasPos = clusterPos;
                pxW = Math.Max(1, clusterSize.X) * cellPx;
                pxH = Math.Max(1, clusterSize.Y) * cellPx;
                // If rotated 90 degrees into a transposed footprint, rotate UV mapping accordingly.
                if (mod.SizeX != clusterSize.X && mod.SizeY == clusterSize.X)
                    dir = RadarHullDir.East;
            }
            else
            {
                atlasPos = mod.Active && style.ActiveAtlasPos is { } activePos ? activePos : style.AtlasPos;
                pxW = cellPx;
                pxH = cellPx;
            }

            if (mod.SizeX == 1 && mod.SizeY == 1)
            {
                var verts = tilePolygonLookup?.Invoke(mod.GridOrigin) ?? UnitSquareVertices;
                if (verts.Count < 3)
                    continue;

                if (IsAxisAlignedUnitSquare(verts))
                {
                    var min = new Vector2(mod.GridOrigin.X * tileSize, mod.GridOrigin.Y * tileSize);
                    var max = new Vector2((mod.GridOrigin.X + 1) * tileSize, (mod.GridOrigin.Y + 1) * tileSize);
                    EmitModuleQuad(full, min, max, atlasPos, pxW, pxH, atlasW, atlasH, dir, color);
                    EmitSolidQuad(simplified, min, max, color);
                }
                else
                {
                    EmitClippedTile(full, mod.GridOrigin, tileSize, verts, atlasPos, pxW, pxH, atlasW, atlasH, dir, color, tintWithHull: false);
                    EmitClippedSolidTile(simplified, mod.GridOrigin, tileSize, verts, color);
                }
            }
            else
            {
                var min = new Vector2(mod.GridOrigin.X * tileSize, mod.GridOrigin.Y * tileSize);
                var max = new Vector2((mod.GridOrigin.X + mod.SizeX) * tileSize, (mod.GridOrigin.Y + mod.SizeY) * tileSize);
                EmitModuleQuad(full, min, max, atlasPos, pxW, pxH, atlasW, atlasH, dir, color);
                EmitSolidQuad(simplified, min, max, color);
            }
        }

        return new RadarHullMesh
        {
            FullVertices = full.ToArray(),
            SimplifiedModuleVertices = simplified.ToArray(),
        };
    }

    private static bool CanEmitSingleRect(
        Vector2i origin,
        int sizeX,
        int sizeY,
        Func<Vector2i, IReadOnlyList<Vector2>?>? tilePolygonLookup)
    {
        if (tilePolygonLookup == null)
            return true;

        for (var dy = 0; dy < sizeY; dy++)
        {
            for (var dx = 0; dx < sizeX; dx++)
            {
                var verts = tilePolygonLookup(origin + new Vector2i(dx, dy));
                if (verts != null && !IsAxisAlignedUnitSquare(verts))
                    return false;
            }
        }

        return true;
    }

    private static bool IsAxisAlignedUnitSquare(IReadOnlyList<Vector2> verts)
    {
        if (verts.Count != 4)
            return false;

        for (var i = 0; i < 4; i++)
        {
            var v = verts[i];
            var isCorner = (MathF.Abs(v.X) < 0.001f || MathF.Abs(v.X - 1f) < 0.001f) &&
                           (MathF.Abs(v.Y) < 0.001f || MathF.Abs(v.Y - 1f) < 0.001f);
            if (!isCorner)
                return false;
        }

        return true;
    }

    private static Vector2i GetCornerOrigin(RadarHullCornerSet set, RadarHullCornerState state)
    {
        return state switch
        {
            RadarHullCornerState.OuterCorner => set.OuterCorner,
            RadarHullCornerState.HorizontalEdge => set.HorizontalEdge,
            RadarHullCornerState.VerticalEdge => set.VerticalEdge,
            RadarHullCornerState.InnerCorner => set.InnerCorner,
            _ => set.Interior,
        };
    }

    private static void EmitCornerQuadrant(
        List<HullMeshVertex> output,
        Vector2 tileBl,
        float offsetX,
        float offsetY,
        float quadSize,
        Vector2i atlasOrigin,
        float subX0,
        float subX1,
        float subY0,
        float subY1,
        int cellPx,
        float atlasW,
        float atlasH,
        Color color)
    {
        var p00 = new Vector2(tileBl.X + offsetX, tileBl.Y + offsetY);
        var p01 = new Vector2(tileBl.X + offsetX, tileBl.Y + offsetY + quadSize);
        var p11 = new Vector2(tileBl.X + offsetX + quadSize, tileBl.Y + offsetY + quadSize);
        var p10 = new Vector2(tileBl.X + offsetX + quadSize, tileBl.Y + offsetY);

        var uv00 = SampleAtlasUv(subX0, subY0, atlasOrigin, cellPx, cellPx, atlasW, atlasH);
        var uv01 = SampleAtlasUv(subX0, subY1, atlasOrigin, cellPx, cellPx, atlasW, atlasH);
        var uv11 = SampleAtlasUv(subX1, subY1, atlasOrigin, cellPx, cellPx, atlasW, atlasH);
        var uv10 = SampleAtlasUv(subX1, subY0, atlasOrigin, cellPx, cellPx, atlasW, atlasH);

        EmitQuad(output, p00, p01, p11, p10, uv00, uv01, uv11, uv10, color, tintWithHull: true);
    }

    private static void EmitPatternRect(
        List<HullMeshVertex> output,
        Vector2 min,
        Vector2 max,
        Vector2i atlasPos,
        int patPxW,
        int patPxH,
        float atlasW,
        float atlasH,
        bool rotated,
        Color color,
        bool tintWithHull)
    {
        var p00 = new Vector2(min.X, min.Y);
        var p01 = new Vector2(min.X, max.Y);
        var p11 = new Vector2(max.X, max.Y);
        var p10 = new Vector2(max.X, min.Y);

        var dir = rotated ? RadarHullDir.East : RadarHullDir.South;
        var (rx00, ry00) = RotateNormalized(0f, 0f, dir);
        var (rx01, ry01) = RotateNormalized(0f, 1f, dir);
        var (rx11, ry11) = RotateNormalized(1f, 1f, dir);
        var (rx10, ry10) = RotateNormalized(1f, 0f, dir);

        var uv00 = SampleAtlasUv(rx00, ry00, atlasPos, patPxW, patPxH, atlasW, atlasH);
        var uv01 = SampleAtlasUv(rx01, ry01, atlasPos, patPxW, patPxH, atlasW, atlasH);
        var uv11 = SampleAtlasUv(rx11, ry11, atlasPos, patPxW, patPxH, atlasW, atlasH);
        var uv10 = SampleAtlasUv(rx10, ry10, atlasPos, patPxW, patPxH, atlasW, atlasH);

        EmitQuad(output, p00, p01, p11, p10, uv00, uv01, uv11, uv10, color, tintWithHull);
    }

    private static void EmitClippedDeckTile(
        List<HullMeshVertex> output,
        Vector2i tilePos,
        int dx,
        int dy,
        int sizeX,
        int sizeY,
        float tileSize,
        IReadOnlyList<Vector2> verts,
        Vector2i atlasPos,
        int patPxW,
        int patPxH,
        float atlasW,
        float atlasH,
        bool rotated,
        Color color)
    {
        var bl = new Vector2(tilePos.X * tileSize, tilePos.Y * tileSize);
        var dir = rotated ? RadarHullDir.East : RadarHullDir.South;

        var v0 = verts[0];
        var (n0x, n0y) = RotateNormalized((dx + v0.X) / sizeX, (dy + v0.Y) / sizeY, dir);
        var p0 = bl + v0 * tileSize;
        var uv0 = SampleAtlasUv(n0x, n0y, atlasPos, patPxW, patPxH, atlasW, atlasH);

        var prevVert = verts[1];
        var (npx, npy) = RotateNormalized((dx + prevVert.X) / sizeX, (dy + prevVert.Y) / sizeY, dir);
        var pPrev = bl + prevVert * tileSize;
        var uvPrev = SampleAtlasUv(npx, npy, atlasPos, patPxW, patPxH, atlasW, atlasH);

        for (var i = 2; i < verts.Count; i++)
        {
            var curVert = verts[i];
            var (ncx, ncy) = RotateNormalized((dx + curVert.X) / sizeX, (dy + curVert.Y) / sizeY, dir);
            var pCur = bl + curVert * tileSize;
            var uvCur = SampleAtlasUv(ncx, ncy, atlasPos, patPxW, patPxH, atlasW, atlasH);

            output.Add(new HullMeshVertex(p0, uv0, color, true));
            output.Add(new HullMeshVertex(pPrev, uvPrev, color, true));
            output.Add(new HullMeshVertex(pCur, uvCur, color, true));

            pPrev = pCur;
            uvPrev = uvCur;
        }
    }

    private static void EmitModuleQuad(
        List<HullMeshVertex> output,
        Vector2 min,
        Vector2 max,
        Vector2i atlasPos,
        int pxW,
        int pxH,
        float atlasW,
        float atlasH,
        RadarHullDir dir,
        Color color)
    {
        var p00 = new Vector2(min.X, min.Y);
        var p01 = new Vector2(min.X, max.Y);
        var p11 = new Vector2(max.X, max.Y);
        var p10 = new Vector2(max.X, min.Y);

        var (rx00, ry00) = RotateNormalized(0f, 0f, dir);
        var (rx01, ry01) = RotateNormalized(0f, 1f, dir);
        var (rx11, ry11) = RotateNormalized(1f, 1f, dir);
        var (rx10, ry10) = RotateNormalized(1f, 0f, dir);

        var uv00 = SampleAtlasUv(rx00, ry00, atlasPos, pxW, pxH, atlasW, atlasH);
        var uv01 = SampleAtlasUv(rx01, ry01, atlasPos, pxW, pxH, atlasW, atlasH);
        var uv11 = SampleAtlasUv(rx11, ry11, atlasPos, pxW, pxH, atlasW, atlasH);
        var uv10 = SampleAtlasUv(rx10, ry10, atlasPos, pxW, pxH, atlasW, atlasH);

        EmitQuad(output, p00, p01, p11, p10, uv00, uv01, uv11, uv10, color, tintWithHull: false);
    }

    private static void EmitClippedTile(
        List<HullMeshVertex> output,
        Vector2i tilePos,
        float tileSize,
        IReadOnlyList<Vector2> verts,
        Vector2i atlasPos,
        int pxW,
        int pxH,
        float atlasW,
        float atlasH,
        RadarHullDir dir,
        Color color,
        bool tintWithHull)
    {
        var bl = new Vector2(tilePos.X * tileSize, tilePos.Y * tileSize);

        var v0 = verts[0];
        var (r0x, r0y) = RotateNormalized(v0.X, v0.Y, dir);
        var p0 = bl + v0 * tileSize;
        var uv0 = SampleAtlasUv(r0x, r0y, atlasPos, pxW, pxH, atlasW, atlasH);

        var v1 = verts[1];
        var (r1x, r1y) = RotateNormalized(v1.X, v1.Y, dir);
        var pPrev = bl + v1 * tileSize;
        var uvPrev = SampleAtlasUv(r1x, r1y, atlasPos, pxW, pxH, atlasW, atlasH);

        for (var i = 2; i < verts.Count; i++)
        {
            var vc = verts[i];
            var (rcx, rcy) = RotateNormalized(vc.X, vc.Y, dir);
            var pCur = bl + vc * tileSize;
            var uvCur = SampleAtlasUv(rcx, rcy, atlasPos, pxW, pxH, atlasW, atlasH);

            output.Add(new HullMeshVertex(p0, uv0, color, tintWithHull));
            output.Add(new HullMeshVertex(pPrev, uvPrev, color, tintWithHull));
            output.Add(new HullMeshVertex(pCur, uvCur, color, tintWithHull));

            pPrev = pCur;
            uvPrev = uvCur;
        }
    }

    private static void EmitSolidQuad(List<HullMeshVertex> output, Vector2 min, Vector2 max, Color color)
    {
        var p00 = new Vector2(min.X, min.Y);
        var p01 = new Vector2(min.X, max.Y);
        var p11 = new Vector2(max.X, max.Y);
        var p10 = new Vector2(max.X, min.Y);

        EmitQuad(output, p00, p01, p11, p10, SimplifiedUv, SimplifiedUv, SimplifiedUv, SimplifiedUv, color, tintWithHull: false);
    }

    private static void EmitClippedSolidTile(
        List<HullMeshVertex> output,
        Vector2i tilePos,
        float tileSize,
        IReadOnlyList<Vector2> verts,
        Color color)
    {
        var bl = new Vector2(tilePos.X * tileSize, tilePos.Y * tileSize);
        var p0 = bl + verts[0] * tileSize;
        var pPrev = bl + verts[1] * tileSize;

        for (var i = 2; i < verts.Count; i++)
        {
            var pCur = bl + verts[i] * tileSize;
            output.Add(new HullMeshVertex(p0, SimplifiedUv, color, false));
            output.Add(new HullMeshVertex(pPrev, SimplifiedUv, color, false));
            output.Add(new HullMeshVertex(pCur, SimplifiedUv, color, false));
            pPrev = pCur;
        }
    }

    private static void EmitQuad(
        List<HullMeshVertex> output,
        Vector2 p00,
        Vector2 p01,
        Vector2 p11,
        Vector2 p10,
        Vector2 uv00,
        Vector2 uv01,
        Vector2 uv11,
        Vector2 uv10,
        Color color,
        bool tintWithHull)
    {
        output.Add(new HullMeshVertex(p00, uv00, color, tintWithHull));
        output.Add(new HullMeshVertex(p01, uv01, color, tintWithHull));
        output.Add(new HullMeshVertex(p11, uv11, color, tintWithHull));

        output.Add(new HullMeshVertex(p00, uv00, color, tintWithHull));
        output.Add(new HullMeshVertex(p11, uv11, color, tintWithHull));
        output.Add(new HullMeshVertex(p10, uv10, color, tintWithHull));
    }

    private static (float U, float V) RotateNormalized(float nx, float ny, RadarHullDir dir)
    {
        return dir switch
        {
            RadarHullDir.East => (ny, 1f - nx),
            RadarHullDir.North => (1f - nx, 1f - ny),
            RadarHullDir.West => (1f - ny, nx),
            _ => (nx, ny),
        };
    }

    private static Vector2 SampleAtlasUv(
        float nx,
        float ny,
        Vector2i atlasPos,
        int pxW,
        int pxH,
        float atlasW,
        float atlasH)
    {
        var u0 = (atlasPos.X + UvPixelInset) / atlasW;
        var u1 = (atlasPos.X + pxW - UvPixelInset) / atlasW;
        var vTop = (atlasPos.Y + UvPixelInset) / atlasH;
        var vBot = (atlasPos.Y + pxH - UvPixelInset) / atlasH;

        var u = u0 + nx * (u1 - u0);
        var v = vBot + ny * (vTop - vBot);
        return new Vector2(u, v);
    }
}

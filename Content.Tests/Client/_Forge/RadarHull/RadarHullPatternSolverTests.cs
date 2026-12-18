using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Client._Forge.RadarHull;
using Content.Shared._Forge.RadarHull;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests.Client._Forge.RadarHull;

[TestFixture]
[TestOf(typeof(RadarHullPatternSolver))]
public sealed class RadarHullPatternSolverTests
{
    private static RadarHullThemePrototype CreateTestTheme()
    {
        return new RadarHullThemePrototype
        {
            ID = "Test",
            AtlasSize = new Vector2i(256, 256),
            TilePixelSize = 16,
            OuterHullCorners = new RadarHullCornerSet
            {
                OuterCorner = new Vector2i(0, 0),
                HorizontalEdge = new Vector2i(16, 0),
                VerticalEdge = new Vector2i(32, 0),
                InnerCorner = new Vector2i(48, 0),
                Interior = new Vector2i(64, 0),
            },
            BulkheadCorners = new RadarHullCornerSet
            {
                OuterCorner = new Vector2i(0, 16),
                HorizontalEdge = new Vector2i(16, 16),
                VerticalEdge = new Vector2i(32, 16),
                InnerCorner = new Vector2i(48, 16),
                Interior = new Vector2i(64, 16),
            },
            DeckPatterns = new List<RadarHullDeckPattern>
            {
                new() { Id = "2x6", Size = new Vector2i(2, 6), AllowRotate = true, Priority = 30, Weight = 10, AtlasPos = new Vector2i(64, 80) },
                new() { Id = "2x2", Size = new Vector2i(2, 2), AllowRotate = false, Priority = 10, Weight = 10, AtlasPos = new Vector2i(96, 48) },
                new() { Id = "1x1", Size = new Vector2i(1, 1), AllowRotate = false, Priority = 0, Weight = 10, AtlasPos = new Vector2i(0, 48) },
            },
            ModuleStyles = new Dictionary<RadarHullCellKind, RadarHullModuleStyle>
            {
                [RadarHullCellKind.Reactor] = new()
                {
                    Color = Color.Orange,
                    AtlasPos = new Vector2i(48, 32),
                    ClusterSize = new Vector2i(2, 2),
                    ClusterAtlasPos = new Vector2i(128, 128),
                    RotateWithEntity = false,
                },
                [RadarHullCellKind.Thruster] = new()
                {
                    Color = Color.LimeGreen,
                    ActiveColor = Color.LightGreen,
                    AtlasPos = new Vector2i(0, 32),
                    ActiveAtlasPos = new Vector2i(16, 32),
                    RotateWithEntity = true,
                },
            },
        };
    }

    [Test]
    public void OuterHullCornersMatchLShapedCutout()
    {
        // 3x3 solid deck except (2,2) is Empty -> creates an inner corner at (1,1)
        const int w = 3;
        const int h = 3;
        var cells = new byte[w * h];
        var deck = RadarHullCellPacking.Pack(RadarHullCellKind.Deck);
        Array.Fill(cells, deck);
        cells[2 * w + 2] = 0; // (2,2) Empty

        var layout = RadarHullPatternSolver.Solve(cells, Vector2i.Zero, w, h, CreateTestTheme());

        // Center tile (1,1) touches no empty cardinally, wait: (2,2) is diagonal from (1,1) so (1,1) is NOT outer hull,
        // while (1,2) IS outer hull (empty at 2,2) and (2,1) IS outer hull (empty at 2,2).
        // Let's check (0,0) bottom-left corner: SW must be OuterCorner, SE HorizontalEdge, NW VerticalEdge, NE Interior.
        var bl = layout.Corners.Find(c => c.GridPos == new Vector2i(0, 0));
        Assert.That(bl.IsOuterHull, Is.True);
        Assert.That(bl.Sw, Is.EqualTo(RadarHullCornerState.OuterCorner));
        Assert.That(bl.Se, Is.EqualTo(RadarHullCornerState.HorizontalEdge));
        Assert.That(bl.Nw, Is.EqualTo(RadarHullCornerState.VerticalEdge));
        Assert.That(bl.Ne, Is.EqualTo(RadarHullCornerState.Interior));

        // Tile (1,2) has W=(0,2) solid, S=(1,1) solid, SW=(0,1) solid, E=(2,2) empty, N=out-of-bounds empty:
        // NE quadrant has !E && !N -> OuterCorner; SW quadrant has W && S && SW -> Interior.
        var topMid = layout.Corners.Find(c => c.GridPos == new Vector2i(1, 2));
        Assert.That(topMid.Ne, Is.EqualTo(RadarHullCornerState.OuterCorner));
        Assert.That(topMid.Sw, Is.EqualTo(RadarHullCornerState.Interior));
    }

    [Test]
    public void BulkheadConnectsToAdjacentBulkheadAndOuterHull()
    {
        // 4x3 grid: outer ring is outer hull, interior (1,1) and (2,1) are bulkheads
        const int w = 4;
        const int h = 3;
        var cells = new byte[w * h];
        var deck = RadarHullCellPacking.Pack(RadarHullCellKind.Deck);
        var bulkhead = RadarHullCellPacking.Pack(RadarHullCellKind.Bulkhead);
        Array.Fill(cells, deck);
        cells[1 * w + 1] = bulkhead;
        cells[1 * w + 2] = bulkhead;

        var layout = RadarHullPatternSolver.Solve(cells, Vector2i.Zero, w, h, CreateTestTheme());
        var leftBulkhead = layout.Corners.Find(c => c.GridPos == new Vector2i(1, 1));

        Assert.That(leftBulkhead.IsOuterHull, Is.False);
        // Connected to outer hull on West (0,1), South (1,0), North (1,2) and bulkhead on East (2,1),
        // and all 4 diagonals are outer hull -> all 4 quadrants are Interior!
        Assert.That(leftBulkhead.Sw, Is.EqualTo(RadarHullCornerState.Interior));
        Assert.That(leftBulkhead.Se, Is.EqualTo(RadarHullCornerState.Interior));
        Assert.That(leftBulkhead.Nw, Is.EqualTo(RadarHullCornerState.Interior));
        Assert.That(leftBulkhead.Ne, Is.EqualTo(RadarHullCornerState.Interior));
    }

    [Test]
    public void StampsTwoBySixDeckPatternInsideInterior()
    {
        // 4x8 ship: 1-tile outer hull border leaves an exact 2x6 interior deck at (1..2, 1..6)
        const int w = 4;
        const int h = 8;
        var cells = new byte[w * h];
        Array.Fill(cells, RadarHullCellPacking.Pack(RadarHullCellKind.Deck));

        var layout = RadarHullPatternSolver.Solve(cells, Vector2i.Zero, w, h, CreateTestTheme());

        Assert.That(layout.DeckPatterns.Count, Is.EqualTo(1));
        var pat = layout.DeckPatterns[0];
        Assert.That(pat.Pattern.Id, Is.EqualTo("2x6"));
        Assert.That(pat.SizeX, Is.EqualTo(2));
        Assert.That(pat.SizeY, Is.EqualTo(6));
        Assert.That(pat.GridOrigin, Is.EqualTo(new Vector2i(1, 1)));
    }

    [Test]
    public void ChunkIsolationKeepsRemoteChunkPatternsStableOnDamage()
    {
        // 16x8 ship spanning two 8x8 chunks: chunk (0,0) = x 0..7, chunk (1,0) = x 8..15
        const int w = 16;
        const int h = 8;
        var theme = CreateTestTheme();

        var intact = new byte[w * h];
        Array.Fill(intact, RadarHullCellPacking.Pack(RadarHullCellKind.Deck));

        var damaged = (byte[]) intact.Clone();
        // Blow a hole inside chunk (0,0) interior at (2,3)
        damaged[3 * w + 2] = 0;

        var layoutIntact = RadarHullPatternSolver.Solve(intact, Vector2i.Zero, w, h, theme, 42);
        var layoutDamaged = RadarHullPatternSolver.Solve(damaged, Vector2i.Zero, w, h, theme, 42);

        // Every deck placement wholly inside chunk (1,0) (x >= 9, away from seam) must remain identical
        var intactRight = layoutIntact.DeckPatterns.FindAll(p => p.GridOrigin.X >= 8);
        var damagedRight = layoutDamaged.DeckPatterns.FindAll(p => p.GridOrigin.X >= 8);

        Assert.That(intactRight.Count, Is.GreaterThan(0));
        Assert.That(damagedRight, Is.EqualTo(intactRight));
    }

    [Test]
    public void ClustersReactorsAndBuildsValidMeshesIncludingSlopedTiles()
    {
        const int w = 5;
        const int h = 5;
        var theme = CreateTestTheme();
        var cells = new byte[w * h];
        Array.Fill(cells, RadarHullCellPacking.Pack(RadarHullCellKind.Deck));

        var reactor = RadarHullCellPacking.Pack(RadarHullCellKind.Reactor, active: true);
        cells[1 * w + 1] = reactor;
        cells[1 * w + 2] = reactor;
        cells[2 * w + 1] = reactor;
        cells[2 * w + 2] = reactor;
        cells[0 * w + 2] = RadarHullCellPacking.Pack(RadarHullCellKind.Thruster, RadarHullDir.South, active: true);

        var layout = RadarHullPatternSolver.Solve(cells, Vector2i.Zero, w, h, theme);
        var reactorClusters = layout.Modules.FindAll(m => m.Kind == RadarHullCellKind.Reactor);
        Assert.That(reactorClusters.Count, Is.EqualTo(1));
        Assert.That(reactorClusters[0].IsCluster, Is.True);
        Assert.That(reactorClusters[0].SizeX, Is.EqualTo(2));
        Assert.That(reactorClusters[0].SizeY, Is.EqualTo(2));

        // Simulate a sloped triangle tile at (0,0)
        var triangleTile = new[] { new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0f) };
        var mesh = RadarHullMeshBuilder.Build(
            layout,
            theme,
            1f,
            pos => pos == Vector2i.Zero ? triangleTile : null);

        Assert.That(mesh.FullVertices.Length, Is.GreaterThan(0));
        Assert.That(mesh.FullVertices.Length % 3, Is.EqualTo(0));
        Assert.That(mesh.SimplifiedModuleVertices.Length, Is.GreaterThan(0));
        Assert.That(mesh.SimplifiedModuleVertices.Length % 3, Is.EqualTo(0));

        foreach (var v in mesh.FullVertices)
        {
            Assert.That(v.UV.X, Is.InRange(0f, 1f));
            Assert.That(v.UV.Y, Is.InRange(0f, 1f));
        }
    }
}

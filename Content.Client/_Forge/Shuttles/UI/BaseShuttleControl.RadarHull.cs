using System.Numerics;
using Content.Client._Forge.RadarHull;
using Content.Shared._Forge.RadarHull;
using Robust.Client.Graphics;
using Robust.Shared.Map.Components;

namespace Content.Client.Shuttles.UI;

public partial class BaseShuttleControl
{
    private const int ForgeHullBatchSize = 6 * 4096;

    private RadarHullRenderSystem? _forgeHullRender;

    private DrawVertexUV2DColor[] _forgeHullBatch = new DrawVertexUV2DColor[6 * 256];
    private int _forgeHullBatchCount;

    private DrawVertexUV2DColor[] _forgeSimplifiedBatch = new DrawVertexUV2DColor[6 * 128];
    private int _forgeSimplifiedBatchCount;

    public bool EnableHullPatterns { get; set; } = true;

    private enum ForgeHullDrawOutcome : byte
    {
        NotHandled = 0,
        HandledFull = 1,
        SimplifiedModules = 2,
    }

    private RadarHullRenderSystem GetForgeHullRenderSystem()
    {
        return _forgeHullRender ??= EntManager.System<RadarHullRenderSystem>();
    }

    private ForgeHullDrawOutcome TryDrawOrQueueRadarHull(
        DrawingHandleScreen handle,
        Matrix3x2 gridToView,
        Entity<MapGridComponent> grid,
        Color iffColor,
        bool queue,
        out RadarHullMesh? simplifiedMesh)
    {
        simplifiedMesh = null;

        if (!EnableHullPatterns)
            return ForgeHullDrawOutcome.NotHandled;

        var hullRender = GetForgeHullRenderSystem();
        var mode = hullRender.RenderMode;
        if (mode == RadarHullRenderMode.Off)
            return ForgeHullDrawOutcome.NotHandled;

        if (!hullRender.TryGetMesh(grid, out var mesh) || hullRender.Theme is not { } theme)
            return ForgeHullDrawOutcome.NotHandled;

        if (mode == RadarHullRenderMode.Simplified)
        {
            simplifiedMesh = mesh;
            return ForgeHullDrawOutcome.SimplifiedModules;
        }

        if (MinimapScale < hullRender.MinScale || hullRender.AtlasTexture is not { } atlas)
            return ForgeHullDrawOutcome.NotHandled;

        if (mesh.FullVertices.Length == 0)
            return ForgeHullDrawOutcome.NotHandled;

        var hullColor = Color.InterpolateBetween(BackingColor, iffColor, theme.HullTintStrength).WithAlpha(1f);
        var modulate = handle.Modulate;

        var verts = mesh.FullVertices;
        for (var i = 0; i + 2 < verts.Length; i += 3)
        {
            if (_forgeHullBatchCount + 3 > _forgeHullBatch.Length)
            {
                if (_forgeHullBatch.Length < ForgeHullBatchSize)
                    Array.Resize(ref _forgeHullBatch, _forgeHullBatch.Length * 2);
                else
                    ForgeFlushHullBatch(handle, atlas);
            }

            for (var j = 0; j < 3; j++)
            {
                var v = verts[i + j];
                var baseColor = v.BaseColor;
                var tinted = v.TintWithHull
                    ? new Color(
                        baseColor.R * hullColor.R,
                        baseColor.G * hullColor.G,
                        baseColor.B * hullColor.B,
                        baseColor.A)
                    : baseColor;

                var linear = Color.FromSrgb(tinted * modulate);
                _forgeHullBatch[_forgeHullBatchCount++] = new DrawVertexUV2DColor(
                    Vector2.Transform(v.LocalPos, gridToView),
                    v.UV,
                    linear);
            }
        }

        if (!queue)
            ForgeFlushHullBatch(handle, atlas);

        return ForgeHullDrawOutcome.HandledFull;
    }

    private void ForgeQueueOrDrawSimplifiedModules(
        DrawingHandleScreen handle,
        Matrix3x2 gridToView,
        RadarHullMesh? mesh,
        bool queue)
    {
        if (mesh == null || mesh.SimplifiedModuleVertices.Length == 0)
            return;

        var modulate = handle.Modulate;
        var verts = mesh.SimplifiedModuleVertices;

        for (var i = 0; i + 2 < verts.Length; i += 3)
        {
            if (_forgeSimplifiedBatchCount + 3 > _forgeSimplifiedBatch.Length)
            {
                if (_forgeSimplifiedBatch.Length < ForgeHullBatchSize)
                    Array.Resize(ref _forgeSimplifiedBatch, _forgeSimplifiedBatch.Length * 2);
                else
                    ForgeFlushSimplifiedModules(handle);
            }

            for (var j = 0; j < 3; j++)
            {
                var v = verts[i + j];
                var linear = Color.FromSrgb(v.BaseColor * modulate);
                _forgeSimplifiedBatch[_forgeSimplifiedBatchCount++] = new DrawVertexUV2DColor(
                    Vector2.Transform(v.LocalPos, gridToView),
                    v.UV,
                    linear);
            }
        }

        if (!queue)
            ForgeFlushSimplifiedModules(handle);
    }

    protected void ForgeFlushHullBatch(DrawingHandleScreen handle)
    {
        if (_forgeHullBatchCount == 0)
            return;

        if (GetForgeHullRenderSystem().AtlasTexture is not { } atlas)
        {
            _forgeHullBatchCount = 0;
            return;
        }

        ForgeFlushHullBatch(handle, atlas);
    }

    private void ForgeFlushHullBatch(DrawingHandleScreen handle, Texture atlas)
    {
        if (_forgeHullBatchCount == 0)
            return;

        handle.DrawPrimitives(
            DrawPrimitiveTopology.TriangleList,
            atlas,
            new ReadOnlySpan<DrawVertexUV2DColor>(_forgeHullBatch, 0, _forgeHullBatchCount));
        _forgeHullBatchCount = 0;
    }

    protected void ForgeFlushSimplifiedModules(DrawingHandleScreen handle)
    {
        if (_forgeSimplifiedBatchCount == 0)
            return;

        handle.DrawPrimitives(
            DrawPrimitiveTopology.TriangleList,
            Texture.White,
            new ReadOnlySpan<DrawVertexUV2DColor>(_forgeSimplifiedBatch, 0, _forgeSimplifiedBatchCount));
        _forgeSimplifiedBatchCount = 0;
    }
}

using System.Numerics;
using Content.Client._Forge.UserInterface;
using Content.Client.Resources;
using Content.Shared._Forge.Minigames;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._Forge.Minigames;

public enum MinigameTextAlign : byte
{
    Left,
    Center,
    Right,
}

/// <summary>
/// Safe virtual-coordinate 2D drawing context over <see cref="DrawingHandleScreen"/>.
/// Always routes rectangles through <see cref="ForgeBox"/> to avoid inverted <see cref="UIBox2"/> assertions,
/// caches fonts and SS14 sprite textures, and guards against headless test environments.
/// </summary>
public sealed class MinigameDrawContext
{
    private static readonly ResPath DefaultFontPath = new("/Fonts/NotoSans/NotoSans-Regular.ttf");
    private static readonly ResPath BoldFontPath = new("/Fonts/NotoSans/NotoSans-Bold.ttf");
    private static readonly ResPath MonoFontPath = new("/Fonts/RobotoMono/RobotoMono-Regular.ttf");

    private readonly IResourceCache _resources;
    private readonly IEntityManager _entities;
    private readonly Dictionary<(ResPath Path, int Size), Font?> _fontCache = new();
    private readonly Dictionary<(ResPath Path, string State), Texture?> _rsiCache = new();
    private readonly Dictionary<EntProtoId, Texture?> _entityIconCache = new();

    private DrawingHandleScreen _handle = default!;
    private Vector2 _origin;
    private float _scale = 1f;

    public Vector2 VirtualSize { get; private set; } = new(360f, 240f);
    public Vector2 ShakeOffset { get; set; }

    public MinigameDrawContext(IResourceCache resources, IEntityManager entities)
    {
        _resources = resources;
        _entities = entities;
    }

    public void Begin(DrawingHandleScreen handle, Vector2 virtualSize, Vector2 origin, float scale, Vector2 shakeOffset)
    {
        _handle = handle;
        VirtualSize = new Vector2(MathF.Max(1f, virtualSize.X), MathF.Max(1f, virtualSize.Y));
        _origin = origin;
        _scale = MathF.Max(0.01f, scale);
        ShakeOffset = shakeOffset;
    }

    public Vector2 ToScreen(Vector2 virtualPos)
    {
        return _origin + (virtualPos + ShakeOffset) * _scale;
    }

    public UIBox2 ToScreenBox(float x, float y, float width, float height)
    {
        var p = ToScreen(new Vector2(x, y));
        return ForgeBox.FromDimensions(p.X, p.Y, width * _scale, height * _scale);
    }

    public void Clear(Color color)
    {
        var p = _origin;
        _handle.DrawRect(ForgeBox.FromDimensions(p.X, p.Y, VirtualSize.X * _scale, VirtualSize.Y * _scale), color);
    }

    public void Rect(float x, float y, float width, float height, Color color, bool filled = true)
    {
        _handle.DrawRect(ToScreenBox(x, y, width, height), color, filled);
    }

    public void RectOutline(float x, float y, float width, float height, Color color, float thickness = 1f)
    {
        if (thickness <= 1.1f)
        {
            Rect(x, y, width, height, color, filled: false);
            return;
        }

        Rect(x, y, width, thickness, color);
        Rect(x, y + height - thickness, width, thickness, color);
        Rect(x, y, thickness, height, color);
        Rect(x + width - thickness, y, thickness, height, color);
    }

    public void Circle(Vector2 center, float radius, Color color, bool filled = true)
    {
        _handle.DrawCircle(ToScreen(center), MathF.Max(0.5f, radius * _scale), color, filled);
    }

    public void Line(Vector2 a, Vector2 b, Color color)
    {
        _handle.DrawLine(ToScreen(a), ToScreen(b), color);
    }

    public void Polyline(IReadOnlyList<Vector2> points, Color color)
    {
        if (points.Count < 2)
            return;

        for (var i = 0; i < points.Count - 1; i++)
        {
            Line(points[i], points[i + 1], color);
        }
    }

    public void ProgressBar(
        float x,
        float y,
        float width,
        float height,
        float ratio,
        Color fillColor,
        Color backColor,
        Color borderColor)
    {
        Rect(x, y, width, height, backColor);
        var fillW = width * MinigameMath.Clamp01(ratio);
        if (fillW > 0.5f)
            Rect(x, y, fillW, height, fillColor);
        RectOutline(x, y, width, height, borderColor);
    }

    public void GridLines<T>(MinigameGrid<T> grid, Vector2 origin, Vector2 cellSize, Color color)
    {
        var totalW = grid.Width * cellSize.X;
        var totalH = grid.Height * cellSize.Y;
        for (var x = 0; x <= grid.Width; x++)
        {
            var px = origin.X + x * cellSize.X;
            Line(new Vector2(px, origin.Y), new Vector2(px, origin.Y + totalH), color);
        }

        for (var y = 0; y <= grid.Height; y++)
        {
            var py = origin.Y + y * cellSize.Y;
            Line(new Vector2(origin.X, py), new Vector2(origin.X + totalW, py), color);
        }
    }

    public void DrawTexture(Texture texture, float x, float y, float width, float height, Color? modulate = null)
    {
        _handle.DrawTextureRect(texture, ToScreenBox(x, y, width, height), modulate);
    }

    public void DrawSprite(SpriteSpecifier specifier, Vector2 center, Vector2 size, Color? modulate = null)
    {
        if (!_entities.TrySystem<SpriteSystem>(out var sprites))
            return;

        var tex = sprites.Frame0(specifier);
        DrawTexture(tex, center.X - size.X * 0.5f, center.Y - size.Y * 0.5f, size.X, size.Y, modulate);
    }

    public void DrawRsi(ResPath rsiPath, string state, Vector2 center, Vector2 size, Color? modulate = null)
    {
        var key = (rsiPath, state);
        if (!_rsiCache.TryGetValue(key, out var tex))
        {
            tex = null;
            if (_entities.TrySystem<SpriteSystem>(out var sprites))
                tex = sprites.Frame0(new SpriteSpecifier.Rsi(rsiPath, state));
            _rsiCache[key] = tex;
        }

        if (tex != null)
            DrawTexture(tex, center.X - size.X * 0.5f, center.Y - size.Y * 0.5f, size.X, size.Y, modulate);
    }

    public void DrawEntityIcon(EntProtoId prototypeId, Vector2 center, Vector2 size, Color? modulate = null)
    {
        if (!_entityIconCache.TryGetValue(prototypeId, out var tex))
        {
            tex = null;
            if (_entities.TrySystem<SpriteSystem>(out var sprites))
                tex = sprites.GetPrototypeIcon(prototypeId).Default;
            _entityIconCache[prototypeId] = tex;
        }

        if (tex != null)
            DrawTexture(tex, center.X - size.X * 0.5f, center.Y - size.Y * 0.5f, size.X, size.Y, modulate);
    }

    public void Text(
        string text,
        Vector2 virtualPos,
        float fontSize,
        Color color,
        MinigameTextAlign align = MinigameTextAlign.Left,
        bool bold = false,
        bool mono = false)
    {
        if (string.IsNullOrEmpty(text))
            return;

        var scaledSize = Math.Clamp((int) MathF.Round(fontSize * _scale), 8, 64);
        var path = mono ? MonoFontPath : bold ? BoldFontPath : DefaultFontPath;
        var font = GetFont(path, scaledSize);
        if (font == null)
            return;

        var dims = _handle.GetDimensions(font, text, 1f);
        var pos = ToScreen(virtualPos);
        if (align == MinigameTextAlign.Center)
            pos.X -= dims.X * 0.5f;
        else if (align == MinigameTextAlign.Right)
            pos.X -= dims.X;

        _handle.DrawString(font, pos, text, color);
    }

    private Font? GetFont(ResPath path, int size)
    {
        var key = (path, size);
        if (_fontCache.TryGetValue(key, out var cached))
            return cached;

        Font? font = null;
        if (_resources.TryGetResource<FontResource>(path, out var resource))
            font = new VectorFont(resource, size);

        _fontCache[key] = font;
        return font;
    }
}

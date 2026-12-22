using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Timing;

namespace Content.Client._Forge.Minigames;

/// <summary>
/// High-FPS virtual-coordinate 2D canvas control powering Forge minigame scenes.
/// Handles aspect-preserving letterboxing, pointer mapping, frame delta clamping, and optional keyboard capture.
/// </summary>
public sealed class ForgeMinigameCanvas : Control
{
    public const float MaxFrameDelta = 0.05f;

    private readonly MinigameDrawContext _drawContext;
    private Vector2 _virtualSize = new(360f, 240f);
    private Vector2 _viewportOrigin;
    private float _viewportScale = 1f;

    public MinigameInputState Input { get; } = new();
    public bool CaptureKeyboard { get; set; }
    public Func<Vector2> ShakeProvider { get; set; } = GetZeroShake;

    public event Action<float>? OnUpdate;
    public event Action<MinigameDrawContext>? OnDraw;
    public event Action? OnFocusLost;

    public Vector2 VirtualSize
    {
        get => _virtualSize;
        set => _virtualSize = new Vector2(MathF.Max(1f, value.X), MathF.Max(1f, value.Y));
    }

    public ForgeMinigameCanvas()
    {
        var resources = IoCManager.Resolve<IResourceCache>();
        var entities = IoCManager.Resolve<IEntityManager>();
        _drawContext = new MinigameDrawContext(resources, entities);

        MouseFilter = MouseFilterMode.Stop;
        RectClipContent = true;
        HorizontalExpand = true;
        VerticalExpand = true;
        CanKeyboardFocus = true;
    }

    public void RequestFocusIfCaptured()
    {
        if (CaptureKeyboard && IsInsideTree)
            GrabKeyboardFocus();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        var dt = MathF.Min(args.DeltaSeconds, MaxFrameDelta);
        UpdateViewportTransform();
        OnUpdate?.Invoke(dt);
        Input.EndFrame();
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        UpdateViewportTransform();
        _drawContext.Begin(handle, _virtualSize, _viewportOrigin, _viewportScale, ShakeProvider());
        OnDraw?.Invoke(_drawContext);
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        UpdateViewportTransform();
        UpdatePointer(args.RelativePixelPosition);
    }

    protected override void MouseExited()
    {
        base.MouseExited();
        Input.PointerInside = false;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        UpdateViewportTransform();
        if (args.PointerLocation.IsValid)
            UpdatePointer(args.RelativePixelPosition);

        Input.HandleKeyDown(args, CaptureKeyboard);
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);
        UpdateViewportTransform();
        if (args.PointerLocation.IsValid)
            UpdatePointer(args.RelativePixelPosition);

        Input.HandleKeyUp(args, CaptureKeyboard);
    }

    protected override void ControlFocusExited()
    {
        base.ControlFocusExited();
        Input.ReleasePointer();
    }

    protected override void KeyboardFocusExited()
    {
        base.KeyboardFocusExited();
        Input.ReleaseAll();
        if (CaptureKeyboard)
            OnFocusLost?.Invoke();
    }

    private void UpdateViewportTransform()
    {
        var size = PixelSize;
        if (size.X <= 1 || size.Y <= 1)
        {
            _viewportScale = 1f;
            _viewportOrigin = Vector2.Zero;
            return;
        }

        var sx = size.X / _virtualSize.X;
        var sy = size.Y / _virtualSize.Y;
        _viewportScale = MathF.Max(0.01f, MathF.Min(sx, sy));
        _viewportOrigin = new Vector2(
            (size.X - _virtualSize.X * _viewportScale) * 0.5f,
            (size.Y - _virtualSize.Y * _viewportScale) * 0.5f);
    }

    private void UpdatePointer(Vector2 localPixelPos)
    {
        var vp = ScreenToVirtual(localPixelPos);
        var inside = vp.X >= 0f && vp.Y >= 0f && vp.X <= _virtualSize.X && vp.Y <= _virtualSize.Y;
        Input.SetPointer(vp, inside);
    }

    private Vector2 ScreenToVirtual(Vector2 pixelPos)
    {
        if (_viewportScale <= 1e-4f)
            return Vector2.Zero;

        return (pixelPos - _viewportOrigin) / _viewportScale;
    }

    private static Vector2 GetZeroShake()
    {
        return Vector2.Zero;
    }
}

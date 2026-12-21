using System.Numerics;
using Content.Shared.Input;
using Robust.Client.UserInterface;
using Robust.Shared.Input;

namespace Content.Client._Forge.Minigames;

public enum MinigameKey : byte
{
    Up,
    Down,
    Left,
    Right,
    Primary,
    Secondary,
    Tertiary,
    Pause,
    Cancel,
}

/// <summary>
/// Per-frame snapshot of logical minigame keyboard and pointer inputs in virtual canvas coordinates.
/// Maps SS14's bound key functions (<c>Arcade*</c>, <c>Move*</c>, <c>TextSubmit</c>, <c>EscapeMenu</c>)
/// so both keyboard-captured arcade sessions and mouse-only action overlays respect player keybindings.
/// </summary>
public sealed class MinigameInputState
{
    private const int KeyCount = 9;
    private readonly bool[] _down = new bool[KeyCount];
    private readonly bool[] _pressed = new bool[KeyCount];
    private readonly bool[] _released = new bool[KeyCount];

    public Vector2 PointerPosition { get; private set; }
    public Vector2 PointerDelta { get; private set; }
    public bool PointerInside { get; set; }
    public bool PrimaryMouseDown { get; private set; }
    public bool PrimaryMouseJustPressed { get; private set; }
    public bool PrimaryMouseJustReleased { get; private set; }
    public bool SecondaryMouseDown { get; private set; }
    public bool SecondaryMouseJustPressed { get; private set; }

    public bool IsDown(MinigameKey key)
    {
        return _down[(int) key];
    }

    public bool WasPressed(MinigameKey key)
    {
        return _pressed[(int) key];
    }

    public bool WasReleased(MinigameKey key)
    {
        return _released[(int) key];
    }

    public void SetPointer(Vector2 virtualPos, bool inside)
    {
        PointerDelta = virtualPos - PointerPosition;
        PointerPosition = virtualPos;
        PointerInside = inside;
    }

    public void HandleKeyDown(GUIBoundKeyEventArgs args, bool captureKeyboard)
    {
        if (args.Function == EngineKeyFunctions.UIClick)
        {
            if (!PrimaryMouseDown)
                PrimaryMouseJustPressed = true;
            PrimaryMouseDown = true;
            return;
        }

        if (args.Function == EngineKeyFunctions.UIRightClick)
        {
            if (!SecondaryMouseDown)
                SecondaryMouseJustPressed = true;
            SecondaryMouseDown = true;
            return;
        }

        if (TryMapFunction(args.Function, captureKeyboard, out var key))
        {
            var idx = (int) key;
            if (!_down[idx])
                _pressed[idx] = true;
            _down[idx] = true;
            if (captureKeyboard || key == MinigameKey.Primary)
                args.Handle();
        }
    }

    public void HandleKeyUp(GUIBoundKeyEventArgs args, bool captureKeyboard)
    {
        if (args.Function == EngineKeyFunctions.UIClick)
        {
            if (PrimaryMouseDown)
                PrimaryMouseJustReleased = true;
            PrimaryMouseDown = false;
            return;
        }

        if (args.Function == EngineKeyFunctions.UIRightClick)
        {
            SecondaryMouseDown = false;
            return;
        }

        if (TryMapFunction(args.Function, captureKeyboard, out var key))
        {
            var idx = (int) key;
            if (_down[idx])
                _released[idx] = true;
            _down[idx] = false;
            if (captureKeyboard || key == MinigameKey.Primary)
                args.Handle();
        }
    }

    public void EndFrame()
    {
        Array.Clear(_pressed);
        Array.Clear(_released);
        PrimaryMouseJustPressed = false;
        PrimaryMouseJustReleased = false;
        SecondaryMouseJustPressed = false;
        PointerDelta = Vector2.Zero;
    }

    public void ReleaseAll()
    {
        Array.Clear(_down);
        Array.Clear(_pressed);
        Array.Clear(_released);
        PrimaryMouseDown = false;
        PrimaryMouseJustPressed = false;
        PrimaryMouseJustReleased = false;
        SecondaryMouseDown = false;
        SecondaryMouseJustPressed = false;
    }

    private static bool TryMapFunction(BoundKeyFunction func, bool captureKeyboard, out MinigameKey mapped)
    {
        if (func == ContentKeyFunctions.Arcade1 || func == EngineKeyFunctions.TextSubmit || func == EngineKeyFunctions.Use)
        {
            mapped = MinigameKey.Primary;
            return true;
        }

        if (func == ContentKeyFunctions.Arcade2 || func == EngineKeyFunctions.UseSecondary)
        {
            mapped = MinigameKey.Secondary;
            return true;
        }

        if (func == ContentKeyFunctions.Arcade3)
        {
            mapped = MinigameKey.Tertiary;
            return true;
        }

        if (func == EngineKeyFunctions.EscapeMenu)
        {
            mapped = MinigameKey.Cancel;
            return true;
        }

        if (!captureKeyboard)
        {
            mapped = default;
            return false;
        }

        if (func == ContentKeyFunctions.ArcadeUp || func == EngineKeyFunctions.MoveUp)
        {
            mapped = MinigameKey.Up;
            return true;
        }

        if (func == ContentKeyFunctions.ArcadeDown || func == EngineKeyFunctions.MoveDown)
        {
            mapped = MinigameKey.Down;
            return true;
        }

        if (func == ContentKeyFunctions.ArcadeLeft || func == EngineKeyFunctions.MoveLeft)
        {
            mapped = MinigameKey.Left;
            return true;
        }

        if (func == ContentKeyFunctions.ArcadeRight || func == EngineKeyFunctions.MoveRight)
        {
            mapped = MinigameKey.Right;
            return true;
        }

        mapped = default;
        return false;
    }
}

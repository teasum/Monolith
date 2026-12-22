using System.Numerics;
using Content.Shared._Forge.Minigames;
using Robust.Client.UserInterface;

namespace Content.Client._Forge.Minigames;

/// <summary>
/// Ready-to-use 2D Canvas scene view providing a virtual-coordinate canvas, deterministic RNG,
/// pooled particles + screen shake, state machine, 2D actor world, drag-and-drop controller,
/// and an optional fixed-timestep 60 Hz simulation accumulator.
/// Use with <c>[ForgeMinigameId("...")]</c> for zero-config minigames.
/// </summary>
public abstract class ForgeMinigameSceneView : ForgeMinigameClientView
{
    public const float DefaultFixedStep = 1f / 60f;

    private float _fixedAccum;
    private MinigameParticleSystem? _particles;
    private MinigameStateMachine? _stateMachine;
    private MinigameWorld? _world;
    private MinigameDragController? _drag;

    public ForgeMinigameCanvas Canvas { get; }
    public MinigameRng Rng { get; protected set; }
    public MinigameInputState Input => Canvas.Input;
    public MinigameParticleSystem Particles => _particles ??= new MinigameParticleSystem();
    public MinigameStateMachine StateMachine => _stateMachine ??= new MinigameStateMachine();
    public MinigameWorld World => _world ??= new MinigameWorld();
    public MinigameDragController Drag => _drag ??= new MinigameDragController();

    protected virtual Vector2 DefaultVirtualSize => new(360f, 240f);
    protected virtual bool UseFixedTimestep => false;
    protected virtual float FixedStepSeconds => DefaultFixedStep;
    protected virtual bool AutoPauseOnFocusLoss => true;

    public override Control RootControl => Canvas;

    protected ForgeMinigameSceneView()
    {
        Canvas = new ForgeMinigameCanvas
        {
            VirtualSize = new Vector2(360f, 240f),
            ShakeProvider = () => _particles?.ShakeOffset ?? Vector2.Zero,
        };
        Canvas.OnUpdate += HandleCanvasUpdate;
        Canvas.OnDraw += HandleCanvasDraw;
        Canvas.OnFocusLost += HandleFocusLost;
    }

    public override void OnStart(ForgeMinigameClientContext context)
    {
        Rng = new MinigameRng(context.Seed);
        Canvas.VirtualSize = DefaultVirtualSize;
        Canvas.CaptureKeyboard = context.CaptureKeyboard;
        _particles?.Clear();
        _stateMachine?.Clear();
        _world?.Clear();
        _drag?.Clear();
        _fixedAccum = 0f;
        OnSceneStart();
    }

    public override void RequestInitialFocus()
    {
        Canvas.RequestFocusIfCaptured();
    }

    public override void OnDispose()
    {
        Canvas.OnUpdate -= HandleCanvasUpdate;
        Canvas.OnDraw -= HandleCanvasDraw;
        Canvas.OnFocusLost -= HandleFocusLost;
        _stateMachine?.Clear();
        _world?.Clear();
        _drag?.Clear();
        _particles?.Clear();
    }

    private void HandleCanvasUpdate(float dt)
    {
        if (Context.IsEnded)
            return;

        if (Input.WasPressed(MinigameKey.Cancel))
        {
            Context.Cancel();
            return;
        }

        if (Context.IsPaused)
            return;

        _particles?.Update(dt);
        OnSceneUpdate(dt);
        _stateMachine?.Update(dt);

        if (UseFixedTimestep)
        {
            _fixedAccum += dt;
            var step = MathF.Max(1f / 240f, FixedStepSeconds);
            var maxSteps = 5;
            while (_fixedAccum >= step && maxSteps > 0)
            {
                _fixedAccum -= step;
                maxSteps--;
                OnSceneFixedUpdate(step);
                _stateMachine?.FixedUpdate(step);
            }
        }
    }

    private void HandleCanvasDraw(MinigameDrawContext draw)
    {
        OnSceneDraw(draw);
        _stateMachine?.Draw(draw);
        _particles?.Draw(draw);
    }

    private void HandleFocusLost()
    {
        if (AutoPauseOnFocusLoss && Context.Prototype.AllowPause && !Context.IsPaused && !Context.IsEnded)
            Context.TogglePause();
    }

    protected virtual void OnSceneStart()
    {
    }

    protected virtual void OnSceneUpdate(float dt)
    {
    }

    protected virtual void OnSceneFixedUpdate(float fixedDt)
    {
    }

    protected virtual void OnSceneDraw(MinigameDrawContext draw)
    {
    }
}

/// <summary>
/// Strongly typed 2D scene view automatically registered for <typeparamref name="TConfig"/>.
/// </summary>
public abstract class ForgeMinigameSceneView<TConfig> : ForgeMinigameSceneView
    where TConfig : ForgeMinigameConfig
{
    public TConfig Config => (TConfig) Context.Config;
}

using Content.Client._Forge.Minigames.UI;
using Content.Shared._Forge.Minigames;
using Robust.Client.UserInterface;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Reflection;

namespace Content.Client._Forge.Minigames;

/// <summary>
/// Client-side network bridge and lifecycle manager for Forge minigame sessions.
/// Works seamlessly in both GUI clients and headless integration tests.
/// </summary>
public sealed partial class ClientForgeMinigameSystem : EntitySystem
{
    [Dependency] private IDynamicTypeFactory _typeFactory = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IReflectionManager _reflection = default!;
    [Dependency] private IUserInterfaceManager _uiManager = default!;
    [Dependency] private SharedAudioSystem _audio = default!;

    private readonly ForgeMinigameClientRegistry _registry = new();

    public ForgeMinigameSessionId? ActiveSessionId { get; private set; }
    public ForgeMinigameClientContext? ActiveContext { get; private set; }
    public ForgeMinigameClientView? ActiveView { get; private set; }
    public ForgeMinigameEndNetworkEvent? LastEndEvent { get; private set; }
    public ForgeMinigameStateSnapshot? LastSnapshot { get; private set; }

    private IForgeMinigameHostWindow? _hostWindow;
    private bool _closingInternally;

    public override void Initialize()
    {
        base.Initialize();

        _registry.Initialize(_reflection);

        SubscribeNetworkEvent<ForgeMinigameStartNetworkEvent>(OnStartNetwork);
        SubscribeNetworkEvent<ForgeMinigameStateNetworkEvent>(OnStateNetwork);
        SubscribeNetworkEvent<ForgeMinigameEndNetworkEvent>(OnEndNetwork);
        SubscribeNetworkEvent<ForgeMinigameCatalogOpenNetworkEvent>(OnCatalogOpenNetwork);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (ActiveContext is not { IsEnded: false } ctx)
            return;

        if (!ctx.IsPaused)
        {
            ctx.ElapsedSeconds += MathF.Min(frameTime, ForgeMinigameCanvas.MaxFrameDelta);
            ActiveView?.OnFrameUpdate(MathF.Min(frameTime, ForgeMinigameCanvas.MaxFrameDelta));
        }

        if (_hostWindow != null && ctx.TimeLimitSeconds > 0f)
        {
            var remaining = MathF.Max(0f, ctx.TimeLimitSeconds - ctx.ElapsedSeconds);
            _hostWindow.SetTimeRemaining(remaining, ctx.TimeLimitSeconds);
        }
    }

    public void SubmitInput(ForgeMinigameSessionId sessionId, ForgeMinigameInput input)
    {
        RaiseNetworkEvent(new ForgeMinigameInputNetworkEvent(sessionId, input));
    }

    public void SubmitProgress(
        ForgeMinigameSessionId sessionId,
        int stageIndex,
        int stageCount,
        float stageQuality,
        ForgeMinigamePayload? payload = null)
    {
        RaiseNetworkEvent(new ForgeMinigameProgressNetworkEvent(sessionId, stageIndex, stageCount, stageQuality, payload));
    }

    public void SubmitFinish(
        ForgeMinigameSessionId sessionId,
        ForgeMinigameOutcome outcome,
        float quality,
        int score,
        float elapsedSeconds,
        ForgeMinigameProof? proof = null)
    {
        RaiseNetworkEvent(new ForgeMinigameFinishNetworkEvent(sessionId, outcome, quality, score, elapsedSeconds, proof));
    }

    public void CancelActive()
    {
        if (ActiveSessionId is { } id && ActiveContext is { IsEnded: false })
            RaiseNetworkEvent(new ForgeMinigameCancelNetworkEvent(id));

        DisposeActive();
    }

    public void RequestPauseToggle()
    {
        if (ActiveSessionId is not { } id || ActiveContext is not { IsEnded: false } ctx || !ctx.Prototype.AllowPause)
            return;

        ctx.IsPaused = !ctx.IsPaused;
        _hostWindow?.SetPaused(ctx.IsPaused);
        ActiveView?.OnPauseChanged(ctx.IsPaused);
        RaiseNetworkEvent(new ForgeMinigamePauseNetworkEvent(id, ctx.IsPaused));
    }

    public void RequestRestart()
    {
        if (ActiveSessionId is not { } id)
            return;

        RaiseNetworkEvent(new ForgeMinigameRestartNetworkEvent(id));
    }

    private void OnStartNetwork(ForgeMinigameStartNetworkEvent ev)
    {
        DisposeActive();

        if (!_proto.TryIndex(ev.PrototypeId, out var prototype))
        {
            Log.Debug($"ClientForgeMinigame: unknown prototype '{ev.PrototypeId}'.");
            return;
        }

        var config = ev.ConfigOverride ?? prototype.Config;
        var ctx = new ForgeMinigameClientContext(this, _audio, ev, prototype, config);

        ActiveSessionId = ev.SessionId;
        ActiveContext = ctx;
        LastEndEvent = null;
        LastSnapshot = ev.InitialSnapshot;

        var uiCtrl = _uiManager.GetUIController<ForgeMinigameUIController>();
        if (!uiCtrl.CanShowUi)
            return;

        var view = _registry.TryCreate(config, _typeFactory);
        if (view == null)
        {
            Log.Debug($"ClientForgeMinigame: no view registered for config '{config.GetType().Name}'.");
            return;
        }

        ActiveView = view;
        ctx.OnHudScore = score => _hostWindow?.SetScore(score);
        ctx.OnHudStatus = status => _hostWindow?.SetStatus(status);
        ctx.OnRequestPauseToggle = RequestPauseToggle;

        view.Attach(ctx);
        if (ev.InitialSnapshot != null)
            view.OnServerSnapshot(ev.InitialSnapshot);

        _hostWindow = uiCtrl.ShowSession(
            ev,
            view,
            OnHostWindowClosed,
            RequestPauseToggle,
            RequestRestart);
    }

    private void OnStateNetwork(ForgeMinigameStateNetworkEvent ev)
    {
        if (ActiveSessionId != ev.SessionId)
            return;

        LastSnapshot = ev.Snapshot;
        ActiveView?.OnServerSnapshot(ev.Snapshot);
    }

    private void OnEndNetwork(ForgeMinigameEndNetworkEvent ev)
    {
        if (ActiveSessionId != ev.SessionId)
            return;

        LastEndEvent = ev;
        if (ActiveContext != null)
            ActiveContext.IsEnded = true;

        ActiveView?.OnEnded(ev);

        if (_hostWindow == null)
        {
            DisposeActive();
            return;
        }

        if (ActiveContext?.Display == ForgeMinigameDisplayMode.CompactOverlay)
        {
            _hostWindow.ShowResult(ev);
            DisposeActive();
        }
        else
        {
            _hostWindow.ShowResult(ev);
        }
    }

    private void OnCatalogOpenNetwork(ForgeMinigameCatalogOpenNetworkEvent ev)
    {
        var uiCtrl = _uiManager.GetUIController<ForgeMinigameUIController>();
        uiCtrl.ShowCatalog(ev, (protoId, spectate) =>
        {
            RaiseNetworkEvent(new ForgeMinigameHostLaunchNetworkEvent(ev.HostNetEntity, protoId, spectate));
        });
    }

    private void OnHostWindowClosed()
    {
        if (_closingInternally)
            return;

        var hadUnfinished = ActiveContext is { IsEnded: false, IsSpectator: false };
        var id = ActiveSessionId;
        DisposeActive(skipWindowClose: true);

        if (hadUnfinished && id is { } sessionId)
            RaiseNetworkEvent(new ForgeMinigameCancelNetworkEvent(sessionId));
    }

    private void DisposeActive(bool skipWindowClose = false)
    {
        _closingInternally = true;
        try
        {
            ActiveView?.OnDispose();
            ActiveView = null;
            ActiveContext = null;
            ActiveSessionId = null;

            if (!skipWindowClose && _hostWindow != null)
            {
                var uiCtrl = _uiManager.GetUIController<ForgeMinigameUIController>();
                uiCtrl.CloseActiveHost();
            }
            _hostWindow = null;
        }
        finally
        {
            _closingInternally = false;
        }
    }
}

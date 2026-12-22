using Content.Server.Administration.Logs;
using Content.Server.Popups;
using Content.Server.Power.Components;
using Content.Shared._Forge.CCVars;
using Content.Shared._Forge.Minigames;
using Content.Shared.ActionBlocker;
using Content.Shared.Database;
using Content.Shared.Gravity;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Reflection;
using Robust.Shared.Timing;

namespace Content.Server._Forge.Minigames;

/// <summary>
/// Central server system managing minigame sessions, modification hooks, DoAfter-grade interrupts,
/// hybrid authority (validated client simulation + server-authoritative instances), and spectator streams.
/// </summary>
public sealed partial class ServerForgeMinigameSystem : EntitySystem
{
    private const int MaxProgressEventsPerSession = 64;
    private const float MinProgressIntervalSeconds = 0.08f;

    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IDynamicTypeFactory _typeFactory = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IReflectionManager _reflection = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly ForgeMinigameServerRegistry _registry = new();
    private readonly Dictionary<ForgeMinigameSessionId, ForgeMinigameSession> _sessionsById = new();
    private readonly Dictionary<ICommonSession, ForgeMinigameSession> _lastRestartableByPlayer = new();
    private readonly List<ForgeMinigameSession> _sessionScratch = new();
    private int _nextSessionId = 1;

    public override void Initialize()
    {
        base.Initialize();

        _registry.Initialize(_reflection, _typeFactory);
        InitializeInterrupts();

        SubscribeNetworkEvent<ForgeMinigameInputNetworkEvent>(OnInputNetwork);
        SubscribeNetworkEvent<ForgeMinigameProgressNetworkEvent>(OnProgressNetwork);
        SubscribeNetworkEvent<ForgeMinigameFinishNetworkEvent>(OnFinishNetwork);
        SubscribeNetworkEvent<ForgeMinigameCancelNetworkEvent>(OnCancelNetwork);
        SubscribeNetworkEvent<ForgeMinigamePauseNetworkEvent>(OnPauseNetwork);
        SubscribeNetworkEvent<ForgeMinigameRestartNetworkEvent>(OnRestartNetwork);
    }

    #region Public API

    public bool HasActiveMinigame(EntityUid user)
    {
        return TryComp<ActiveForgeMinigameComponent>(user, out var active) && active.Session != null;
    }

    public bool TryGetActiveSession(EntityUid user, out ForgeMinigameSession? session)
    {
        if (TryComp<ActiveForgeMinigameComponent>(user, out var active) && active.Session != null)
        {
            session = active.Session;
            return true;
        }

        session = null;
        return false;
    }

    public IEnumerable<ForgeMinigameSession> GetHostSessions(EntityUid host)
    {
        foreach (var session in _sessionsById.Values)
        {
            if (session.Host == host && !session.Settled)
                yield return session;
        }
    }

    /// <summary>
    /// Attempts to start a minigame session for <see cref="ForgeMinigameStartArgs.User"/>.
    /// Runs <see cref="ForgeMinigameModifyEvent"/> hooks, captures initial interrupt state, and dispatches the start packet.
    /// </summary>
    public bool TryStart(ForgeMinigameStartArgs args, out ForgeMinigameSessionId sessionId)
    {
        sessionId = default;

        if (!_cfg.GetCVar(ForgeCCVars.MinigamesEnabled))
            return false;

        if (TerminatingOrDeleted(args.User) || !_players.TryGetSessionByEntity(args.User, out var playerSession))
            return false;

        if (!_proto.TryIndex(args.PrototypeId, out var prototype))
        {
            Log.Debug($"ForgeMinigame: unknown prototype '{args.PrototypeId}'.");
            return false;
        }

        if (TryGetActiveSession(args.User, out var existing) && existing != null)
        {
            if (args.DuplicatePolicy == ForgeMinigameDuplicatePolicy.Reject)
                return false;

            FinishSession(existing, ForgeMinigameOutcome.Cancelled, ForgeMinigameCancelReason.Replaced, 0f, 0);
        }

        var interrupts = (args.InterruptsOverride ?? prototype.Interrupts).Clone();
        var timeLimit = args.TimeLimitOverride ?? prototype.MaxDurationSeconds;
        var modify = new ForgeMinigameModifyEvent(
            prototype.ID,
            prototype.Tags,
            args.User,
            args.Target,
            args.Used,
            args.Host,
            timeLimit,
            interrupts)
        {
            DifficultyMultiplier = MathF.Max(0.25f, args.DifficultyMultiplier),
        };

        RaiseModifyEvent(modify);
        if (modify.Cancelled)
        {
            if (!string.IsNullOrEmpty(modify.CancelPopup))
                _popup.PopupEntity(modify.CancelPopup, args.User, args.User);

            return false;
        }

        var resultEvent = args.ResultEvent ?? new SimpleForgeMinigameResultEvent();
        if (modify.AutoPass)
        {
            var autoId = AllocateSessionId();
            var dispatchTarget = new ResultDispatchTarget(
                autoId,
                prototype.ID,
                args.User,
                args.Target,
                args.Used,
                args.Host,
                args.EventTarget,
                args.Broadcast,
                resultEvent);
            RaiseResultEvents(
                in dispatchTarget,
                ForgeMinigameOutcome.Succeeded,
                ForgeMinigameCancelReason.None,
                MinigameMath.Clamp01(modify.AutoPassQuality),
                0,
                null,
                null,
                out _);
            sessionId = autoId;
            return true;
        }

        var config = args.ConfigOverride ?? prototype.Config;
        var handler = _registry.Resolve(config);
        var effectiveAuthority = prototype.Authority;

        if (!TryComp(args.User, out TransformComponent? userXform))
            return false;

        float? targetDist = null;
        if (args.Target is { } targetUid && TryComp(targetUid, out TransformComponent? targetXform))
        {
            if (userXform.Coordinates.TryDistance(EntityManager, targetXform.Coordinates, out var dist))
                targetDist = dist;
        }

        string? initialHand = null;
        EntityUid? initialHeld = null;
        if (modify.Interrupts.NeedHand)
        {
            if (!TryComp<HandsComponent>(args.User, out var hands) || hands.Count == 0)
                return false;

            initialHand = hands.ActiveHand?.Name;
            initialHeld = _hands.GetActiveItem((args.User, hands));
        }

        var id = AllocateSessionId();
        var session = new ForgeMinigameSession
        {
            Id = id,
            Prototype = prototype,
            Config = config,
            Seed = _random.Next(),
            DifficultyMultiplier = MathF.Max(0.25f, modify.DifficultyMultiplier),
            Authority = effectiveAuthority,
            Display = args.DisplayOverride ?? prototype.Display,
            StartedAt = _timing.CurTime,
            TimeLimitSeconds = modify.TimeLimitSeconds,
            User = args.User,
            PlayerSession = playerSession,
            Target = args.Target,
            Used = args.Used,
            Host = args.Host,
            EventTarget = args.EventTarget,
            Broadcast = args.Broadcast,
            Interrupts = modify.Interrupts,
            InitialUserCoords = userXform.Coordinates,
            InitialTargetDistance = targetDist,
            InitialHand = initialHand,
            InitialHeldItem = initialHeld,
            AllowSpectators = args.AllowSpectators,
            HighScore = args.HighScore,
            InitialPayload = args.InitialPayload,
            ConfigOverride = args.ConfigOverride,
            ResultEvent = resultEvent,
            Handler = handler,
        };

        ForgeMinigameStateSnapshot? initialSnapshot = null;
        if (effectiveAuthority == ForgeMinigameAuthorityMode.ServerAuthoritative)
        {
            session.AuthoritativeInstance = handler.CreateAuthoritativeInstance(session);
            if (session.AuthoritativeInstance == null)
            {
                Log.Debug($"ForgeMinigame: prototype '{prototype.ID}' is ServerAuthoritative but handler '{handler.GetType().Name}' returned null instance.");
                return false;
            }

            initialSnapshot = session.AuthoritativeInstance.GetSnapshot();
        }

        var active = EnsureComp<ActiveForgeMinigameComponent>(args.User);
        active.Session = session;
        _sessionsById[id] = session;
        _lastRestartableByPlayer.Remove(playerSession);

        SendStartEvent(session, session.PlayerSession, false, initialSnapshot);
        sessionId = id;
        return true;
    }

    public bool TryJoinSpectator(ForgeMinigameSessionId sessionId, EntityUid spectator)
    {
        if (!_sessionsById.TryGetValue(sessionId, out var session) || session.Settled || !session.AllowSpectators)
            return false;

        if (session.User == spectator || !_players.TryGetSessionByEntity(spectator, out var specSession))
            return false;

        if (!session.Spectators.Contains(specSession))
            session.Spectators.Add(specSession);

        var snapshot = session.AuthoritativeInstance?.GetSnapshot();
        SendStartEvent(session, specSession, true, snapshot);
        return true;
    }

    public bool CancelSession(EntityUid user, ForgeMinigameCancelReason reason = ForgeMinigameCancelReason.PlayerClosed)
    {
        if (!TryGetActiveSession(user, out var session) || session == null)
            return false;

        FinishSession(session, ForgeMinigameOutcome.Cancelled, reason, 0f, 0);
        return true;
    }

    public bool CancelSession(ForgeMinigameSessionId sessionId, ForgeMinigameCancelReason reason = ForgeMinigameCancelReason.PlayerClosed)
    {
        if (!_sessionsById.TryGetValue(sessionId, out var session) || session.Settled)
            return false;

        FinishSession(session, ForgeMinigameOutcome.Cancelled, reason, 0f, 0);
        return true;
    }

    /// <summary>
    /// Allows server-side callers (or authoritative instances) to emit a stage progress event.
    /// </summary>
    public void EmitProgress(ForgeMinigameSession session, int stageIndex, int stageCount, float stageQuality, ForgeMinigamePayload? payload = null)
    {
        var ev = new ForgeMinigameProgressEvent(
            session.Id,
            session.Prototype.ID,
            session.User,
            session.Target,
            session.Used,
            session.Host,
            stageIndex,
            Math.Max(1, stageCount),
            MinigameMath.Clamp01(stageQuality),
            payload);

        if (session.EventTarget is { } target && !TerminatingOrDeleted(target))
            RaiseLocalEvent(target, ev, session.Broadcast);
        else
            RaiseLocalEvent(session.User, ev, true);
    }

    #endregion

    #region Tick & Lifecycle

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_sessionsById.Count == 0)
            return;

        var now = _timing.CurTime;
        var xformQuery = GetEntityQuery<TransformComponent>();
        var handsQuery = GetEntityQuery<HandsComponent>();

        _sessionScratch.Clear();
        foreach (var session in _sessionsById.Values)
        {
            _sessionScratch.Add(session);
        }

        for (var i = 0; i < _sessionScratch.Count; i++)
        {
            var session = _sessionScratch[i];
            if (session.Settled)
                continue;

            if (CheckInterrupt(session, xformQuery, handsQuery, out var cancelReason))
            {
                FinishSession(session, ForgeMinigameOutcome.Cancelled, cancelReason, 0f, 0);
                continue;
            }

            if (session.IsPaused)
                continue;

            if (session.TimeLimitSeconds > 0f && session.ActiveElapsedSeconds(now) > session.TimeLimitSeconds)
            {
                FinishSession(session, ForgeMinigameOutcome.TimedOut, ForgeMinigameCancelReason.TimedOut, 0f, 0);
                continue;
            }

            if (session.AuthoritativeInstance is { } instance)
            {
                instance.Tick(frameTime, out var dirty);
                if (dirty)
                    BroadcastSnapshot(session, instance.GetSnapshot());

                if (instance.IsFinished)
                {
                    FinishSession(
                        session,
                        instance.Outcome,
                        ForgeMinigameCancelReason.None,
                        instance.Quality,
                        instance.Score,
                        instance.SummaryText);
                }
            }
        }

        _sessionScratch.Clear();
    }

    #endregion

    #region Network Handlers

    private void OnInputNetwork(ForgeMinigameInputNetworkEvent msg, EntitySessionEventArgs args)
    {
        if (!TryGetOwnedSession(msg.SessionId, args.SenderSession, out var session) || session == null)
            return;

        if (session.Authority != ForgeMinigameAuthorityMode.ServerAuthoritative || session.AuthoritativeInstance is not { } instance || session.IsPaused)
            return;

        instance.HandleInput(msg.Input);
        BroadcastSnapshot(session, instance.GetSnapshot());

        if (instance.IsFinished)
        {
            FinishSession(
                session,
                instance.Outcome,
                ForgeMinigameCancelReason.None,
                instance.Quality,
                instance.Score,
                instance.SummaryText);
        }
    }

    private void OnProgressNetwork(ForgeMinigameProgressNetworkEvent msg, EntitySessionEventArgs args)
    {
        if (!TryGetOwnedSession(msg.SessionId, args.SenderSession, out var session) || session == null || session.IsPaused)
            return;

        if (session.Authority != ForgeMinigameAuthorityMode.ClientSimulatedValidated)
            return;

        if (session.ProgressEventsReceived >= MaxProgressEventsPerSession)
            return;

        var now = _timing.CurTime;
        if ((now - session.LastProgressAt).TotalSeconds < MinProgressIntervalSeconds)
            return;

        if (msg.StageIndex < session.LastProgressStage)
            return;

        session.LastProgressStage = msg.StageIndex;
        session.ProgressEventsReceived++;
        session.LastProgressAt = now;

        EmitProgress(session, msg.StageIndex, msg.StageCount, msg.StageQuality, msg.Payload);
    }

    private void OnFinishNetwork(ForgeMinigameFinishNetworkEvent msg, EntitySessionEventArgs args)
    {
        if (!TryGetOwnedSession(msg.SessionId, args.SenderSession, out var session) || session == null)
            return;

        if (session.Authority != ForgeMinigameAuthorityMode.ClientSimulatedValidated)
        {
            LogAntiCheat(session, "Submitted client finish packet for a ServerAuthoritative session.");
            FinishSession(session, ForgeMinigameOutcome.Rejected, ForgeMinigameCancelReason.ValidationFailed, 0f, 0);
            return;
        }

        var now = _timing.CurTime;
        var tol = MathF.Max(0.1f, _cfg.GetCVar(ForgeCCVars.MinigamesValidationToleranceSeconds));
        var activeElapsed = session.ActiveElapsedSeconds(now);

        if (msg.ClaimedOutcome == ForgeMinigameOutcome.Succeeded && activeElapsed + tol < session.Prototype.MinDurationSeconds)
        {
            LogAntiCheat(session, $"Finished too fast ({activeElapsed:0.00}s < {session.Prototype.MinDurationSeconds:0.00}s).");
            FinishSession(session, ForgeMinigameOutcome.Rejected, ForgeMinigameCancelReason.ValidationFailed, 0f, 0);
            return;
        }

        if (session.TimeLimitSeconds > 0f && activeElapsed > session.TimeLimitSeconds + tol)
        {
            FinishSession(session, ForgeMinigameOutcome.TimedOut, ForgeMinigameCancelReason.TimedOut, 0f, 0);
            return;
        }

        var result = session.Handler.ValidateClientFinish(session, msg);
        if (!result.Accepted)
        {
            LogAntiCheat(session, $"Validation rejected: {result.Reason ?? "unknown"}.");
            FinishSession(session, ForgeMinigameOutcome.Rejected, ForgeMinigameCancelReason.ValidationFailed, 0f, 0, result.Reason);
            return;
        }

        FinishSession(
            session,
            result.Outcome,
            ForgeMinigameCancelReason.None,
            result.Quality,
            result.Score,
            result.SummaryText,
            result.Metrics,
            result.ResultPayload);
    }

    private void OnCancelNetwork(ForgeMinigameCancelNetworkEvent msg, EntitySessionEventArgs args)
    {
        _lastRestartableByPlayer.Remove(args.SenderSession);

        if (!TryGetOwnedSession(msg.SessionId, args.SenderSession, out var session) || session == null)
            return;

        FinishSession(session, ForgeMinigameOutcome.Cancelled, ForgeMinigameCancelReason.PlayerClosed, 0f, 0);
    }

    private void OnPauseNetwork(ForgeMinigamePauseNetworkEvent msg, EntitySessionEventArgs args)
    {
        if (!TryGetOwnedSession(msg.SessionId, args.SenderSession, out var session) || session == null)
            return;

        if (!session.Prototype.AllowPause)
            return;

        var now = _timing.CurTime;
        if (msg.Paused && session.PausedAt == null)
        {
            session.PausedAt = now;
        }
        else if (!msg.Paused && session.PausedAt is { } pausedAt)
        {
            session.PausedAccumulated += now - pausedAt;
            session.PausedAt = null;
        }
    }

    private void OnRestartNetwork(ForgeMinigameRestartNetworkEvent msg, EntitySessionEventArgs args)
    {
        if (!TryGetOwnedSession(msg.SessionId, args.SenderSession, out var session) || session == null)
        {
            if (!_lastRestartableByPlayer.TryGetValue(args.SenderSession, out var ended) || ended.Id != msg.SessionId)
                return;

            _lastRestartableByPlayer.Remove(args.SenderSession);
            if (args.SenderSession.AttachedEntity != ended.User || !CanRestartEndedSession(ended))
                return;

            session = ended;
        }

        if (!session.Prototype.AllowRestart)
            return;

        RestartSession(session);
    }

    #endregion

    #region Internal Helpers

    private bool TryGetOwnedSession(ForgeMinigameSessionId id, ICommonSession sender, out ForgeMinigameSession? session)
    {
        if (_sessionsById.TryGetValue(id, out var found) && !found.Settled && found.PlayerSession == sender)
        {
            session = found;
            return true;
        }

        session = null;
        return false;
    }

    private ForgeMinigameSessionId AllocateSessionId()
    {
        return new ForgeMinigameSessionId(_nextSessionId++);
    }

    private void RaiseModifyEvent(ForgeMinigameModifyEvent ev)
    {
        RaiseLocalEvent(ev.User, ev, false);
        if (ev.Cancelled)
            return;

        if (ev.Target is { } target && target != ev.User && !TerminatingOrDeleted(target))
        {
            RaiseLocalEvent(target, ev, false);
            if (ev.Cancelled)
                return;
        }

        if (ev.Used is { } used && used != ev.User && used != ev.Target && !TerminatingOrDeleted(used))
        {
            RaiseLocalEvent(used, ev, false);
            if (ev.Cancelled)
                return;
        }

        if (ev.Host is { } host && host != ev.User && host != ev.Target && host != ev.Used && !TerminatingOrDeleted(host))
            RaiseLocalEvent(host, ev, false);
    }

    private void FinishSession(
        ForgeMinigameSession session,
        ForgeMinigameOutcome outcome,
        ForgeMinigameCancelReason reason,
        float quality,
        int score,
        string? summaryText = null,
        Dictionary<string, float>? metrics = null,
        ForgeMinigamePayload? resultPayload = null)
    {
        if (session.Settled)
            return;

        session.Settled = true;
        _sessionsById.Remove(session.Id);
        _lastRestartableByPlayer.Remove(session.PlayerSession);

        if (!TerminatingOrDeleted(session.User) && TryComp<ActiveForgeMinigameComponent>(session.User, out var active) && active.Session == session)
        {
            active.Session = null;
            RemCompDeferred<ActiveForgeMinigameComponent>(session.User);
        }

        var dispatchTarget = new ResultDispatchTarget(
            session.Id,
            session.Prototype.ID,
            session.User,
            session.Target,
            session.Used,
            session.Host,
            session.EventTarget,
            session.Broadcast,
            session.ResultEvent);

        var isNewHighScore = RaiseResultEvents(
            in dispatchTarget,
            outcome,
            reason,
            quality,
            score,
            metrics,
            resultPayload,
            out var repeat);

        var endMsg = new ForgeMinigameEndNetworkEvent(
            session.Id,
            outcome,
            reason,
            MinigameMath.Clamp01(quality),
            Math.Max(0, score),
            isNewHighScore,
            summaryText);

        RaiseNetworkEvent(endMsg, session.PlayerSession);
        foreach (var spec in session.Spectators)
        {
            RaiseNetworkEvent(endMsg, spec);
        }

        if (repeat && outcome == ForgeMinigameOutcome.Succeeded && !TerminatingOrDeleted(session.User))
        {
            TryStart(BuildRestartArgs(session, Math.Max(session.HighScore, score)), out _);
            return;
        }

        if (session.Prototype.AllowRestart
            && outcome is ForgeMinigameOutcome.Succeeded or ForgeMinigameOutcome.Failed or ForgeMinigameOutcome.TimedOut
            && !TerminatingOrDeleted(session.User))
        {
            _lastRestartableByPlayer[session.PlayerSession] = session;
        }
    }

    private void RestartSession(ForgeMinigameSession session)
    {
        var wasActive = !session.Settled;
        var specs = new List<ICommonSession>(session.Spectators);
        var highScore = session.HighScore;

        session.Settled = true;
        _sessionsById.Remove(session.Id);
        _lastRestartableByPlayer.Remove(session.PlayerSession);

        if (session.Host is { } host && TryComp<ForgeMinigameHostComponent>(host, out var hostComp)
            && hostComp.HighScores.TryGetValue(session.Prototype.ID, out var list) && list.Count > 0)
        {
            highScore = Math.Max(highScore, list[0].Score);
        }

        var restartArgs = BuildRestartArgs(session, highScore);

        if (!TerminatingOrDeleted(session.User)
            && TryComp<ActiveForgeMinigameComponent>(session.User, out var active)
            && active.Session == session)
        {
            active.Session = null;
        }

        if (!TryStart(restartArgs, out var newId) || !_sessionsById.TryGetValue(newId, out var restarted))
        {
            if (!TerminatingOrDeleted(session.User)
                && TryComp<ActiveForgeMinigameComponent>(session.User, out var leftover)
                && leftover.Session == null)
            {
                RemCompDeferred<ActiveForgeMinigameComponent>(session.User);
            }

            if (wasActive)
            {
                var endMsg = new ForgeMinigameEndNetworkEvent(
                    session.Id,
                    ForgeMinigameOutcome.Cancelled,
                    ForgeMinigameCancelReason.CannotInteract,
                    0f,
                    0,
                    false);
                RaiseNetworkEvent(endMsg, session.PlayerSession);
                foreach (var spec in specs)
                {
                    RaiseNetworkEvent(endMsg, spec);
                }
            }

            return;
        }

        foreach (var spec in specs)
        {
            if (spec.AttachedEntity is { } specEnt && !TerminatingOrDeleted(specEnt))
                TryJoinSpectator(restarted.Id, specEnt);
        }
    }

    private bool CanRestartEndedSession(ForgeMinigameSession session)
    {
        if (TerminatingOrDeleted(session.User))
            return false;

        if (session.Used is { } used && TerminatingOrDeleted(used))
            return false;

        if (session.Target is { } target && TerminatingOrDeleted(target))
            return false;

        if (session.Host is { } host)
        {
            if (TerminatingOrDeleted(host))
                return false;

            if (TryComp<ForgeMinigameHostComponent>(host, out var hostComp))
            {
                if (hostComp.RequirePower && TryComp<ApcPowerReceiverComponent>(host, out var power) && !power.Powered)
                    return false;

                if (hostComp.OpenOnActivate && !hostComp.OpenOnUseInHand && !_interaction.InRangeUnobstructed(session.User, host))
                    return false;
            }
        }

        if (session.Interrupts.RequireCanInteract && !_actionBlocker.CanInteract(session.User, session.Target))
            return false;

        return true;
    }

    private static ForgeMinigameStartArgs BuildRestartArgs(ForgeMinigameSession session, int highScore)
    {
        return new ForgeMinigameStartArgs(
            session.User,
            session.Prototype.ID,
            session.ResultEvent,
            session.EventTarget,
            session.Target,
            session.Used,
            session.Host)
        {
            Broadcast = session.Broadcast,
            DisplayOverride = session.Display,
            TimeLimitOverride = session.TimeLimitSeconds,
            InterruptsOverride = session.Interrupts.Clone(),
            ConfigOverride = session.ConfigOverride,
            InitialPayload = session.InitialPayload,
            AllowSpectators = session.AllowSpectators,
            DifficultyMultiplier = session.DifficultyMultiplier,
            HighScore = highScore,
        };
    }

    private readonly record struct ResultDispatchTarget(
        ForgeMinigameSessionId SessionId,
        ProtoId<ForgeMinigamePrototype> PrototypeId,
        EntityUid User,
        EntityUid? Target,
        EntityUid? Used,
        EntityUid? Host,
        EntityUid? EventTarget,
        bool Broadcast,
        ForgeMinigameResultEvent ResultEvent);

    private bool RaiseResultEvents(
        in ResultDispatchTarget target,
        ForgeMinigameOutcome outcome,
        ForgeMinigameCancelReason reason,
        float quality,
        int score,
        Dictionary<string, float>? metrics,
        ForgeMinigamePayload? resultPayload,
        out bool repeat)
    {
        var resultEvent = target.ResultEvent;
        var clampedQuality = MinigameMath.Clamp01(quality);
        var clampedScore = Math.Max(0, score);

        resultEvent.Handled = false;
        resultEvent.Repeat = false;
        resultEvent.SessionId = target.SessionId;
        resultEvent.PrototypeId = target.PrototypeId;
        resultEvent.Outcome = outcome;
        resultEvent.CancelReason = reason;
        resultEvent.Quality = clampedQuality;
        resultEvent.Score = clampedScore;
        resultEvent.User = target.User;
        resultEvent.Target = target.Target;
        resultEvent.Used = target.Used;
        resultEvent.Host = target.Host;
        resultEvent.Metrics = metrics ?? new Dictionary<string, float>();
        resultEvent.ResultPayload = resultPayload;

        if (target.EventTarget is { } evTarget && !TerminatingOrDeleted(evTarget))
            RaiseLocalEvent(evTarget, (object) resultEvent, target.Broadcast);
        else if (target.Broadcast)
            RaiseLocalEvent((object) resultEvent);
        else if (!TerminatingOrDeleted(target.User))
            RaiseLocalEvent(target.User, (object) resultEvent, false);

        repeat = resultEvent.Repeat;

        var isNewHighScore = false;
        if (target.Host is { } hostUid && !TerminatingOrDeleted(hostUid))
        {
            var ended = new ForgeMinigameEndedEvent(
                target.SessionId,
                target.PrototypeId,
                target.User,
                outcome,
                reason,
                clampedQuality,
                clampedScore);
            RaiseLocalEvent(hostUid, ended, false);
            isNewHighScore = ended.IsNewHighScore;
        }

        return isNewHighScore;
    }

    private void SendStartEvent(
        ForgeMinigameSession session,
        ICommonSession recipient,
        bool isSpectator,
        ForgeMinigameStateSnapshot? initialSnapshot)
    {
        var ev = new ForgeMinigameStartNetworkEvent
        {
            SessionId = session.Id,
            PrototypeId = session.Prototype.ID,
            Seed = session.Seed,
            Authority = session.Authority,
            Display = session.Display,
            CaptureKeyboard = session.Prototype.CaptureKeyboard,
            AllowPause = session.Prototype.AllowPause,
            AllowRestart = session.Prototype.AllowRestart,
            TimeLimitSeconds = session.TimeLimitSeconds,
            PreferredSize = session.Prototype.PreferredSize,
            Title = Loc.GetString(session.Prototype.Title),
            Hint = session.Prototype.Hint != null ? Loc.GetString(session.Prototype.Hint) : null,
            DifficultyMultiplier = session.DifficultyMultiplier,
            ConfigOverride = session.ConfigOverride,
            InitialPayload = session.InitialPayload,
            InitialSnapshot = initialSnapshot,
            IsSpectator = isSpectator,
            HighScore = session.HighScore,
        };

        RaiseNetworkEvent(ev, recipient);
    }

    private void BroadcastSnapshot(ForgeMinigameSession session, ForgeMinigameStateSnapshot snapshot)
    {
        var ev = new ForgeMinigameStateNetworkEvent(session.Id, snapshot);
        RaiseNetworkEvent(ev, session.PlayerSession);
        foreach (var spec in session.Spectators)
        {
            RaiseNetworkEvent(ev, spec);
        }
    }

    private void LogAntiCheat(ForgeMinigameSession session, string detail)
    {
        Log.Debug($"ForgeMinigame validation [{session.Prototype.ID}] for {ToPrettyString(session.User)}: {detail}");
        _adminLog.Add(
            LogType.Action,
            LogImpact.Low,
            $"ForgeMinigame rejected for {ToPrettyString(session.User):actor} in {session.Prototype.ID}: {detail}");
    }

    #endregion
}

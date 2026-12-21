using Content.Shared._Forge.Minigames;
using Robust.Client.UserInterface;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;

namespace Content.Client._Forge.Minigames;

/// <summary>
/// Runtime bridge passed to a client minigame view to report progress, send authoritative inputs,
/// submit completion, update HUD readouts, and play local UI audio.
/// </summary>
public sealed class ForgeMinigameClientContext
{
    private readonly ClientForgeMinigameSystem _system;
    private readonly SharedAudioSystem _audio;

    public ForgeMinigameSessionId SessionId { get; }
    public ForgeMinigamePrototype Prototype { get; }
    public ForgeMinigameConfig Config { get; }
    public int Seed { get; }
    public float DifficultyMultiplier { get; }
    public ForgeMinigameAuthorityMode Authority { get; }
    public ForgeMinigameDisplayMode Display { get; }
    public bool IsSpectator { get; }
    public bool CaptureKeyboard { get; }
    public float TimeLimitSeconds { get; }
    public int HighScore { get; }
    public ForgeMinigamePayload? InitialPayload { get; }
    public float ElapsedSeconds { get; internal set; }
    public bool IsPaused { get; internal set; }
    public bool IsEnded { get; internal set; }

    internal Action<int>? OnHudScore;
    internal Action<string>? OnHudStatus;
    internal Action? OnRequestPauseToggle;

    public ForgeMinigameClientContext(
        ClientForgeMinigameSystem system,
        SharedAudioSystem audio,
        ForgeMinigameStartNetworkEvent start,
        ForgeMinigamePrototype prototype,
        ForgeMinigameConfig config)
    {
        _system = system;
        _audio = audio;
        SessionId = start.SessionId;
        Prototype = prototype;
        Config = config;
        Seed = start.Seed;
        DifficultyMultiplier = start.DifficultyMultiplier;
        Authority = start.Authority;
        Display = start.Display;
        IsSpectator = start.IsSpectator;
        CaptureKeyboard = start.CaptureKeyboard;
        TimeLimitSeconds = start.TimeLimitSeconds;
        HighScore = start.HighScore;
        InitialPayload = start.InitialPayload;
    }

    public void Complete(
        ForgeMinigameOutcome outcome,
        float quality,
        int score = 0,
        ForgeMinigameProof? proof = null)
    {
        if (IsSpectator || IsEnded)
            return;

        _system.SubmitFinish(SessionId, outcome, quality, score, ElapsedSeconds, proof);
    }

    public void ReportProgress(int stageIndex, int stageCount, float stageQuality = 1f, ForgeMinigamePayload? payload = null)
    {
        if (IsSpectator || IsEnded)
            return;

        _system.SubmitProgress(SessionId, stageIndex, stageCount, stageQuality, payload);
    }

    public void SendInput(ForgeMinigameInput input)
    {
        if (IsSpectator || IsEnded)
            return;

        _system.SubmitInput(SessionId, input);
    }

    public void Cancel()
    {
        if (IsEnded)
            return;

        _system.CancelActive();
    }

    public void TogglePause()
    {
        if (IsSpectator || IsEnded || !Prototype.AllowPause)
            return;

        OnRequestPauseToggle?.Invoke();
    }

    public void SetHudScore(int score)
    {
        OnHudScore?.Invoke(score);
    }

    public void SetHudStatus(string status)
    {
        OnHudStatus?.Invoke(status);
    }

    public void PlaySound(string path, float volumeDb = -4f)
    {
        _audio.PlayGlobal(new SoundPathSpecifier(path), Filter.Local(), false, AudioParams.Default.WithVolume(volumeDb));
    }

    public void PlaySound(SoundSpecifier specifier)
    {
        _audio.PlayGlobal(specifier, Filter.Local(), false);
    }
}

/// <summary>
/// Base class for all client minigame views (Canvas scenes, Robust UI controls, or hybrids).
/// Concrete subclasses are discovered automatically by <see cref="ForgeMinigameClientRegistry"/>.
/// </summary>
public abstract class ForgeMinigameClientView
{
    public ForgeMinigameClientContext Context { get; private set; } = default!;

    public abstract Control RootControl { get; }

    internal void Attach(ForgeMinigameClientContext context)
    {
        Context = context;
        OnStart(context);
    }

    public virtual void RequestInitialFocus()
    {
    }

    public virtual void OnStart(ForgeMinigameClientContext context)
    {
    }

    public virtual void OnFrameUpdate(float dt)
    {
    }

    public virtual void OnServerSnapshot(ForgeMinigameStateSnapshot snapshot)
    {
    }

    public virtual void OnPauseChanged(bool paused)
    {
    }

    public virtual void OnEnded(ForgeMinigameEndNetworkEvent args)
    {
    }

    public virtual void OnDispose()
    {
    }
}

/// <summary>
/// Strongly typed client view automatically registered for <typeparamref name="TConfig"/>.
/// </summary>
public abstract class ForgeMinigameClientView<TConfig> : ForgeMinigameClientView
    where TConfig : ForgeMinigameConfig
{
    public TConfig Config => (TConfig) Context.Config;
}

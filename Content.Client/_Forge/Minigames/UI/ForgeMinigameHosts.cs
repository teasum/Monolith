using System.Numerics;
using Content.Shared._Forge.Minigames;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._Forge.Minigames.UI;

public interface IForgeMinigameHostWindow
{
    Control RootControl { get; }
    void AttachContent(Control content);
    void SetScore(int score);
    void SetStatus(string status);
    void SetTimeRemaining(float remainingSeconds, float totalSeconds);
    void SetPaused(bool paused);
    void ShowResult(ForgeMinigameEndNetworkEvent args);
    void CloseHost();
}

/// <summary>
/// Compact floating widget docked above the bottom hotbar for action-bound QTEs and bandaging.
/// Keeps the character and surroundings visible while playing.
/// </summary>
public sealed class CompactOverlayHost : PanelContainer, IForgeMinigameHostWindow
{
    private readonly Label _titleLabel;
    private readonly Label _statusLabel;
    private readonly ProgressBar _timerBar;
    private readonly BoxContainer _contentSlot;
    private readonly Action _onClose;
    private bool _closed;

    public Control RootControl => this;

    public CompactOverlayHost(
        string title,
        string? hint,
        Vector2 preferredSize,
        Action onClose)
    {
        _onClose = onClose;

        PanelOverride = new StyleBoxFlat
        {
            BackgroundColor = Color.FromHex("#141923E6"),
            BorderColor = Color.FromHex("#4B607F"),
            BorderThickness = new Thickness(1),
            ContentMarginLeftOverride = 8,
            ContentMarginRightOverride = 8,
            ContentMarginTopOverride = 6,
            ContentMarginBottomOverride = 6,
        };

        var width = Math.Clamp(preferredSize.X, 280f, 520f);
        var height = Math.Clamp(preferredSize.Y, 120f, 340f);
        MinSize = new Vector2(width, height);
        MaxSize = new Vector2(width + 40f, height + 60f);

        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
        };

        var header = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 6,
        };

        _titleLabel = new Label
        {
            Text = title,
            HorizontalExpand = true,
            StyleClasses = { "LabelKeyText" },
        };
        header.AddChild(_titleLabel);

        _statusLabel = new Label
        {
            Text = hint ?? string.Empty,
            FontColorOverride = Color.FromHex("#B5C3D8"),
        };
        header.AddChild(_statusLabel);

        var closeBtn = new Button
        {
            Text = "×",
            MinSize = new Vector2(24f, 22f),
        };
        closeBtn.OnPressed += _ => CloseHost();
        header.AddChild(closeBtn);
        root.AddChild(header);

        _timerBar = new ProgressBar
        {
            MinValue = 0f,
            MaxValue = 1f,
            Value = 1f,
            MinHeight = 6f,
            Visible = false,
        };
        root.AddChild(_timerBar);

        _contentSlot = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalExpand = true,
        };
        root.AddChild(_contentSlot);

        AddChild(root);
    }

    public void AttachContent(Control content)
    {
        _contentSlot.RemoveAllChildren();
        _contentSlot.AddChild(content);
    }

    public void SetScore(int score)
    {
        _statusLabel.Text = Loc.GetString("forge-minigame-hud-score", ("score", score));
    }

    public void SetStatus(string status)
    {
        _statusLabel.Text = status;
    }

    public void SetTimeRemaining(float remainingSeconds, float totalSeconds)
    {
        if (totalSeconds <= 0f)
        {
            _timerBar.Visible = false;
            return;
        }

        _timerBar.Visible = true;
        _timerBar.Value = MinigameMath.Clamp01(remainingSeconds / totalSeconds);
    }

    public void SetPaused(bool paused)
    {
        _statusLabel.Text = paused ? Loc.GetString("forge-minigame-paused") : string.Empty;
    }

    public void ShowResult(ForgeMinigameEndNetworkEvent args)
    {
        _statusLabel.Text = args.Outcome switch
        {
            ForgeMinigameOutcome.Succeeded => Loc.GetString("forge-minigame-result-succeeded", ("quality", (int) MathF.Round(args.Quality * 100f))),
            ForgeMinigameOutcome.TimedOut => Loc.GetString("forge-minigame-result-timeout"),
            ForgeMinigameOutcome.Cancelled => Loc.GetString("forge-minigame-result-cancelled"),
            ForgeMinigameOutcome.Rejected => Loc.GetString("forge-minigame-result-rejected"),
            _ => Loc.GetString("forge-minigame-result-failed"),
        };
    }

    public void CloseHost()
    {
        if (_closed)
            return;

        _closed = true;
        Orphan();
        _onClose();
    }
}

/// <summary>
/// Full window host used for both <see cref="ForgeMinigameDisplayMode.ActionWindow"/> and
/// <see cref="ForgeMinigameDisplayMode.StandaloneWindow"/>.
/// </summary>
public sealed class ForgeMinigameWindowHost : DefaultWindow, IForgeMinigameHostWindow
{
    private readonly Label _scoreLabel;
    private readonly Label _highScoreLabel;
    private readonly Label _statusLabel;
    private readonly ProgressBar _timerBar;
    private readonly BoxContainer _contentSlot;
    private readonly Button _pauseButton;
    private readonly Button _restartButton;
    private readonly PanelContainer _overlayBanner;
    private readonly Label _overlayLabel;
    private readonly Button _overlayRestartBtn;
    private readonly Button _overlayCloseBtn;
    private readonly Action _onClose;
    private readonly Action _onPauseToggle;
    private readonly Action _onRestart;
    private readonly bool _allowRestart;
    private readonly bool _isSpectator;
    private bool _suppressCloseCallback;

    public Control RootControl => this;

    public ForgeMinigameWindowHost(
        ForgeMinigameStartNetworkEvent start,
        Action onClose,
        Action onPauseToggle,
        Action onRestart)
    {
        _onClose = onClose;
        _onPauseToggle = onPauseToggle;
        _onRestart = onRestart;
        _allowRestart = start.AllowRestart && !start.IsSpectator;
        _isSpectator = start.IsSpectator;

        Title = start.IsSpectator
            ? Loc.GetString("forge-minigame-window-title-spectator", ("title", start.Title))
            : start.Title;

        var width = Math.Clamp(start.PreferredSize.X, 320f, 960f);
        var height = Math.Clamp(start.PreferredSize.Y + 96f, 240f, 720f);
        MinSize = new Vector2(width, height);
        SetSize = new Vector2(width, height);

        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            HorizontalExpand = true,
            VerticalExpand = true,
        };

        var header = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 8,
        };

        _scoreLabel = new Label
        {
            Text = Loc.GetString("forge-minigame-hud-score", ("score", 0)),
            Visible = start.Display == ForgeMinigameDisplayMode.StandaloneWindow,
        };
        header.AddChild(_scoreLabel);

        _highScoreLabel = new Label
        {
            Text = Loc.GetString("forge-minigame-hud-highscore", ("score", start.HighScore)),
            FontColorOverride = Color.FromHex("#F5C451"),
            Visible = start.Display == ForgeMinigameDisplayMode.StandaloneWindow && start.HighScore > 0,
        };
        header.AddChild(_highScoreLabel);

        _statusLabel = new Label
        {
            Text = start.Hint ?? string.Empty,
            HorizontalExpand = true,
            FontColorOverride = Color.FromHex("#B5C3D8"),
        };
        header.AddChild(_statusLabel);

        _pauseButton = new Button
        {
            Text = Loc.GetString("forge-minigame-btn-pause"),
            Visible = start.AllowPause && !start.IsSpectator,
        };
        _pauseButton.OnPressed += _ => _onPauseToggle();
        header.AddChild(_pauseButton);

        _restartButton = new Button
        {
            Text = Loc.GetString("forge-minigame-btn-restart"),
            Visible = _allowRestart,
        };
        _restartButton.OnPressed += _ => _onRestart();
        header.AddChild(_restartButton);

        root.AddChild(header);

        _timerBar = new ProgressBar
        {
            MinValue = 0f,
            MaxValue = 1f,
            Value = 1f,
            MinHeight = 8f,
            Visible = start.TimeLimitSeconds > 0f,
        };
        root.AddChild(_timerBar);

        var bodyStack = new LayoutContainer
        {
            HorizontalExpand = true,
            VerticalExpand = true,
        };

        _contentSlot = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalExpand = true,
        };
        LayoutContainer.SetAnchorPreset(_contentSlot, LayoutContainer.LayoutPreset.Wide);
        bodyStack.AddChild(_contentSlot);

        _overlayBanner = new PanelContainer
        {
            Visible = false,
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = Color.FromHex("#0F131BD8"),
                BorderColor = Color.FromHex("#5B7399"),
                BorderThickness = new Thickness(1),
                ContentMarginLeftOverride = 14,
                ContentMarginRightOverride = 14,
                ContentMarginTopOverride = 10,
                ContentMarginBottomOverride = 10,
            },
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
        };
        var overlayBox = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 8,
            HorizontalAlignment = HAlignment.Center,
        };
        _overlayLabel = new Label
        {
            HorizontalAlignment = HAlignment.Center,
            Align = Label.AlignMode.Center,
        };
        overlayBox.AddChild(_overlayLabel);

        var overlayButtons = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 8,
            HorizontalAlignment = HAlignment.Center,
        };
        _overlayRestartBtn = new Button
        {
            Text = Loc.GetString("forge-minigame-btn-restart"),
            Visible = false,
        };
        _overlayRestartBtn.OnPressed += _ => _onRestart();
        overlayButtons.AddChild(_overlayRestartBtn);

        _overlayCloseBtn = new Button
        {
            Text = Loc.GetString("forge-minigame-btn-close"),
        };
        _overlayCloseBtn.OnPressed += _ => CloseHost();
        overlayButtons.AddChild(_overlayCloseBtn);

        overlayBox.AddChild(overlayButtons);
        _overlayBanner.AddChild(overlayBox);
        LayoutContainer.SetAnchorPreset(_overlayBanner, LayoutContainer.LayoutPreset.Center);
        bodyStack.AddChild(_overlayBanner);

        root.AddChild(bodyStack);
        Contents.AddChild(root);

        OnClose += HandleWindowClosed;
    }

    public void AttachContent(Control content)
    {
        _contentSlot.RemoveAllChildren();
        _contentSlot.AddChild(content);
    }

    public void SetScore(int score)
    {
        _scoreLabel.Text = Loc.GetString("forge-minigame-hud-score", ("score", score));
    }

    public void SetStatus(string status)
    {
        _statusLabel.Text = status;
    }

    public void SetTimeRemaining(float remainingSeconds, float totalSeconds)
    {
        if (totalSeconds <= 0f)
        {
            _timerBar.Visible = false;
            return;
        }

        _timerBar.Visible = true;
        _timerBar.Value = MinigameMath.Clamp01(remainingSeconds / totalSeconds);
    }

    public void SetPaused(bool paused)
    {
        _pauseButton.Text = Loc.GetString(paused ? "forge-minigame-btn-resume" : "forge-minigame-btn-pause");
        _overlayBanner.Visible = paused;
        _overlayLabel.Text = Loc.GetString("forge-minigame-paused");
        _overlayRestartBtn.Visible = paused && _allowRestart;
        _overlayCloseBtn.Visible = paused;
    }

    public void ShowResult(ForgeMinigameEndNetworkEvent args)
    {
        var headline = args.Outcome switch
        {
            ForgeMinigameOutcome.Succeeded => Loc.GetString("forge-minigame-result-succeeded", ("quality", (int) MathF.Round(args.Quality * 100f))),
            ForgeMinigameOutcome.TimedOut => Loc.GetString("forge-minigame-result-timeout"),
            ForgeMinigameOutcome.Cancelled => Loc.GetString("forge-minigame-result-cancelled"),
            ForgeMinigameOutcome.Rejected => Loc.GetString("forge-minigame-result-rejected"),
            _ => Loc.GetString("forge-minigame-result-failed"),
        };

        if (args.Score > 0)
            headline += $"\n{Loc.GetString("forge-minigame-hud-score", ("score", args.Score))}";
        if (args.IsNewHighScore)
            headline += $"\n{Loc.GetString("forge-minigame-new-highscore")}";
        if (!string.IsNullOrWhiteSpace(args.SummaryText))
            headline += $"\n{args.SummaryText}";

        _overlayLabel.Text = headline;
        _overlayRestartBtn.Visible = _allowRestart && !_isSpectator;
        _overlayCloseBtn.Visible = true;
        _overlayBanner.Visible = true;
        _pauseButton.Disabled = true;
    }

    public void CloseHost()
    {
        if (Disposed)
            return;

        _suppressCloseCallback = true;
        Close();
        _onClose();
    }

    private void HandleWindowClosed()
    {
        if (_suppressCloseCallback)
            return;

        _suppressCloseCallback = true;
        _onClose();
    }
}

/// <summary>
/// Game catalog picker window shown when a multi-game <see cref="ForgeMinigameHostComponent"/> is activated.
/// </summary>
public sealed class ForgeMinigameCatalogWindow : DefaultWindow
{
    public ForgeMinigameCatalogWindow(
        ForgeMinigameCatalogOpenNetworkEvent catalog,
        Action<string, bool> onSelect)
    {
        Title = catalog.Title;
        MinSize = new Vector2(360f, 240f);

        var list = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
        };

        foreach (var entry in catalog.Games)
        {
            var row = new PanelContainer
            {
                PanelOverride = new StyleBoxFlat
                {
                    BackgroundColor = Color.FromHex("#1A202C"),
                    BorderColor = Color.FromHex("#3A485E"),
                    BorderThickness = new Thickness(1),
                    ContentMarginLeftOverride = 8,
                    ContentMarginRightOverride = 8,
                    ContentMarginTopOverride = 6,
                    ContentMarginBottomOverride = 6,
                },
            };

            var rowBox = new BoxContainer
            {
                Orientation = BoxContainer.LayoutOrientation.Horizontal,
                SeparationOverride = 8,
            };

            var info = new BoxContainer
            {
                Orientation = BoxContainer.LayoutOrientation.Vertical,
                HorizontalExpand = true,
            };
            info.AddChild(new Label { Text = entry.Title });
            if (entry.BestScore > 0)
            {
                info.AddChild(new Label
                {
                    Text = Loc.GetString(
                        "forge-minigame-catalog-best",
                        ("score", entry.BestScore),
                        ("player", entry.BestPlayer ?? "?")),
                    FontColorOverride = Color.FromHex("#F5C451"),
                });
            }
            rowBox.AddChild(info);

            if (entry.CanSpectate)
            {
                var specBtn = new Button { Text = Loc.GetString("forge-minigame-btn-spectate") };
                specBtn.OnPressed += _ =>
                {
                    onSelect(entry.PrototypeId, true);
                    Close();
                };
                rowBox.AddChild(specBtn);
            }

            var playBtn = new Button { Text = Loc.GetString("forge-minigame-btn-play") };
            playBtn.OnPressed += _ =>
            {
                onSelect(entry.PrototypeId, false);
                Close();
            };
            rowBox.AddChild(playBtn);

            row.AddChild(rowBox);
            list.AddChild(row);
        }

        Contents.AddChild(new ScrollContainer
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            Children = { list },
        });
    }
}

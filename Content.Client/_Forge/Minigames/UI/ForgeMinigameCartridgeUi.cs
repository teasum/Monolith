using Content.Client.UserInterface.Fragments;
using Content.Shared._Forge.Minigames;
using Content.Shared.CartridgeLoader;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Forge.Minigames;

/// <summary>
/// PDA program fragment launching a Forge minigame cartridge in its own standalone window.
/// Follows the same launcher pattern as <c>AuctionCartridgeUi</c>.
/// </summary>
public sealed partial class ForgeMinigameCartridgeUi : UIFragment
{
    private ForgeMinigameCartridgePanel? _panel;
    private BoundUserInterface? _bui;

    public override Control GetUIFragmentRoot()
    {
        if (_panel == null || _panel.Disposed)
            _panel = new ForgeMinigameCartridgePanel(LaunchGame);

        return _panel;
    }

    public override void Setup(BoundUserInterface userInterface, EntityUid? fragmentOwner)
    {
        _bui = userInterface;
    }

    public override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is ForgeMinigameCartridgeUiState uiState)
            _panel?.Update(uiState);
    }

    private void LaunchGame()
    {
        _bui?.SendMessage(new CartridgeUiMessage(new ForgeMinigameCartridgeLaunchEvent()));
    }
}

public sealed class ForgeMinigameCartridgePanel : BoxContainer
{
    private readonly Label _titleLabel;
    private readonly Label _scoreLabel;
    private readonly Button _launchButton;

    public ForgeMinigameCartridgePanel(Action onLaunch)
    {
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;
        VerticalExpand = true;
        SeparationOverride = 8;
        Margin = new Thickness(16, 24, 16, 16);

        _titleLabel = new Label
        {
            Text = Loc.GetString("forge-minigame-default-title"),
            HorizontalAlignment = HAlignment.Center,
            StyleClasses = { "LabelHeading" },
        };
        AddChild(_titleLabel);

        _scoreLabel = new Label
        {
            Text = string.Empty,
            HorizontalAlignment = HAlignment.Center,
            FontColorOverride = Color.FromHex("#F5C451"),
        };
        AddChild(_scoreLabel);

        _launchButton = new Button
        {
            Text = Loc.GetString("forge-minigame-btn-play"),
            HorizontalAlignment = HAlignment.Center,
            MinWidth = 160f,
        };
        _launchButton.OnPressed += _ => onLaunch();
        AddChild(_launchButton);
    }

    public void Update(ForgeMinigameCartridgeUiState state)
    {
        _titleLabel.Text = state.Title;
        _scoreLabel.Text = state.HighScore > 0
            ? Loc.GetString("forge-minigame-hud-highscore", ("score", state.HighScore))
            : string.Empty;
    }
}

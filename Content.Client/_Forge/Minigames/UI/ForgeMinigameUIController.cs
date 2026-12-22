using Content.Client.Gameplay;
using Content.Shared._Forge.Minigames;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.Controllers;

namespace Content.Client._Forge.Minigames.UI;

/// <summary>
/// Manages active minigame UI host windows (CompactOverlay, ActionWindow, StandaloneWindow) and the multi-game catalog picker.
/// Safely no-ops in headless test environments where <c>UIManager.ActiveScreen</c> is null.
/// </summary>
public sealed class ForgeMinigameUIController : UIController, IOnStateExited<GameplayState>
{
    private IForgeMinigameHostWindow? _activeHost;
    private ForgeMinigameCatalogWindow? _catalogWindow;

    public bool CanShowUi => UIManager.ActiveScreen != null;

    public IForgeMinigameHostWindow? ShowSession(
        ForgeMinigameStartNetworkEvent start,
        ForgeMinigameClientView view,
        Action onClose,
        Action onPauseToggle,
        Action onRestart)
    {
        CloseActiveHost();
        if (!CanShowUi)
            return null;

        IForgeMinigameHostWindow? host = null;
        Action handleUserClosed = () =>
        {
            if (_activeHost == host)
                _activeHost = null;

            onClose();
        };

        if (start.Display == ForgeMinigameDisplayMode.CompactOverlay)
        {
            var overlay = new CompactOverlayHost(start.Title, start.Hint, start.PreferredSize, handleUserClosed);
            overlay.AttachContent(view.RootControl);
            UIManager.WindowRoot.AddChild(overlay);
            LayoutContainer.SetAnchorPreset(overlay, LayoutContainer.LayoutPreset.CenterBottom);
            LayoutContainer.SetGrowHorizontal(overlay, LayoutContainer.GrowDirection.Both);
            LayoutContainer.SetGrowVertical(overlay, LayoutContainer.GrowDirection.Begin);
            LayoutContainer.SetMarginBottom(overlay, -108f);
            host = overlay;
        }
        else
        {
            var window = new ForgeMinigameWindowHost(start, handleUserClosed, onPauseToggle, onRestart);
            window.AttachContent(view.RootControl);
            window.OpenCentered();
            host = window;
        }

        _activeHost = host;
        return host;
    }

    public void ShowCatalog(ForgeMinigameCatalogOpenNetworkEvent catalog, Action<string, bool> onSelect)
    {
        CloseCatalog();
        if (!CanShowUi)
            return;

        _catalogWindow = new ForgeMinigameCatalogWindow(catalog, onSelect);
        _catalogWindow.OnClose += () =>
        {
            _catalogWindow = null;
        };
        _catalogWindow.OpenCentered();
    }

    public void CloseActiveHost()
    {
        var host = _activeHost;
        _activeHost = null;
        host?.CloseHost();
    }

    public void CloseCatalog()
    {
        var catalog = _catalogWindow;
        _catalogWindow = null;
        if (catalog is { Disposed: false })
        {
            catalog.Close();
        }
    }

    public void OnStateExited(GameplayState state)
    {
        CloseActiveHost();
        CloseCatalog();
    }
}

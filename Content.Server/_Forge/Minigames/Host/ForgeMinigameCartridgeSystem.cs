using Content.Server.CartridgeLoader;
using Content.Shared._Forge.Minigames;
using Content.Shared.CartridgeLoader;
using Robust.Shared.Prototypes;

namespace Content.Server._Forge.Minigames.Host;

/// <summary>
/// Launches Forge minigames installed as PDA cartridges.
/// </summary>
public sealed partial class ForgeMinigameCartridgeSystem : EntitySystem
{
    [Dependency] private CartridgeLoaderSystem _cartridgeLoader = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ServerForgeMinigameSystem _minigames = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ForgeMinigameCartridgeComponent, CartridgeUiReadyEvent>(OnUiReady);
        SubscribeLocalEvent<ForgeMinigameCartridgeComponent, CartridgeMessageEvent>(OnMessage);
    }

    private void OnUiReady(Entity<ForgeMinigameCartridgeComponent> ent, ref CartridgeUiReadyEvent args)
    {
        var title = _proto.TryIndex(ent.Comp.Minigame, out var proto)
            ? Loc.GetString(proto.Title)
            : ent.Comp.Minigame.Id;

        var running = TryComp<ForgeMinigameHostComponent>(ent, out _) && HasActiveHostSession(ent.Owner);
        var best = 0;
        if (TryComp<ForgeMinigameHostComponent>(ent, out var host)
            && host.HighScores.TryGetValue(ent.Comp.Minigame, out var scores)
            && scores.Count > 0)
        {
            best = scores[0].Score;
        }

        _cartridgeLoader.UpdateCartridgeUiState(args.Loader, new ForgeMinigameCartridgeUiState(title, best, running));
    }

    private void OnMessage(Entity<ForgeMinigameCartridgeComponent> ent, ref CartridgeMessageEvent args)
    {
        if (args is not ForgeMinigameCartridgeLaunchEvent)
            return;

        var loader = GetEntity(args.LoaderUid);
        var startArgs = new ForgeMinigameStartArgs(
            args.Actor,
            ent.Comp.Minigame,
            eventTarget: ent.Owner,
            used: loader,
            host: ent.Owner)
        {
            DisplayOverride = ForgeMinigameDisplayMode.StandaloneWindow,
            InterruptsOverride = ForgeMinigameInterruptRules.DefaultStandalone(),
        };

        _minigames.TryStart(startArgs, out _);
    }

    private bool HasActiveHostSession(EntityUid hostUid)
    {
        foreach (var _ in _minigames.GetHostSessions(hostUid))
        {
            return true;
        }

        return false;
    }
}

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
        SubscribeLocalEvent<ForgeMinigameCartridgeComponent, ForgeMinigameEndedEvent>(OnMinigameEnded, after: [typeof(ForgeMinigameHostSystem)]);
    }

    private void OnUiReady(Entity<ForgeMinigameCartridgeComponent> ent, ref CartridgeUiReadyEvent args)
    {
        UpdateUiState(ent, args.Loader);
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
            HighScore = GetBestScore(ent.Owner, ent.Comp.Minigame),
        };

        _minigames.TryStart(startArgs, out _);
    }

    private void OnMinigameEnded(EntityUid uid, ForgeMinigameCartridgeComponent comp, ForgeMinigameEndedEvent args)
    {
        var parent = Transform(uid).ParentUid;
        if (parent.IsValid() && TryComp<CartridgeLoaderComponent>(parent, out var loader) && loader.ActiveProgram == uid)
            UpdateUiState((uid, comp), parent, loader);
    }

    private void UpdateUiState(Entity<ForgeMinigameCartridgeComponent> ent, EntityUid loaderUid, CartridgeLoaderComponent? loader = null)
    {
        var title = _proto.TryIndex(ent.Comp.Minigame, out var proto)
            ? Loc.GetString(proto.Title)
            : ent.Comp.Minigame.Id;

        var best = GetBestScore(ent.Owner, ent.Comp.Minigame);
        _cartridgeLoader.UpdateCartridgeUiState(loaderUid, new ForgeMinigameCartridgeUiState(title, best), loader: loader);
    }

    private int GetBestScore(EntityUid hostUid, string minigameId)
    {
        if (TryComp<ForgeMinigameHostComponent>(hostUid, out var host)
            && host.HighScores.TryGetValue(minigameId, out var scores)
            && scores.Count > 0)
        {
            return scores[0].Score;
        }

        return 0;
    }
}

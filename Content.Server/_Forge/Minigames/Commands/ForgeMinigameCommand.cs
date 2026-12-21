using System.Linq;
using Content.Server.Administration;
using Content.Shared._Forge.Minigames;
using Content.Shared.Administration;
using Robust.Server.Player;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;

namespace Content.Server._Forge.Minigames.Commands;

[AdminCommand(AdminFlags.Debug)]
public sealed partial class ForgeMinigameCommand : IConsoleCommand
{
    [Dependency] private IEntitySystemManager _systems = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    public string Command => "forgeminigame";
    public string Description => Loc.GetString("forge-minigame-cmd-desc");
    public string Help => Loc.GetString("forge-minigame-cmd-help");

    public void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length is < 1 or > 2)
        {
            shell.WriteError(Help);
            return;
        }

        var protoId = args[0];
        if (!_proto.HasIndex<ForgeMinigamePrototype>(protoId))
        {
            shell.WriteError(Loc.GetString("forge-minigame-cmd-unknown", ("id", protoId)));
            return;
        }

        EntityUid? targetEntity;
        if (args.Length == 2)
        {
            if (!_players.TryGetSessionByUsername(args[1], out var session) || session.AttachedEntity is not { } attached)
            {
                shell.WriteError(Loc.GetString("forge-minigame-cmd-player-not-found", ("player", args[1])));
                return;
            }
            targetEntity = attached;
        }
        else
        {
            targetEntity = shell.Player?.AttachedEntity;
        }

        if (targetEntity is not { } user)
        {
            shell.WriteError(Loc.GetString("forge-minigame-cmd-no-entity"));
            return;
        }

        var minigames = _systems.GetEntitySystem<ServerForgeMinigameSystem>();
        var startArgs = new ForgeMinigameStartArgs(user, protoId)
        {
            InterruptsOverride = ForgeMinigameInterruptRules.DefaultStandalone(),
        };

        if (minigames.TryStart(startArgs, out var id))
            shell.WriteLine(Loc.GetString("forge-minigame-cmd-started", ("id", protoId), ("session", id.ToString())));
        else
            shell.WriteError(Loc.GetString("forge-minigame-cmd-failed", ("id", protoId)));
    }

    public CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        if (args.Length == 1)
        {
            var options = _proto.EnumeratePrototypes<ForgeMinigamePrototype>()
                .Select(p => new CompletionOption(p.ID, Loc.GetString(p.Title)))
                .OrderBy(o => o.Value);
            return CompletionResult.FromOptions(options);
        }

        if (args.Length == 2)
        {
            var players = _players.Sessions.Select(s => s.Name).OrderBy(n => n);
            return CompletionResult.FromOptions(players);
        }

        return CompletionResult.Empty;
    }
}

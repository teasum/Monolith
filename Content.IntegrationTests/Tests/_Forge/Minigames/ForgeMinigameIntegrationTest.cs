#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.Client._Forge.Minigames;
using Content.IntegrationTests.Pair;
using Content.Server._Forge.Minigames;
using Content.Server._Forge.Minigames.Host;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared._Forge.Minigames;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Power;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Forge.Minigames;

public sealed class TestMinigameResultEvent : ForgeMinigameResultEvent;

/// <summary>
/// Test-only probe system discovered during server initialization before EventBus subscriptions lock.
/// Captures minigame results, progress events, and optionally auto-passes medical minigames.
/// </summary>
public sealed class ForgeMinigameTestProbeSystem : EntitySystem
{
    public TestMinigameResultEvent? LastResult;
    public ForgeMinigameProgressEvent? LastProgress;
    public bool AutoPassMedical;
    public float AutoPassQuality = 0.92f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TestMinigameResultEvent>(OnResult);
        SubscribeLocalEvent<ForgeMinigameProgressEvent>(OnProgress);
        SubscribeLocalEvent<DamageableComponent, ForgeMinigameModifyEvent>(OnModify);
    }

    public void Reset()
    {
        LastResult = null;
        LastProgress = null;
        AutoPassMedical = false;
        AutoPassQuality = 0.92f;
    }

    private void OnResult(TestMinigameResultEvent args)
    {
        LastResult = args;
    }

    private void OnProgress(ForgeMinigameProgressEvent args)
    {
        LastProgress = args;
    }

    private void OnModify(EntityUid uid, DamageableComponent comp, ForgeMinigameModifyEvent args)
    {
        if (AutoPassMedical && args.Tags.Contains("Medical"))
        {
            args.AutoPass = true;
            args.AutoPassQuality = AutoPassQuality;
        }
    }
}

[TestFixture]
public sealed class ForgeMinigameIntegrationTest
{
    private static readonly ProtoId<DamageTypePrototype> BluntDamageType = "Blunt";

    private static EntityUid SpawnAttachedHuman(TestPair pair, TestMapData map)
    {
        var human = pair.Server.EntMan.SpawnEntity("MobHuman", map.GridCoords);
        pair.Server.PlayerMan.SetAttachedEntity(pair.Player!, human);
        return human;
    }

    [Test]
    public async Task ClientSimulatedAndFallbackHandlerFlow()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();

        var srvMinigames = server.System<ServerForgeMinigameSystem>();
        var cliMinigames = client.System<ClientForgeMinigameSystem>();
        var probe = server.System<ForgeMinigameTestProbeSystem>();
        ForgeMinigameSessionId sessionId = default;
        EntityUid player = default;

        try
        {
            await server.WaitAssertion(() =>
            {
                probe.Reset();
                player = SpawnAttachedHuman(pair, map);

                var customConfig = new CustomMinigameConfig { ViewId = "test_headless_game", MaxScore = 250 };
                var started = srvMinigames.TryStart(new ForgeMinigameStartArgs(player, "ForgeMinigameTimingDemo")
                {
                    Broadcast = true,
                    ResultEvent = new TestMinigameResultEvent(),
                    ConfigOverride = customConfig,
                    TimeLimitOverride = 10f,
                    InterruptsOverride = ForgeMinigameInterruptRules.DefaultStandalone(),
                }, out sessionId);

                Assert.That(started, Is.True);
                Assert.That(srvMinigames.HasActiveMinigame(player), Is.True);
            });

            await pair.RunTicksSync(15);

            await client.WaitAssertion(() =>
            {
                Assert.That(cliMinigames.ActiveSessionId, Is.EqualTo(sessionId));
                cliMinigames.SubmitProgress(sessionId, 0, 3, 1f);
                // Submit a score exceeding MaxScore to verify fallback clamping.
                cliMinigames.SubmitFinish(sessionId, ForgeMinigameOutcome.Succeeded, 0.8f, 9999);
            });

            await pair.RunTicksSync(5);

            await server.WaitAssertion(() =>
            {
                Assert.That(probe.LastProgress, Is.Not.Null);
                Assert.That(probe.LastProgress!.StageIndex, Is.EqualTo(0));
                Assert.That(probe.LastProgress.StageCount, Is.EqualTo(3));

                Assert.That(probe.LastResult, Is.Not.Null);
                Assert.That(probe.LastResult!.Outcome, Is.EqualTo(ForgeMinigameOutcome.Succeeded));
                Assert.That(probe.LastResult.Quality, Is.EqualTo(0.8f).Within(1e-3f));
                Assert.That(probe.LastResult.Score, Is.EqualTo(250));
                Assert.That(srvMinigames.HasActiveMinigame(player), Is.False);
            });
        }
        finally
        {
            await server.WaitPost(() =>
            {
                probe.Reset();
                server.PlayerMan.SetAttachedEntity(pair.Player!, null);
            });
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ServerAuthoritativeSequenceFlow()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();

        var srvMinigames = server.System<ServerForgeMinigameSystem>();
        var cliMinigames = client.System<ClientForgeMinigameSystem>();
        var probe = server.System<ForgeMinigameTestProbeSystem>();
        ForgeMinigameSessionId sessionId = default;
        int[] sequence = Array.Empty<int>();

        try
        {
            await server.WaitAssertion(() =>
            {
                probe.Reset();
                var player = SpawnAttachedHuman(pair, map);

                var started = srvMinigames.TryStart(new ForgeMinigameStartArgs(player, "ForgeMinigameSequenceServerDemo")
                {
                    Broadcast = true,
                    ResultEvent = new TestMinigameResultEvent(),
                    InterruptsOverride = ForgeMinigameInterruptRules.DefaultStandalone(),
                }, out sessionId);

                Assert.That(started, Is.True);
                srvMinigames.TryGetActiveSession(player, out var session);
                var cfg = (SequenceMinigameConfig) session!.Config;
                sequence = SequenceMath.GenerateSequence(session.Seed, cfg, session.DifficultyMultiplier);
            });

            await pair.RunTicksSync(5);

            await client.WaitAssertion(() =>
            {
                Assert.That(cliMinigames.ActiveSessionId, Is.EqualTo(sessionId));
                Assert.That(cliMinigames.LastSnapshot, Is.TypeOf<SequenceStateSnapshot>());
                foreach (var sym in sequence)
                {
                    cliMinigames.SubmitInput(sessionId, new SequenceStepInput(sym));
                }
            });

            await pair.RunTicksSync(5);

            await server.WaitAssertion(() =>
            {
                Assert.That(probe.LastResult, Is.Not.Null);
                Assert.That(probe.LastResult!.Outcome, Is.EqualTo(ForgeMinigameOutcome.Succeeded));
                Assert.That(probe.LastResult.Quality, Is.EqualTo(1f));
            });
        }
        finally
        {
            await server.WaitPost(() =>
            {
                probe.Reset();
                server.PlayerMan.SetAttachedEntity(pair.Player!, null);
            });
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ModifyEventAndAutoPassWork()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var srvMinigames = server.System<ServerForgeMinigameSystem>();
        var probe = server.System<ForgeMinigameTestProbeSystem>();

        try
        {
            await server.WaitAssertion(() =>
            {
                probe.Reset();
                probe.AutoPassMedical = true;
                probe.AutoPassQuality = 0.92f;
                var player = SpawnAttachedHuman(pair, map);

                var started = srvMinigames.TryStart(new ForgeMinigameStartArgs(player, "ForgeMinigameBandage")
                {
                    Broadcast = true,
                    ResultEvent = new TestMinigameResultEvent(),
                }, out _);

                Assert.That(started, Is.True);
                Assert.That(probe.LastResult, Is.Not.Null);
                Assert.That(probe.LastResult!.Outcome, Is.EqualTo(ForgeMinigameOutcome.Succeeded));
                Assert.That(probe.LastResult.Quality, Is.EqualTo(0.92f).Within(1e-3f));
                Assert.That(srvMinigames.HasActiveMinigame(player), Is.False);
            });
        }
        finally
        {
            await server.WaitPost(() =>
            {
                probe.Reset();
                server.PlayerMan.SetAttachedEntity(pair.Player!, null);
            });
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task InterruptsCancelMoveAndDamageAndDropAndTimeout()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var srvMinigames = server.System<ServerForgeMinigameSystem>();
        var xform = server.System<SharedTransformSystem>();
        var damageable = server.System<DamageableSystem>();
        var hands = server.System<SharedHandsSystem>();
        var probe = server.System<ForgeMinigameTestProbeSystem>();

        EntityUid player = default;
        EntityUid item = default;

        try
        {
            await server.WaitAssertion(() =>
            {
                probe.Reset();
                player = SpawnAttachedHuman(pair, map);

                var started = srvMinigames.TryStart(new ForgeMinigameStartArgs(player, "ForgeMinigameTimingDemo")
                {
                    Broadcast = true,
                    ResultEvent = new TestMinigameResultEvent(),
                    InterruptsOverride = new ForgeMinigameInterruptRules { BreakOnMove = true, MovementThreshold = 0.2f, NeedHand = false },
                }, out _);
                Assert.That(started, Is.True);

                xform.SetCoordinates(player, map.GridCoords.Offset(new System.Numerics.Vector2(3f, 0f)));
            });

            await pair.RunTicksSync(3);

            await server.WaitAssertion(() =>
            {
                Assert.That(probe.LastResult, Is.Not.Null);
                Assert.That(probe.LastResult!.Outcome, Is.EqualTo(ForgeMinigameOutcome.Cancelled));
                Assert.That(probe.LastResult.CancelReason, Is.EqualTo(ForgeMinigameCancelReason.Moved));

                probe.LastResult = null;
                var started = srvMinigames.TryStart(new ForgeMinigameStartArgs(player, "ForgeMinigameTimingDemo")
                {
                    Broadcast = true,
                    ResultEvent = new TestMinigameResultEvent(),
                    InterruptsOverride = new ForgeMinigameInterruptRules { BreakOnMove = false, BreakOnDamage = true, DamageThreshold = 1, NeedHand = false },
                }, out _);
                Assert.That(started, Is.True);

                var dmg = new DamageSpecifier(server.ProtoMan.Index(BluntDamageType), FixedPoint2.New(5));
                damageable.TryChangeDamage(player, dmg, interruptsDoAfters: true);
            });

            await pair.RunTicksSync(3);

            await server.WaitAssertion(() =>
            {
                Assert.That(probe.LastResult, Is.Not.Null);
                Assert.That(probe.LastResult!.Outcome, Is.EqualTo(ForgeMinigameOutcome.Cancelled));
                Assert.That(probe.LastResult.CancelReason, Is.EqualTo(ForgeMinigameCancelReason.Damaged));

                probe.LastResult = null;
                item = entMan.SpawnEntity("ForgeTrainingBandage", xform.GetMoverCoordinates(player));
                Assert.That(hands.TryPickupAnyHand(player, item), Is.True);

                var started = srvMinigames.TryStart(new ForgeMinigameStartArgs(player, "ForgeMinigameTimingDemo")
                {
                    Broadcast = true,
                    ResultEvent = new TestMinigameResultEvent(),
                    Used = item,
                    InterruptsOverride = new ForgeMinigameInterruptRules { BreakOnMove = false, NeedHand = true, BreakOnDropItem = true, BreakOnHandChange = false },
                }, out _);
                Assert.That(started, Is.True);

                Assert.That(hands.TryDrop(player, item), Is.True);
            });

            await pair.RunTicksSync(3);

            await server.WaitAssertion(() =>
            {
                Assert.That(probe.LastResult, Is.Not.Null);
                Assert.That(probe.LastResult!.Outcome, Is.EqualTo(ForgeMinigameOutcome.Cancelled));
                Assert.That(probe.LastResult.CancelReason, Is.EqualTo(ForgeMinigameCancelReason.ItemDropped));

                probe.LastResult = null;
                var started = srvMinigames.TryStart(new ForgeMinigameStartArgs(player, "ForgeMinigameTimingDemo")
                {
                    Broadcast = true,
                    ResultEvent = new TestMinigameResultEvent(),
                    TimeLimitOverride = 0.1f,
                    InterruptsOverride = ForgeMinigameInterruptRules.DefaultStandalone(),
                }, out _);
                Assert.That(started, Is.True);
            });

            await pair.RunTicksSync(12);

            await server.WaitAssertion(() =>
            {
                Assert.That(probe.LastResult, Is.Not.Null);
                Assert.That(probe.LastResult!.Outcome, Is.EqualTo(ForgeMinigameOutcome.TimedOut));
            });
        }
        finally
        {
            await server.WaitPost(() =>
            {
                probe.Reset();
                server.PlayerMan.SetAttachedEntity(pair.Player!, null);
            });
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AntiCheatRejectsInvalidFinishSubmissionWithoutWarnings()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var srvMinigames = server.System<ServerForgeMinigameSystem>();
        var cliMinigames = client.System<ClientForgeMinigameSystem>();
        var probe = server.System<ForgeMinigameTestProbeSystem>();

        ForgeMinigameSessionId sessionId = default;

        try
        {
            await server.WaitAssertion(() =>
            {
                probe.Reset();
                var player = SpawnAttachedHuman(pair, map);

                var started = srvMinigames.TryStart(new ForgeMinigameStartArgs(player, "ForgeMinigameSequenceServerDemo")
                {
                    Broadcast = true,
                    ResultEvent = new TestMinigameResultEvent(),
                    InterruptsOverride = ForgeMinigameInterruptRules.DefaultStandalone(),
                }, out sessionId);
                Assert.That(started, Is.True);
            });

            await pair.RunTicksSync(2);

            await client.WaitAssertion(() =>
            {
                // ServerAuthoritative sessions must reject forged client finish submissions.
                cliMinigames.SubmitFinish(sessionId, ForgeMinigameOutcome.Succeeded, 1f, 999);
            });

            await pair.RunTicksSync(3);

            await server.WaitAssertion(() =>
            {
                Assert.That(probe.LastResult, Is.Not.Null);
                Assert.That(probe.LastResult!.Outcome, Is.EqualTo(ForgeMinigameOutcome.Rejected));
            });
        }
        finally
        {
            await server.WaitPost(() =>
            {
                probe.Reset();
                server.PlayerMan.SetAttachedEntity(pair.Player!, null);
            });
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ArcadeHostPowerLossHighScoreAndTrainingBandage()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var srvMinigames = server.System<ServerForgeMinigameSystem>();
        var cliMinigames = client.System<ClientForgeMinigameSystem>();
        var hands = server.System<SharedHandsSystem>();
        var probe = server.System<ForgeMinigameTestProbeSystem>();

        EntityUid player = default;
        EntityUid arcade = default;
        EntityUid bandage = default;
        ForgeMinigameSessionId arcadeSessionId = default;
        var seed = 0;
        AstroDodgeConfig? dodgeCfg = null;

        try
        {
            await server.WaitAssertion(() =>
            {
                probe.Reset();
                player = SpawnAttachedHuman(pair, map);
                arcade = entMan.SpawnEntity("ArcadeForgeAstroDodge", map.GridCoords);
                var powerComp = entMan.GetComponent<ApcPowerReceiverComponent>(arcade);
                server.System<PowerReceiverSystem>().SetNeedsPower(arcade, false, powerComp);
                powerComp.Powered = true;
                Assert.That(powerComp.Powered, Is.True);

                bandage = entMan.SpawnEntity("ForgeTrainingBandage", map.GridCoords);

                var hostComp = entMan.GetComponent<ForgeMinigameHostComponent>(arcade);
                Assert.That(hostComp.Games.Count, Is.GreaterThanOrEqualTo(1));

                var hostSys = server.System<ForgeMinigameHostSystem>();
                var started = hostSys.LaunchGame((arcade, hostComp), player, "ForgeMinigameAstroDodge");
                Assert.That(started, Is.True);

                var powerLoss = new PowerChangedEvent(false, 0f);
                entMan.EventBus.RaiseLocalEvent(arcade, ref powerLoss);
                Assert.That(srvMinigames.HasActiveMinigame(player), Is.False);

                // Re-launch on arcade and finish with a valid replay proof to verify high score recording.
                Assert.That(hostSys.LaunchGame((arcade, hostComp), player, "ForgeMinigameAstroDodge"), Is.True);
                Assert.That(srvMinigames.TryGetActiveSession(player, out var session), Is.True);
                arcadeSessionId = session!.Id;
                seed = session.Seed;
                dodgeCfg = (AstroDodgeConfig) session.Config;
            });

            await pair.RunTicksSync(20);

            await client.WaitAssertion(() =>
            {
                var sim = new AstroDodgeSim(seed, dodgeCfg!, 1f);
                for (var t = 0; t < 60; t++)
                {
                    sim.Step(AstroDodgeInputBits.None);
                    if (sim.Finished)
                        break;
                }

                var proof = new AstroDodgeProof(new List<AstroDodgeInputFrame>(), sim.Tick);
                cliMinigames.SubmitFinish(arcadeSessionId, ForgeMinigameOutcome.Failed, 0f, sim.Score, proof);
            });

            await pair.RunTicksSync(5);

            await server.WaitAssertion(() =>
            {
                var hostComp = entMan.GetComponent<ForgeMinigameHostComponent>(arcade);
                Assert.That(hostComp.HighScores.ContainsKey("ForgeMinigameAstroDodge"), Is.True);
                Assert.That(hostComp.HighScores["ForgeMinigameAstroDodge"][0].Score, Is.GreaterThan(0));
            });

            // Restarting directly from the post-game results screen must launch a fresh session.
            await client.WaitPost(() =>
            {
                client.EntMan.EntityNetManager!.SendSystemNetworkMessage(new ForgeMinigameRestartNetworkEvent(arcadeSessionId));
            });

            await pair.RunTicksSync(5);

            NetEntity arcadeNet = default;
            await server.WaitAssertion(() =>
            {
                Assert.That(srvMinigames.TryGetActiveSession(player, out var restarted), Is.True);
                Assert.That(restarted!.Id, Is.Not.EqualTo(arcadeSessionId));
                Assert.That(restarted.HighScore, Is.GreaterThan(0));
                Assert.That(srvMinigames.CancelSession(player), Is.True);

                // Moving far away must prevent remote catalog launch on the arcade cabinet.
                arcadeNet = entMan.GetNetEntity(arcade);
                server.System<SharedTransformSystem>().SetCoordinates(player, map.GridCoords.Offset(new System.Numerics.Vector2(12f, 0f)));
            });

            await client.WaitPost(() =>
            {
                client.EntMan.EntityNetManager!.SendSystemNetworkMessage(
                    new ForgeMinigameHostLaunchNetworkEvent(arcadeNet, "ForgeMinigameAstroDodge"));
            });

            await pair.RunTicksSync(5);

            await server.WaitAssertion(() =>
            {
                Assert.That(srvMinigames.HasActiveMinigame(player), Is.False);
                server.System<SharedTransformSystem>().SetCoordinates(player, map.GridCoords);

                // Training bandage triggers ForgeMinigameBandage on UseInHand.
                Assert.That(hands.TryPickupAnyHand(player, bandage), Is.True);
                var use = new UseInHandEvent(player);
                entMan.EventBus.RaiseLocalEvent(bandage, use);
                Assert.That(use.Handled, Is.True);
                Assert.That(srvMinigames.HasActiveMinigame(player), Is.True);
            });
        }
        finally
        {
            await server.WaitPost(() =>
            {
                probe.Reset();
                server.PlayerMan.SetAttachedEntity(pair.Player!, null);
            });
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public void MinigameInputStateDoesNotSwallowUIClickWithUse()
    {
        var input = new MinigameInputState();
        var useDown = new GUIBoundKeyEventArgs(
            EngineKeyFunctions.Use,
            BoundKeyState.Down,
            ScreenCoordinates.Invalid,
            true,
            Vector2.Zero,
            Vector2.Zero);

        input.HandleKeyDown(useDown, captureKeyboard: false);
        Assert.That(useDown.Handled, Is.False);
        Assert.That(input.PrimaryMouseDown, Is.False);

        var clickDown = new GUIBoundKeyEventArgs(
            EngineKeyFunctions.UIClick,
            BoundKeyState.Down,
            ScreenCoordinates.Invalid,
            true,
            Vector2.Zero,
            Vector2.Zero);

        input.HandleKeyDown(clickDown, captureKeyboard: false);
        Assert.That(clickDown.Handled, Is.True);
        Assert.That(input.PrimaryMouseJustPressed, Is.True);
        Assert.That(input.PrimaryMouseDown, Is.True);

        var clickUp = new GUIBoundKeyEventArgs(
            EngineKeyFunctions.UIClick,
            BoundKeyState.Up,
            ScreenCoordinates.Invalid,
            true,
            Vector2.Zero,
            Vector2.Zero);

        input.HandleKeyUp(clickUp, captureKeyboard: false);
        Assert.That(clickUp.Handled, Is.True);
        Assert.That(input.PrimaryMouseDown, Is.False);
        Assert.That(input.PrimaryMouseJustReleased, Is.True);
    }
}

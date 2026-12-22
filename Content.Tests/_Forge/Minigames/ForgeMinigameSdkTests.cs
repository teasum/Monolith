using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._Forge.Minigames;
using Content.Server._Forge.Minigames.Examples;
using Content.Server._Forge.Minigames.Handlers;
using Content.Shared._Forge.Minigames;
using NUnit.Framework;

namespace Content.Tests._Forge.Minigames;

[TestFixture]
public sealed class ForgeMinigameSdkTests
{
    private static ForgeMinigameSession MakeSession(ForgeMinigameConfig config, int seed = 12345, float diff = 1f)
    {
        var proto = new ForgeMinigamePrototype();
        return new ForgeMinigameSession
        {
            Id = new ForgeMinigameSessionId(1),
            Prototype = proto,
            Config = config,
            Seed = seed,
            DifficultyMultiplier = diff,
            Authority = ForgeMinigameAuthorityMode.ClientSimulatedValidated,
            Display = ForgeMinigameDisplayMode.CompactOverlay,
            StartedAt = TimeSpan.Zero,
            TimeLimitSeconds = 30f,
            User = default,
            PlayerSession = default!,
            Interrupts = ForgeMinigameInterruptRules.DefaultAction(),
            InitialUserCoords = default,
            ResultEvent = new SimpleForgeMinigameResultEvent(),
            Handler = DefaultForgeMinigameServerHandler.Instance,
        };
    }

    [Test]
    public void MinigameRngIsDeterministic()
    {
        var a = new MinigameRng(42);
        var b = new MinigameRng(42);
        var c = new MinigameRng(99);

        var seqA = Enumerable.Range(0, 16).Select(_ => a.NextUInt()).ToArray();
        var seqB = Enumerable.Range(0, 16).Select(_ => b.NextUInt()).ToArray();
        var seqC = Enumerable.Range(0, 16).Select(_ => c.NextUInt()).ToArray();

        Assert.That(seqA, Is.EqualTo(seqB));
        Assert.That(seqA, Is.Not.EqualTo(seqC));
    }

    [Test]
    public void MinigameMathGeometryWorks()
    {
        Assert.That(MinigameMath.RectIntersects(new Vector2(0, 0), new Vector2(10, 10), new Vector2(5, 5), new Vector2(10, 10)), Is.True);
        Assert.That(MinigameMath.RectIntersects(new Vector2(0, 0), new Vector2(4, 4), new Vector2(5, 5), new Vector2(4, 4)), Is.False);
        Assert.That(MinigameMath.CircleIntersects(new Vector2(0, 0), 5, new Vector2(8, 0), 4), Is.True);
        Assert.That(MinigameMath.CircleIntersects(new Vector2(0, 0), 5, new Vector2(10, 0), 4), Is.False);
        Assert.That(MinigameMath.CircleRectIntersects(new Vector2(5, 5), 3, new Vector2(7, 4), new Vector2(6, 6)), Is.True);
        Assert.That(MinigameMath.DistanceToSegment(new Vector2(5, 3), new Vector2(0, 0), new Vector2(10, 0)), Is.EqualTo(3f).Within(1e-4f));
        var poly = new[] { new Vector2(0, 0), new Vector2(10, 0), new Vector2(10, 10) };
        Assert.That(MinigameMath.DistanceToPolyline(new Vector2(7, 4), poly), Is.EqualTo(3f).Within(1e-4f));
    }

    [Test]
    public void MinigameGridFloodFillAndNeighbors()
    {
        var grid = new MinigameGrid<int>(4, 4);
        grid[1, 1] = 1;
        grid[1, 2] = 1;
        grid[2, 2] = 1;
        grid[3, 0] = 1;

        var filled = grid.FloodFill(1, 1, (_, _, v) => v == 1);
        Assert.That(filled.Count, Is.EqualTo(3));
        Assert.That(grid.Neighbors4(0, 0).Count(), Is.EqualTo(2));
        Assert.That(grid.Neighbors8(1, 1).Count(), Is.EqualTo(8));
    }

    [Test]
    public void DefaultFallbackValidatorClampsAndAccepts()
    {
        var cfg = new CustomMinigameConfig { ViewId = "demo", MaxScore = 500 };
        var req = new ForgeMinigameFinishNetworkEvent(
            new ForgeMinigameSessionId(1),
            ForgeMinigameOutcome.Succeeded,
            1.75f,
            99999);

        var res = DefaultForgeMinigameServerHandler.Instance.ValidateClientFinish(MakeSession(cfg), req);
        Assert.That(res.Accepted, Is.True);
        Assert.That(res.Outcome, Is.EqualTo(ForgeMinigameOutcome.Succeeded));
        Assert.That(res.Quality, Is.EqualTo(1f));
        Assert.That(res.Score, Is.EqualTo(500));

        var bad = new ForgeMinigameFinishNetworkEvent(
            new ForgeMinigameSessionId(1),
            ForgeMinigameOutcome.Cancelled,
            0.5f,
            10);
        Assert.That(DefaultForgeMinigameServerHandler.Instance.ValidateClientFinish(MakeSession(cfg), bad).Accepted, Is.False);
    }

    [Test]
    public void TimingBarValidatorGradesPerfectAndRejectsNonMonotonic()
    {
        var cfg = new TimingBarMinigameConfig { Stages = 2, CursorSpeed = 1f, SpeedStepPerStage = 0f, ZoneWidth = 0.2f, PerfectZoneWidth = 0.06f, MaxMisses = 0 };
        var session = MakeSession(cfg, seed: 777);
        var handler = new TimingBarServerHandler();

        var hits = new List<TimingBarHitSample>();
        for (var stage = 0; stage < cfg.Stages; stage++)
        {
            var (_, _, pStart, pEnd) = TimingBarMath.GetTargetZone(session.Seed, cfg, 1f, stage);
            var target = (pStart + pEnd) * 0.5f;
            hits.Add(new TimingBarHitSample(stage, target));
        }

        var goodReq = new ForgeMinigameFinishNetworkEvent(session.Id, ForgeMinigameOutcome.Succeeded, 1f, 400, new TimingBarProof(hits));
        var goodRes = handler.ValidateClientFinish(session, goodReq);
        Assert.That(goodRes.Accepted, Is.True);
        Assert.That(goodRes.Outcome, Is.EqualTo(ForgeMinigameOutcome.Succeeded));
        Assert.That(goodRes.Quality, Is.EqualTo(1f).Within(1e-3f));

        var badHits = new List<TimingBarHitSample>
        {
            new(0, 0.99f),
            new(0, 0.1f), // Backwards in time on same stage.
        };
        var badReq = new ForgeMinigameFinishNetworkEvent(session.Id, ForgeMinigameOutcome.Succeeded, 1f, 0, new TimingBarProof(badHits));
        Assert.That(handler.ValidateClientFinish(session, badReq).Accepted, Is.False);
    }

    [Test]
    public void SequenceValidatorWorksInBothModes()
    {
        var cfg = new SequenceMinigameConfig { Length = 4, SymbolCount = 4, MaxMistakes = 0, MinStepSeconds = 0.08f };
        var session = MakeSession(cfg, seed: 314);
        var expected = SequenceMath.GenerateSequence(session.Seed, cfg, 1f);
        var handler = new SequenceServerHandler();

        var steps = expected.Select((sym, i) => new SequenceStepSample(sym, 0.2f + i * 0.2f)).ToList();
        var req = new ForgeMinigameFinishNetworkEvent(session.Id, ForgeMinigameOutcome.Succeeded, 1f, 550, new SequenceProof(steps));
        var res = handler.ValidateClientFinish(session, req);
        Assert.That(res.Accepted, Is.True);
        Assert.That(res.Outcome, Is.EqualTo(ForgeMinigameOutcome.Succeeded));
        Assert.That(res.Quality, Is.EqualTo(1f));

        var fastSteps = expected.Select((sym, i) => new SequenceStepSample(sym, 0.01f * i)).ToList();
        var fastReq = new ForgeMinigameFinishNetworkEvent(session.Id, ForgeMinigameOutcome.Succeeded, 1f, 550, new SequenceProof(fastSteps));
        Assert.That(handler.ValidateClientFinish(session, fastReq).Accepted, Is.False);

        // Fast spam on index 0 (mistakes) must also be rejected.
        var wrongSym0 = (expected[0] + 1) % 4;
        var fastMistakeCfg = new SequenceMinigameConfig { Length = 4, SymbolCount = 4, MaxMistakes = 2, MinStepSeconds = 0.08f };
        var fastMistakeSession = MakeSession(fastMistakeCfg, seed: 314);
        var fastMistakeSteps = new List<SequenceStepSample>
        {
            new(wrongSym0, 0.2f),
            new(wrongSym0, 0.21f),
        };
        var fastMistakeReq = new ForgeMinigameFinishNetworkEvent(fastMistakeSession.Id, ForgeMinigameOutcome.Failed, 0f, 0, new SequenceProof(fastMistakeSteps));
        Assert.That(handler.ValidateClientFinish(fastMistakeSession, fastMistakeReq).Accepted, Is.False);

        // ServerAuthoritative instance test.
        var instance = handler.CreateAuthoritativeInstance(session)!;
        foreach (var sym in expected)
        {
            Assert.That(instance.IsFinished, Is.False);
            instance.HandleInput(new SequenceStepInput(sym));
        }

        Assert.That(instance.IsFinished, Is.True);
        Assert.That(instance.Outcome, Is.EqualTo(ForgeMinigameOutcome.Succeeded));
        Assert.That(instance.Quality, Is.EqualTo(1f));

        var failInstance = handler.CreateAuthoritativeInstance(session)!;
        var wrongSym = (expected[0] + 1) % 4;
        failInstance.HandleInput(new SequenceStepInput(wrongSym));
        Assert.That(failInstance.IsFinished, Is.True);
        Assert.That(failInstance.Outcome, Is.EqualTo(ForgeMinigameOutcome.Failed));
    }

    [Test]
    public void TracePathValidatorAcceptsAccurateAndRejectsTeleportOrMiss()
    {
        var cfg = new TracePathMinigameConfig
        {
            Pattern = TracePathPattern.BandageWrap,
            Loops = 2,
            CorridorRadius = 0.1f,
            Checkpoints = 5,
            MinCoverage = 0.7f,
        };
        var session = MakeSession(cfg, seed: 2026);
        var path = TracePathMath.BuildPath(session.Seed, cfg, 1f);
        var checkpoints = TracePathMath.BuildCheckpoints(path, cfg.Checkpoints);
        Assert.That(checkpoints.Count, Is.EqualTo(path.Count));
        for (var i = 0; i < path.Count; i++)
        {
            Assert.That(checkpoints[i], Is.EqualTo(path[i]));
        }

        var handler = new TracePathServerHandler();

        var goodSamples = new List<TraceSample>();
        var t = 0f;
        for (var i = 0; i < path.Count - 1; i++)
        {
            for (var s = 0; s < 5; s++)
            {
                var p = Vector2.Lerp(path[i], path[i + 1], s / 5f);
                goodSamples.Add(new TraceSample(p.X, p.Y, t));
                t += 0.08f;
            }
        }
        goodSamples.Add(new TraceSample(path[^1].X, path[^1].Y, t));

        var goodReq = new ForgeMinigameFinishNetworkEvent(session.Id, ForgeMinigameOutcome.Succeeded, 1f, 1000, new TracePathProof(goodSamples));
        var goodRes = handler.ValidateClientFinish(session, goodReq);
        Assert.That(goodRes.Accepted, Is.True);
        Assert.That(goodRes.Outcome, Is.EqualTo(ForgeMinigameOutcome.Succeeded));
        Assert.That(goodRes.Quality, Is.GreaterThan(0.95f));

        // Teleport speed rejection.
        var teleportSamples = new List<TraceSample>
        {
            new(path[0].X, path[0].Y, 0f),
            new(path[^1].X, path[^1].Y, 0.02f),
        };
        var teleportReq = new ForgeMinigameFinishNetworkEvent(session.Id, ForgeMinigameOutcome.Succeeded, 1f, 1000, new TracePathProof(teleportSamples));
        Assert.That(handler.ValidateClientFinish(session, teleportReq).Accepted, Is.False);
    }

    [Test]
    public void BalanceGaugeValidatorChecksZoneCoverage()
    {
        var cfg = new BalanceGaugeMinigameConfig
        {
            TargetZoneHeight = 0.30f,
            ChargeRate = 0.5f,
            DrainRate = 0.2f,
            StartCharge = 0.2f,
            TargetCharge = 1.0f,
            MaxVelocity = 2.0f,
        };
        var session = MakeSession(cfg, seed: 555);
        var handler = new BalanceGaugeServerHandler();
        var wave = BalanceMath.CreateWaveParams(session.Seed, cfg, 1f);

        var samples = new List<BalanceSample>();
        for (var i = 0; i <= 50; i++)
        {
            var t = i * 0.05f;
            var center = BalanceMath.GetZoneCenter(in wave, t);
            Assert.That(center, Is.EqualTo(BalanceMath.GetZoneCenter(session.Seed, cfg, 1f, t)).Within(1e-5f));
            samples.Add(new BalanceSample(t, center, true));
        }

        var req = new ForgeMinigameFinishNetworkEvent(session.Id, ForgeMinigameOutcome.Succeeded, 1f, 1000, new BalanceGaugeProof(samples));
        var res = handler.ValidateClientFinish(session, req);
        Assert.That(res.Accepted, Is.True);
        Assert.That(res.Outcome, Is.EqualTo(ForgeMinigameOutcome.Succeeded));
        Assert.That(res.Quality, Is.GreaterThan(0.9f));
    }

    [Test]
    public void AstroDodgeReplayIsDeterministicAndOverridesSpoofedScore()
    {
        var cfg = new AstroDodgeConfig { TargetScore = 30, StartingLives = 3 };
        var session = MakeSession(cfg, seed: 8080);
        var sim = new AstroDodgeSim(session.Seed, cfg, 1f);

        while (!sim.Finished && sim.Tick < 600)
        {
            sim.Step(AstroDodgeInputBits.None);
        }

        var proof = new AstroDodgeProof(new List<AstroDodgeInputFrame>(), sim.Tick);
        var handler = new AstroDodgeServerHandler();

        // Client lies about score = 999999; server replay must return the exact deterministic score.
        var req = new ForgeMinigameFinishNetworkEvent(session.Id, ForgeMinigameOutcome.Succeeded, 1f, 999999, proof);
        var res = handler.ValidateClientFinish(session, req);

        Assert.That(res.Accepted, Is.True);
        Assert.That(res.Score, Is.EqualTo(sim.Score));
        Assert.That(res.Score, Is.Not.EqualTo(999999));
    }
}

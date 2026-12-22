using System.Numerics;
using Content.Shared._Forge.Minigames;

namespace Content.Client._Forge.Minigames.Views.Templates;

public sealed class TimingBarView : ForgeMinigameSceneView<TimingBarMinigameConfig>
{
    private readonly List<TimingBarHitSample> _hits = new();
    private string _promptText = string.Empty;
    private int _stages;
    private int _maxMisses;
    private (float Start, float End, float PerfectStart, float PerfectEnd) _currentZone;
    private int _stage;
    private int _misses;
    private int _perfects;
    private int _score;
    private float _stageElapsed;
    private float _flashTimer;
    private Color _flashColor = Color.White;
    private bool _finished;

    protected override Vector2 DefaultVirtualSize => new(340f, 110f);
    protected override bool AutoPauseOnFocusLoss => false;

    protected override void OnSceneStart()
    {
        _hits.Clear();
        _promptText = Loc.GetString("forge-minigame-timing-prompt");
        _stages = TimingBarMath.EffectiveStages(Config);
        _maxMisses = TimingBarMath.EffectiveMaxMisses(Config);
        _stage = 0;
        _misses = 0;
        _perfects = 0;
        _score = 0;
        _stageElapsed = 0f;
        _flashTimer = 0f;
        _finished = false;
        UpdateCurrentZone();
        UpdateStatus();
    }

    protected override void OnSceneUpdate(float dt)
    {
        if (_finished)
            return;

        _stageElapsed += dt;
        if (_flashTimer > 0f)
            _flashTimer = MathF.Max(0f, _flashTimer - dt);

        if (Input.WasPressed(MinigameKey.Primary) || Input.PrimaryMouseJustPressed)
            RegisterHit();
    }

    private void RegisterHit()
    {
        var sample = new TimingBarHitSample(_stage, _stageElapsed);
        _hits.Add(sample);

        var grade = TimingBarMath.EvaluateHit(Context.Seed, Config, Context.DifficultyMultiplier, _stage, _stageElapsed);
        var barY = 54f;
        var cursorPos = TimingBarMath.EvaluateCursor(Config, Context.DifficultyMultiplier, _stage, _stageElapsed);
        var hitPoint = new Vector2(24f + cursorPos * 292f, barY);

        if (grade == TimingBarHitGrade.Perfect)
        {
            _perfects++;
            _score += 200;
            _flashColor = Color.FromHex("#F6C945");
            _flashTimer = 0.25f;
            Particles.EmitBurst(hitPoint, 18, _flashColor, 30f, 95f, 0.4f, 2.5f);
            Context.PlaySound("/Audio/Effects/kaching.ogg", -8f);
            Context.ReportProgress(_stage, _stages, 1f);
            _stage++;
            _stageElapsed = 0f;
            UpdateCurrentZone();
        }
        else if (grade == TimingBarHitGrade.Good)
        {
            _score += 100;
            _flashColor = Color.FromHex("#5CC882");
            _flashTimer = 0.2f;
            Particles.EmitBurst(hitPoint, 10, _flashColor, 20f, 70f, 0.35f, 2f);
            Context.PlaySound("/Audio/Machines/beep.ogg", -6f);
            Context.ReportProgress(_stage, _stages, 0.7f);
            _stage++;
            _stageElapsed = 0f;
            UpdateCurrentZone();
        }
        else
        {
            _misses++;
            _flashColor = Color.FromHex("#E25D5D");
            _flashTimer = 0.28f;
            Particles.AddShake(3.5f, 0.16f);
            Particles.EmitBurst(hitPoint, 12, _flashColor, 25f, 80f, 0.35f, 2f);
            Context.PlaySound("/Audio/Machines/buzz-two.ogg", -6f);

            if (_misses > _maxMisses)
            {
                _finished = true;
                Context.Complete(ForgeMinigameOutcome.Failed, 0f, _score, new TimingBarProof(_hits));
                return;
            }
        }

        Context.SetHudScore(_score);
        UpdateStatus();

        if (_stage >= _stages)
        {
            _finished = true;
            var quality = TimingBarMath.ComputeQuality(_stages, _perfects, _misses);
            Context.Complete(ForgeMinigameOutcome.Succeeded, quality, _score, new TimingBarProof(_hits));
        }
    }

    private void UpdateCurrentZone()
    {
        var drawStage = Math.Min(_stage, _stages - 1);
        _currentZone = TimingBarMath.GetTargetZone(Context.Seed, Config, Context.DifficultyMultiplier, drawStage);
    }

    private void UpdateStatus()
    {
        var shown = Math.Min(_stage + 1, _stages);
        Context.SetHudStatus(Loc.GetString("forge-minigame-timing-status", ("stage", shown), ("total", _stages), ("misses", _misses)));
    }

    protected override void OnSceneDraw(MinigameDrawContext draw)
    {
        draw.Clear(Color.FromHex("#10151E"));

        const float BarX = 24f;
        const float BarY = 44f;
        const float BarW = 292f;
        const float BarH = 22f;

        var drawStage = Math.Min(_stage, _stages - 1);
        var (start, end, pStart, pEnd) = _currentZone;
        var cursor = TimingBarMath.EvaluateCursor(Config, Context.DifficultyMultiplier, drawStage, _stageElapsed);

        draw.Rect(BarX, BarY, BarW, BarH, Color.FromHex("#202938"));
        draw.Rect(BarX + start * BarW, BarY, (end - start) * BarW, BarH, Color.FromHex("#2E8B57"));
        draw.Rect(BarX + pStart * BarW, BarY, (pEnd - pStart) * BarW, BarH, Color.FromHex("#F6C945"));
        draw.RectOutline(BarX, BarY, BarW, BarH, _flashTimer > 0f ? _flashColor : Color.FromHex("#6B7F9E"));

        // Moving cursor marker.
        var cx = BarX + cursor * BarW;
        draw.Rect(cx - 2.5f, BarY - 5f, 5f, BarH + 10f, Color.White);
        draw.RectOutline(cx - 2.5f, BarY - 5f, 5f, BarH + 10f, Color.FromHex("#11161F"));

        // Stage pips.
        var pipSpacing = 18f;
        var startX = 170f - (_stages - 1) * pipSpacing * 0.5f;
        for (var i = 0; i < _stages; i++)
        {
            var col = i < _stage ? Color.FromHex("#5CC882") : i == _stage ? Color.FromHex("#F6C945") : Color.FromHex("#364257");
            draw.Circle(new Vector2(startX + i * pipSpacing, 24f), 4.5f, col);
        }

        draw.Text(
            _promptText,
            new Vector2(170f, 82f),
            12f,
            Color.FromHex("#C5D3E8"),
            MinigameTextAlign.Center);
    }
}

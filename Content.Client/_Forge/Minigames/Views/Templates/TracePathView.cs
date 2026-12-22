using System.Numerics;
using Content.Shared._Forge.Minigames;

namespace Content.Client._Forge.Minigames.Views.Templates;

public sealed class TracePathView : ForgeMinigameSceneView<TracePathMinigameConfig>
{
    private List<Vector2> _path = new();
    private List<Vector2> _checkpoints = new();
    private Vector2[] _virtualPath = Array.Empty<Vector2>();
    private Vector2[] _virtualCheckpoints = Array.Empty<Vector2>();
    private readonly List<TraceSample> _samples = new();
    private readonly List<Vector2> _drawnVirtual = new();
    private string _counterText = "0/0";
    private float _corridor;
    private float _totalDistError;
    private int _nextCheckpoint;
    private bool _drawing;
    private bool _finished;
    private float _sampleCooldown;
    private int _insideCount;

    protected override Vector2 DefaultVirtualSize => new(340f, 170f);
    protected override bool AutoPauseOnFocusLoss => false;

    protected override void OnSceneStart()
    {
        _path = TracePathMath.BuildPath(Context.Seed, Config, Context.DifficultyMultiplier);
        _corridor = TracePathMath.EffectiveCorridorRadius(Config, Context.DifficultyMultiplier);
        _checkpoints = TracePathMath.BuildCheckpoints(_path, Config.Checkpoints);

        _virtualPath = new Vector2[_path.Count];
        for (var i = 0; i < _path.Count; i++)
        {
            _virtualPath[i] = ToVirtual(_path[i]);
        }

        _virtualCheckpoints = new Vector2[_checkpoints.Count];
        for (var i = 0; i < _checkpoints.Count; i++)
        {
            _virtualCheckpoints[i] = ToVirtual(_checkpoints[i]);
        }

        _samples.Clear();
        _drawnVirtual.Clear();
        _nextCheckpoint = 0;
        _counterText = $"0/{_checkpoints.Count}";
        _drawing = false;
        _finished = false;
        _sampleCooldown = 0f;
        _insideCount = 0;
        _totalDistError = 0f;

        Context.SetHudStatus(Loc.GetString("forge-minigame-trace-prompt"));
    }

    protected override void OnSceneUpdate(float dt)
    {
        if (_finished || _path.Count < 2)
            return;

        var normPos = ToNormalized(Input.PointerPosition);
        if (Input.PrimaryMouseJustPressed)
        {
            _drawing = true;
            _sampleCooldown = 0.03f;
            RecordSample(normPos);
        }
        else if (_drawing && Input.PrimaryMouseDown)
        {
            _sampleCooldown -= dt;
            if (_sampleCooldown <= 0f)
            {
                _sampleCooldown = 0.03f;
                RecordSample(normPos);
            }
        }

        if (_drawing && !Input.PrimaryMouseDown)
        {
            _drawing = false;
            if (_nextCheckpoint >= _checkpoints.Count)
                FinishTrace();
        }
    }

    private void RecordSample(Vector2 normPos)
    {
        if (_samples.Count >= TracePathMath.MaxProofSamples)
        {
            FinishTrace();
            return;
        }

        var clamped = new Vector2(MinigameMath.Clamp01(normPos.X), MinigameMath.Clamp01(normPos.Y));
        _samples.Add(new TraceSample(clamped.X, clamped.Y, Context.ElapsedSeconds));
        _drawnVirtual.Add(ToVirtual(clamped));

        var dist = MinigameMath.DistanceToPolyline(clamped, _path);
        _totalDistError += dist;
        if (dist <= _corridor)
            _insideCount++;

        var cpRadius = _corridor * TracePathMath.CheckpointRadiusMultiplier;
        var prevCheckpoint = _nextCheckpoint;
        while (_nextCheckpoint < _checkpoints.Count && Vector2.Distance(clamped, _checkpoints[_nextCheckpoint]) <= cpRadius)
        {
            Particles.EmitBurst(_virtualCheckpoints[_nextCheckpoint], 10, Color.FromHex("#5CC882"), 18f, 65f, 0.35f, 2f);
            Context.PlaySound("/Audio/Machines/beep.ogg", -10f);
            Context.ReportProgress(_nextCheckpoint, _checkpoints.Count, 1f);
            _nextCheckpoint++;
        }

        if (_nextCheckpoint != prevCheckpoint)
            _counterText = $"{_nextCheckpoint}/{_checkpoints.Count}";

        if (_nextCheckpoint >= _checkpoints.Count && _samples.Count >= 4)
            FinishTrace();
    }

    private void FinishTrace()
    {
        if (_finished)
            return;

        _finished = true;
        var coverage = _samples.Count > 0 ? _insideCount / (float) _samples.Count : 0f;
        var avgError = _samples.Count > 0 ? _totalDistError / _samples.Count : float.MaxValue;
        var checkpointsRatio = _checkpoints.Count > 0 ? _nextCheckpoint / (float) _checkpoints.Count : 1f;
        var succeeded = _nextCheckpoint >= _checkpoints.Count && coverage >= TracePathMath.EffectiveMinCoverage(Config);
        var quality = succeeded ? TracePathMath.ComputeQuality(coverage, avgError, _corridor) : 0f;
        var score = TracePathMath.ComputeScore(quality, checkpointsRatio);
        Context.Complete(succeeded ? ForgeMinigameOutcome.Succeeded : ForgeMinigameOutcome.Failed, quality, score, new TracePathProof(_samples));
    }

    protected override void OnSceneDraw(MinigameDrawContext draw)
    {
        var bg = Config.Theme switch
        {
            TracePathTheme.MedicalArm => Color.FromHex("#1A2029"),
            TracePathTheme.Welding => Color.FromHex("#181512"),
            _ => Color.FromHex("#121721"),
        };
        draw.Clear(bg);

        if (Config.Theme == TracePathTheme.MedicalArm)
        {
            // Stylized limb silhouette and wound strip.
            draw.Rect(24f, 44f, 292f, 82f, Color.FromHex("#B58468"));
            draw.RectOutline(24f, 44f, 292f, 82f, Color.FromHex("#845B43"), 2f);
            draw.Rect(88f, 77f, 164f, 12f, Color.FromHex("#8E2525"));
            draw.Line(new Vector2(92f, 83f), new Vector2(248f, 83f), Color.FromHex("#4E1010"));
        }

        // Target path guide.
        if (_virtualPath.Length >= 2)
        {
            var guideCol = Config.Theme == TracePathTheme.Welding
                ? Color.FromHex("#F5A62388")
                : Color.FromHex("#7BD4FF88");
            draw.Polyline(_virtualPath, guideCol);
        }

        // Checkpoints.
        for (var i = 0; i < _virtualCheckpoints.Length; i++)
        {
            var vp = _virtualCheckpoints[i];
            var reached = i < _nextCheckpoint;
            var current = i == _nextCheckpoint;
            var color = reached
                ? Color.FromHex("#5CC882")
                : current
                    ? Color.FromHex("#F6C945")
                    : Color.FromHex("#5D6E87");
            draw.Circle(vp, current ? 8f : 5.5f, color, filled: reached || current);
            if (!reached)
                draw.Circle(vp, 11f, color.WithAlpha(0.35f), filled: false);
        }

        // Player trace / bandage ribbon.
        var ribbonColor = Config.Theme == TracePathTheme.MedicalArm
            ? Color.FromHex("#EAEFF5")
            : Color.FromHex("#5CC882");
        if (_drawnVirtual.Count >= 2)
        {
            for (var i = 0; i < _drawnVirtual.Count - 1; i++)
            {
                draw.Line(_drawnVirtual[i], _drawnVirtual[i + 1], ribbonColor);
                if (Config.Theme == TracePathTheme.MedicalArm)
                    draw.Circle(_drawnVirtual[i], 5.5f, ribbonColor.WithAlpha(0.75f));
            }
        }

        // Live dragged pointer handle so the player gets immediate visual feedback while tracing.
        if (_drawing && Input.PrimaryMouseDown && !_finished)
        {
            var clampedVirt = new Vector2(
                Math.Clamp(Input.PointerPosition.X, 18f, 322f),
                Math.Clamp(Input.PointerPosition.Y, 14f, 156f));
            if (_drawnVirtual.Count > 0)
                draw.Line(_drawnVirtual[^1], clampedVirt, ribbonColor);

            draw.Circle(clampedVirt, 6.5f, Color.FromHex("#F6C945"));
            draw.Circle(clampedVirt, 3f, Color.White);
        }

        draw.Text(
            _counterText,
            new Vector2(326f, 10f),
            11f,
            Color.FromHex("#DCE6F5"),
            MinigameTextAlign.Right,
            bold: true);
    }

    private Vector2 ToVirtual(Vector2 norm)
    {
        return new Vector2(18f + norm.X * 304f, 14f + norm.Y * 142f);
    }

    private Vector2 ToNormalized(Vector2 virt)
    {
        return new Vector2((virt.X - 18f) / 304f, (virt.Y - 14f) / 142f);
    }
}

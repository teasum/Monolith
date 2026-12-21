using System.Numerics;
using Content.Shared._Forge.Minigames;

namespace Content.Client._Forge.Minigames.Views.Templates;

public sealed class TracePathView : ForgeMinigameSceneView<TracePathMinigameConfig>
{
    private List<Vector2> _path = new();
    private List<Vector2> _checkpoints = new();
    private readonly List<TraceSample> _samples = new();
    private readonly List<Vector2> _drawn = new();
    private float _corridor;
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
        _samples.Clear();
        _drawn.Clear();
        _nextCheckpoint = 0;
        _drawing = false;
        _finished = false;
        _sampleCooldown = 0f;
        _insideCount = 0;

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
            RecordSample(normPos);
        }

        if (_drawing && Input.PrimaryMouseDown)
        {
            _sampleCooldown -= dt;
            if (_sampleCooldown <= 0f)
            {
                _sampleCooldown = 0.03f;
                RecordSample(normPos);
            }
        }

        if (_drawing && !Input.PrimaryMouseDown && _nextCheckpoint >= _checkpoints.Count)
        {
            FinishTrace();
        }
        else if (_drawing && Input.PrimaryMouseJustReleased && _nextCheckpoint >= _checkpoints.Count)
        {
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
        _drawn.Add(clamped);

        var dist = MinigameMath.DistanceToPolyline(clamped, _path);
        if (dist <= _corridor)
            _insideCount++;

        var cpRadius = _corridor * 1.45f;
        while (_nextCheckpoint < _checkpoints.Count && Vector2.Distance(clamped, _checkpoints[_nextCheckpoint]) <= cpRadius)
        {
            var visual = ToVirtual(_checkpoints[_nextCheckpoint]);
            Particles.EmitBurst(visual, 10, Color.FromHex("#5CC882"), 18f, 65f, 0.35f, 2f);
            Context.PlaySound("/Audio/Machines/beep.ogg", -10f);
            Context.ReportProgress(_nextCheckpoint, _checkpoints.Count, 1f);
            _nextCheckpoint++;
        }

        if (_nextCheckpoint >= _checkpoints.Count && _samples.Count >= 4)
            FinishTrace();
    }

    private void FinishTrace()
    {
        if (_finished)
            return;

        _finished = true;
        var coverage = _samples.Count > 0 ? _insideCount / (float) _samples.Count : 0f;
        var succeeded = _nextCheckpoint >= _checkpoints.Count && coverage >= Math.Clamp(Config.MinCoverage, 0.2f, 0.98f);
        var quality = succeeded ? coverage : 0f;
        var score = (int) MathF.Round(quality * 1000f);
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
        if (_path.Count >= 2)
        {
            var virtualPath = new Vector2[_path.Count];
            for (var i = 0; i < _path.Count; i++)
            {
                virtualPath[i] = ToVirtual(_path[i]);
            }

            var guideCol = Config.Theme == TracePathTheme.Welding
                ? Color.FromHex("#F5A62388")
                : Color.FromHex("#7BD4FF88");
            draw.Polyline(virtualPath, guideCol);
        }

        // Checkpoints.
        for (var i = 0; i < _checkpoints.Count; i++)
        {
            var vp = ToVirtual(_checkpoints[i]);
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
        if (_drawn.Count >= 2)
        {
            var ribbonColor = Config.Theme == TracePathTheme.MedicalArm
                ? Color.FromHex("#EAEFF5")
                : Color.FromHex("#5CC882");
            for (var i = 0; i < _drawn.Count - 1; i++)
            {
                draw.Line(ToVirtual(_drawn[i]), ToVirtual(_drawn[i + 1]), ribbonColor);
                if (Config.Theme == TracePathTheme.MedicalArm)
                    draw.Circle(ToVirtual(_drawn[i]), 5.5f, ribbonColor.WithAlpha(0.75f));
            }
        }

        draw.Text(
            $"{_nextCheckpoint}/{_checkpoints.Count}",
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

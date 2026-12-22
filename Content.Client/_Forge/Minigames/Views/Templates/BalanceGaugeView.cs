using System.Numerics;
using Content.Shared._Forge.Minigames;

namespace Content.Client._Forge.Minigames.Views.Templates;

public sealed class BalanceGaugeView : ForgeMinigameSceneView<BalanceGaugeMinigameConfig>
{
    private readonly List<BalanceSample> _samples = new();
    private BalanceWaveParams _wave;
    private string _promptText = string.Empty;
    private float _markerPos;
    private float _markerVel;
    private float _charge;
    private float _sampleTimer;
    private int _lastHudScore = -1;
    private bool _finished;

    protected override Vector2 DefaultVirtualSize => new(320f, 140f);
    protected override bool AutoPauseOnFocusLoss => false;

    protected override void OnSceneStart()
    {
        _samples.Clear();
        _wave = BalanceMath.CreateWaveParams(Context.Seed, Config, Context.DifficultyMultiplier);
        _promptText = Loc.GetString("forge-minigame-balance-prompt");
        _markerPos = 0.5f;
        _markerVel = 0f;
        _charge = Math.Clamp(Config.StartCharge, 0f, Config.TargetCharge);
        _sampleTimer = 0f;
        _lastHudScore = -1;
        _finished = false;
        _samples.Add(new BalanceSample(0f, _markerPos, false));
        Context.SetHudStatus(_promptText);
    }

    protected override void OnSceneUpdate(float dt)
    {
        if (_finished)
            return;

        var holding = Input.IsDown(MinigameKey.Primary) || Input.PrimaryMouseDown;
        var accel = holding ? Config.HoldAcceleration : -Config.Gravity;
        _markerVel = Math.Clamp(_markerVel + accel * dt, -Config.MaxVelocity, Config.MaxVelocity);
        _markerPos += _markerVel * dt;

        if (_markerPos <= 0f)
        {
            _markerPos = 0f;
            if (_markerVel < 0f)
                _markerVel = 0f;
        }
        else if (_markerPos >= 1f)
        {
            _markerPos = 1f;
            if (_markerVel > 0f)
                _markerVel = 0f;
        }

        var inside = BalanceMath.IsInsideZone(in _wave, Context.ElapsedSeconds, _markerPos);
        if (inside)
            _charge = MathF.Min(Config.TargetCharge, _charge + Config.ChargeRate * dt);
        else
            _charge = MathF.Max(0f, _charge - Config.DrainRate * dt);

        _sampleTimer += dt;
        if (_sampleTimer >= 0.04f && _samples.Count < BalanceMath.MaxProofSamples - 1)
        {
            _sampleTimer = 0f;
            _samples.Add(new BalanceSample(Context.ElapsedSeconds, _markerPos, holding));
        }

        var hudScore = (int) MathF.Round(_charge / MathF.Max(0.01f, Config.TargetCharge) * 100f);
        if (hudScore != _lastHudScore)
        {
            _lastHudScore = hudScore;
            Context.SetHudScore(hudScore);
        }

        if (_charge >= Config.TargetCharge)
        {
            _finished = true;
            _samples.Add(new BalanceSample(Context.ElapsedSeconds, _markerPos, holding));
            Context.PlaySound("/Audio/Effects/kaching.ogg", -6f);
            Context.Complete(ForgeMinigameOutcome.Succeeded, 1f, 1000, new BalanceGaugeProof(_samples));
        }
        else if (_charge <= 0f && Context.ElapsedSeconds > 0.6f)
        {
            _finished = true;
            _samples.Add(new BalanceSample(Context.ElapsedSeconds, _markerPos, holding));
            Context.PlaySound("/Audio/Machines/buzz-two.ogg", -6f);
            Context.Complete(ForgeMinigameOutcome.Failed, 0f, 0, new BalanceGaugeProof(_samples));
        }
    }

    protected override void OnSceneDraw(MinigameDrawContext draw)
    {
        draw.Clear(Color.FromHex("#111722"));

        const float TrackX = 32f;
        const float TrackY = 38f;
        const float TrackW = 256f;
        const float TrackH = 26f;

        var center = BalanceMath.GetZoneCenter(in _wave, Context.ElapsedSeconds);
        var half = _wave.HalfHeight;
        var inside = _markerPos >= center - half && _markerPos <= center + half;

        draw.Rect(TrackX, TrackY, TrackW, TrackH, Color.FromHex("#202A3A"));
        draw.Rect(
            TrackX + (center - half) * TrackW,
            TrackY,
            half * 2f * TrackW,
            TrackH,
            inside ? Color.FromHex("#3EB370") : Color.FromHex("#295E45"));
        draw.RectOutline(TrackX, TrackY, TrackW, TrackH, Color.FromHex("#6B7F9E"));

        var mx = TrackX + _markerPos * TrackW;
        draw.Rect(mx - 4f, TrackY - 4f, 8f, TrackH + 8f, inside ? Color.FromHex("#F6C945") : Color.White);

        draw.ProgressBar(
            TrackX,
            82f,
            TrackW,
            14f,
            _charge / MathF.Max(0.01f, Config.TargetCharge),
            inside ? Color.FromHex("#5CC882") : Color.FromHex("#E89D3C"),
            Color.FromHex("#1D2636"),
            Color.FromHex("#52637D"));

        draw.Text(
            _promptText,
            new Vector2(160f, 110f),
            11f,
            Color.FromHex("#BFCFE6"),
            MinigameTextAlign.Center);
    }
}

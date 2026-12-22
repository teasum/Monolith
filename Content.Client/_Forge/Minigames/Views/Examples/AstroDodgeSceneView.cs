using System.Numerics;
using Content.Shared._Forge.Minigames;

namespace Content.Client._Forge.Minigames.Views.Examples;

/// <summary>
/// Reference 2D Canvas arcade minigame built purely on the Forge Minigame SDK.
/// Uses deterministic fixed-60Hz <see cref="AstroDodgeSim"/>, RLE proof recording for server replay validation,
/// a starfield parallax backdrop, pooled particle bursts, screen shake, and local UI sound effects.
/// </summary>
public sealed class AstroDodgeSceneView : ForgeMinigameSceneView<AstroDodgeConfig>
{
    private AstroDodgeSim _sim = default!;
    private readonly List<AstroDodgeInputFrame> _frames = new();
    private readonly List<Vector3> _stars = new();
    private AstroDodgeInputBits _lastBits;
    private bool _finished;
    private int _lastScore;
    private int _lastWave = 1;
    private string _waveLabel = "WAVE 1";

    protected override Vector2 DefaultVirtualSize =>
        Context == null ? new Vector2(360f, 240f) : new Vector2(Config.VirtualWidth, Config.VirtualHeight);
    protected override bool UseFixedTimestep => true;
    protected override float FixedStepSeconds => AstroDodgeSim.FixedDelta;

    protected override void OnSceneStart()
    {
        _sim = new AstroDodgeSim(Context.Seed, Config, Context.DifficultyMultiplier);
        _frames.Clear();
        _lastBits = AstroDodgeInputBits.None;
        _finished = false;
        _lastScore = 0;
        _lastWave = _sim.Wave;
        _waveLabel = $"WAVE {_lastWave}";

        _stars.Clear();
        var starRng = new MinigameRng(Context.Seed ^ 0x1337BEEF);
        for (var i = 0; i < 64; i++)
        {
            _stars.Add(new Vector3(
                starRng.NextFloat(0f, Config.VirtualWidth),
                starRng.NextFloat(0f, Config.VirtualHeight),
                starRng.NextFloat(16f, 68f)));
        }

        Context.SetHudScore(0);
        UpdateHudStatus();
    }

    protected override void OnSceneUpdate(float dt)
    {
        for (var i = 0; i < _stars.Count; i++)
        {
            var s = _stars[i];
            s.Y += s.Z * dt;
            if (s.Y > Config.VirtualHeight)
            {
                s.Y -= Config.VirtualHeight;
                s.X = Rng.NextFloat(0f, Config.VirtualWidth);
            }
            _stars[i] = s;
        }
    }

    protected override void OnSceneFixedUpdate(float fixedDt)
    {
        if (_finished)
            return;

        var bits = ReadInputBits();
        if (bits != _lastBits && _frames.Count < AstroDodgeSim.MaxProofFrames)
        {
            _frames.Add(new AstroDodgeInputFrame(_sim.Tick, bits));
            _lastBits = bits;
        }

        _sim.Step(bits);

        if ((_sim.LastEvents & AstroDodgeEventFlags.OrbCollected) != 0)
        {
            Particles.EmitBurst(_sim.LastEventPosition, 16, Color.FromHex("#5CC8FF"), 28f, 90f, 0.42f, 2.2f);
            Context.PlaySound("/Audio/Effects/kaching.ogg", -10f);
        }

        var statusChanged = false;
        if ((_sim.LastEvents & AstroDodgeEventFlags.ShipHit) != 0)
        {
            Particles.EmitBurst(_sim.LastEventPosition, 26, Color.FromHex("#FF6E4A"), 36f, 120f, 0.55f, 3f);
            Particles.AddShake(5f, 0.25f);
            Context.PlaySound("/Audio/Machines/buzz-two.ogg", -6f);
            statusChanged = true;
        }

        if (_sim.Wave != _lastWave)
        {
            _lastWave = _sim.Wave;
            _waveLabel = $"WAVE {_lastWave}";
            statusChanged = true;
        }

        if (statusChanged)
            UpdateHudStatus();

        if (_sim.Score != _lastScore)
        {
            _lastScore = _sim.Score;
            Context.SetHudScore(_lastScore);
        }

        if (_sim.Finished)
        {
            _finished = true;
            var outcome = _sim.Won ? ForgeMinigameOutcome.Succeeded : ForgeMinigameOutcome.Failed;
            var quality = AstroDodgeSim.ComputeQuality(Config, _sim.Won, _sim.Score);
            var proof = new AstroDodgeProof(new List<AstroDodgeInputFrame>(_frames), _sim.Tick);
            Context.Complete(outcome, quality, _sim.Score, proof);
        }
    }

    protected override void OnSceneDraw(MinigameDrawContext draw)
    {
        draw.Clear(Color.FromHex("#090D16"));

        // Parallax starfield.
        foreach (var s in _stars)
        {
            var brightness = s.Z > 48f ? 0.85f : 0.42f;
            draw.Rect(s.X, s.Y, s.Z > 54f ? 2f : 1.2f, s.Z > 54f ? 2f : 1.2f, Color.White.WithAlpha(brightness));
        }

        // Hazards and energy orbs.
        foreach (var h in _sim.Hazards)
        {
            if (h.IsOrb)
            {
                draw.Circle(h.Position, h.Radius + 2f, Color.FromHex("#3AAFFF44"));
                draw.Circle(h.Position, h.Radius, Color.FromHex("#5CC8FF"));
                draw.Circle(h.Position, h.Radius * 0.45f, Color.White);
            }
            else
            {
                draw.Circle(h.Position, h.Radius, Color.FromHex("#6B5B53"));
                draw.Circle(h.Position, h.Radius, Color.FromHex("#9F8C80"), filled: false);
                var crater = h.Position + new Vector2(MathF.Cos(h.Rotation), MathF.Sin(h.Rotation)) * (h.Radius * 0.38f);
                draw.Circle(crater, MathF.Max(1.5f, h.Radius * 0.24f), Color.FromHex("#463B36"));
            }
        }

        // Player ship (blinks while invulnerable after taking a hit).
        var blink = _sim.InvulnerableTimer > 0f && ((int) (_sim.InvulnerableTimer * 16f) % 2 == 0);
        if (!blink)
        {
            var p = _sim.ShipPosition;
            var nose = p + new Vector2(0f, -11f);
            var left = p + new Vector2(-8f, 9f);
            var right = p + new Vector2(8f, 9f);
            draw.Line(nose, left, Color.FromHex("#7CE8FF"));
            draw.Line(nose, right, Color.FromHex("#7CE8FF"));
            draw.Line(left, right, Color.FromHex("#4EA1D3"));
            draw.Circle(p, 4.5f, Color.FromHex("#DCEFFF"));
            draw.Circle(p + new Vector2(0f, 10f), 2.5f + MathF.Sin(_sim.Tick * 0.6f) * 1.2f, Color.FromHex("#FF9C42"));
        }

        // Top HUD bar inside canvas.
        draw.Text(_waveLabel, new Vector2(8f, 4f), 11f, Color.FromHex("#9DB5D9"), bold: true);
        for (var i = 0; i < _sim.Lives; i++)
        {
            draw.Circle(new Vector2(Config.VirtualWidth - 12f - i * 14f, 10f), 4f, Color.FromHex("#FF6464"));
        }
    }

    private void UpdateHudStatus()
    {
        Context.SetHudStatus(Loc.GetString("forge-minigame-astrododge-status", ("lives", _sim.Lives), ("wave", _sim.Wave)));
    }

    private AstroDodgeInputBits ReadInputBits()
    {
        var bits = AstroDodgeInputBits.None;
        if (Input.IsDown(MinigameKey.Left))
            bits |= AstroDodgeInputBits.Left;
        if (Input.IsDown(MinigameKey.Right))
            bits |= AstroDodgeInputBits.Right;
        if (Input.IsDown(MinigameKey.Up))
            bits |= AstroDodgeInputBits.Up;
        if (Input.IsDown(MinigameKey.Down))
            bits |= AstroDodgeInputBits.Down;
        return bits;
    }
}

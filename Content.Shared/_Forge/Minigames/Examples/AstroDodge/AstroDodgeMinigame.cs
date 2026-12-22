using System.Numerics;
using Robust.Shared.Serialization;

namespace Content.Shared._Forge.Minigames;

/// <summary>
/// Configuration for the reference 2D Canvas arcade minigame (AstroDodge).
/// </summary>
[Serializable, NetSerializable]
public sealed partial class AstroDodgeConfig : ForgeMinigameConfig
{
    [DataField]
    public int VirtualWidth = 360;

    [DataField]
    public int VirtualHeight = 240;

    [DataField]
    public int StartingLives = 3;

    /// <summary>
    /// If greater than zero, reaching this score wins the game. Zero means endless high-score mode.
    /// </summary>
    [DataField]
    public int TargetScore;

    [DataField]
    public float AsteroidInterval = 0.72f;

    [DataField]
    public float OrbInterval = 2.4f;
}

[Flags]
[Serializable, NetSerializable]
public enum AstroDodgeInputBits : byte
{
    None = 0,
    Left = 1 << 0,
    Right = 1 << 1,
    Up = 1 << 2,
    Down = 1 << 3,
}

[Serializable, NetSerializable]
public readonly record struct AstroDodgeInputFrame(int Tick, AstroDodgeInputBits Bits);

[Serializable, NetSerializable]
public sealed class AstroDodgeProof : ForgeMinigameProof
{
    public List<AstroDodgeInputFrame> Frames;
    public int FinalTick;

    public AstroDodgeProof(List<AstroDodgeInputFrame> frames, int finalTick)
    {
        Frames = frames;
        FinalTick = finalTick;
    }
}

public enum AstroDodgeEventFlags : byte
{
    None = 0,
    OrbCollected = 1 << 0,
    ShipHit = 1 << 1,
    GameOver = 1 << 2,
    Won = 1 << 3,
}

public struct AstroDodgeHazard
{
    public Vector2 Position;
    public Vector2 Velocity;
    public float Radius;
    public float Rotation;
    public float Spin;
    public bool IsOrb;
}

/// <summary>
/// Fully deterministic fixed-timestep (60 Hz) simulation shared by the client renderer and server replay validator.
/// </summary>
public sealed class AstroDodgeSim
{
    public const float FixedDelta = 1f / 60f;
    public const float ShipRadius = 8f;
    public const float ShipSpeed = 148f;
    public const float InvulnerableDuration = 1.15f;
    public const int MaxProofFrames = 4096;
    public const int MaxReplayTicks = 60 * 60 * 30; // 30 minutes hard cap.

    private readonly AstroDodgeConfig _config;
    private readonly float _difficulty;
    private MinigameRng _rng;

    public Vector2 ShipPosition { get; private set; }
    public float InvulnerableTimer { get; private set; }
    public int Lives { get; private set; }
    public int Score { get; private set; }
    public int Tick { get; private set; }
    public int Wave { get; private set; } = 1;
    public bool Finished { get; private set; }
    public bool Won { get; private set; }
    public AstroDodgeEventFlags LastEvents { get; private set; }
    public Vector2 LastEventPosition { get; private set; }
    public List<AstroDodgeHazard> Hazards { get; } = new();

    private float _asteroidCooldown;
    private float _orbCooldown;
    private int _scoreTickAccum;

    public AstroDodgeSim(int seed, AstroDodgeConfig config, float difficultyMultiplier = 1f)
    {
        _config = config;
        _difficulty = MathF.Max(0.4f, config.Difficulty * difficultyMultiplier);
        _rng = new MinigameRng(seed ^ unchecked((int) 0xA5720D09u));
        Reset();
    }

    public void Reset()
    {
        ShipPosition = new Vector2(_config.VirtualWidth * 0.5f, _config.VirtualHeight - 32f);
        InvulnerableTimer = 0f;
        Lives = Math.Clamp(_config.StartingLives, 1, 9);
        Score = 0;
        Tick = 0;
        Wave = 1;
        Finished = false;
        Won = false;
        LastEvents = AstroDodgeEventFlags.None;
        LastEventPosition = ShipPosition;
        Hazards.Clear();
        _asteroidCooldown = 0.45f;
        _orbCooldown = _config.OrbInterval * 0.65f;
        _scoreTickAccum = 0;
    }

    public void Step(AstroDodgeInputBits input)
    {
        LastEvents = AstroDodgeEventFlags.None;
        if (Finished)
            return;

        Tick++;
        Wave = 1 + Tick / (60 * 15);
        var speedScale = _difficulty * (1f + (Wave - 1) * 0.14f);

        if (InvulnerableTimer > 0f)
            InvulnerableTimer = MathF.Max(0f, InvulnerableTimer - FixedDelta);

        var move = Vector2.Zero;
        if ((input & AstroDodgeInputBits.Left) != 0)
            move.X -= 1f;
        if ((input & AstroDodgeInputBits.Right) != 0)
            move.X += 1f;
        if ((input & AstroDodgeInputBits.Up) != 0)
            move.Y -= 1f;
        if ((input & AstroDodgeInputBits.Down) != 0)
            move.Y += 1f;

        if (move.LengthSquared() > 1f)
            move = Vector2.Normalize(move);

        ShipPosition += move * (ShipSpeed * FixedDelta);
        ShipPosition = new Vector2(
            Math.Clamp(ShipPosition.X, ShipRadius + 4f, _config.VirtualWidth - ShipRadius - 4f),
            Math.Clamp(ShipPosition.Y, ShipRadius + 18f, _config.VirtualHeight - ShipRadius - 4f));

        // Passive survival score (+1 every 6 ticks = +10/sec).
        _scoreTickAccum++;
        if (_scoreTickAccum >= 6)
        {
            _scoreTickAccum = 0;
            Score += 1;
        }

        _asteroidCooldown -= FixedDelta;
        if (_asteroidCooldown <= 0f)
        {
            var interval = MathF.Max(0.20f, _config.AsteroidInterval / (1f + (Wave - 1) * 0.12f) / MathF.Sqrt(_difficulty));
            _asteroidCooldown = interval * _rng.NextFloat(0.78f, 1.22f);
            SpawnAsteroid(speedScale);
        }

        _orbCooldown -= FixedDelta;
        if (_orbCooldown <= 0f)
        {
            _orbCooldown = _config.OrbInterval * _rng.NextFloat(0.8f, 1.25f);
            SpawnOrb(speedScale);
        }

        for (var i = Hazards.Count - 1; i >= 0; i--)
        {
            var h = Hazards[i];
            h.Position += h.Velocity * FixedDelta;
            h.Rotation += h.Spin * FixedDelta;

            if (h.Position.Y - h.Radius > _config.VirtualHeight + 24f || h.Position.X < -40f || h.Position.X > _config.VirtualWidth + 40f)
            {
                Hazards.RemoveAt(i);
                continue;
            }

            if (MinigameMath.CircleIntersects(ShipPosition, ShipRadius, h.Position, h.Radius))
            {
                LastEventPosition = h.Position;
                Hazards.RemoveAt(i);

                if (h.IsOrb)
                {
                    Score += 50;
                    LastEvents |= AstroDodgeEventFlags.OrbCollected;
                    continue;
                }

                if (InvulnerableTimer <= 0f)
                {
                    Lives--;
                    InvulnerableTimer = InvulnerableDuration;
                    LastEvents |= AstroDodgeEventFlags.ShipHit;
                    if (Lives <= 0)
                    {
                        Finished = true;
                        Won = false;
                        LastEvents |= AstroDodgeEventFlags.GameOver;
                        return;
                    }
                }

                continue;
            }

            Hazards[i] = h;
        }

        if (_config.TargetScore > 0 && Score >= _config.TargetScore)
        {
            Finished = true;
            Won = true;
            LastEvents |= AstroDodgeEventFlags.Won;
        }
    }

    private void SpawnAsteroid(float speedScale)
    {
        var radius = _rng.NextFloat(7f, 15f);
        var x = _rng.NextFloat(radius + 6f, _config.VirtualWidth - radius - 6f);
        var vx = _rng.NextFloat(-26f, 26f) * speedScale;
        var vy = _rng.NextFloat(68f, 128f) * speedScale;
        Hazards.Add(new AstroDodgeHazard
        {
            Position = new Vector2(x, -radius - 4f),
            Velocity = new Vector2(vx, vy),
            Radius = radius,
            Rotation = _rng.NextFloat(0f, MathF.Tau),
            Spin = _rng.NextFloat(-2.5f, 2.5f),
            IsOrb = false,
        });
    }

    private void SpawnOrb(float speedScale)
    {
        var radius = 6f;
        var x = _rng.NextFloat(radius + 10f, _config.VirtualWidth - radius - 10f);
        var vy = _rng.NextFloat(55f, 82f) * MathF.Min(1.6f, speedScale);
        Hazards.Add(new AstroDodgeHazard
        {
            Position = new Vector2(x, -radius - 4f),
            Velocity = new Vector2(0f, vy),
            Radius = radius,
            Rotation = 0f,
            Spin = 3.2f,
            IsOrb = true,
        });
    }

    public static float ComputeQuality(AstroDodgeConfig config, bool won, int score)
    {
        if (won)
            return 1f;

        var denom = config.TargetScore > 0 ? (float) config.TargetScore : 500f;
        return MinigameMath.Clamp01(score / denom);
    }

    public static bool Replay(
        int seed,
        AstroDodgeConfig config,
        float difficultyMultiplier,
        AstroDodgeProof proof,
        out AstroDodgeSim sim,
        out string? error)
    {
        sim = new AstroDodgeSim(seed, config, difficultyMultiplier);
        error = null;

        if (proof.FinalTick < 0 || proof.FinalTick > MaxReplayTicks)
        {
            error = "FinalTick out of bounds.";
            return false;
        }

        if (proof.Frames.Count > MaxProofFrames)
        {
            error = "Too many input frames.";
            return false;
        }

        var lastTick = -1;
        for (var i = 0; i < proof.Frames.Count; i++)
        {
            var frame = proof.Frames[i];
            if (frame.Tick < 0 || frame.Tick <= lastTick || frame.Tick > proof.FinalTick)
            {
                error = "Non-monotonic or out-of-range input frame tick.";
                return false;
            }
            lastTick = frame.Tick;
        }

        var frameIdx = 0;
        var currentInput = AstroDodgeInputBits.None;

        for (var t = 0; t < proof.FinalTick; t++)
        {
            while (frameIdx < proof.Frames.Count && proof.Frames[frameIdx].Tick <= t)
            {
                currentInput = proof.Frames[frameIdx].Bits;
                frameIdx++;
            }

            sim.Step(currentInput);
            if (sim.Finished)
                break;
        }

        return true;
    }
}

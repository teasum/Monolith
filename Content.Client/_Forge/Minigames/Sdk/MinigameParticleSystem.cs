using System.Numerics;
using Content.Shared._Forge.Minigames;

namespace Content.Client._Forge.Minigames;

/// <summary>
/// Allocation-free pooled 2D particle emitter and screen-shake helper for minigame scenes.
/// </summary>
public sealed class MinigameParticleSystem
{
    private const int Capacity = 128;

    private struct Particle
    {
        public bool Active;
        public Vector2 Position;
        public Vector2 Velocity;
        public float Age;
        public float Lifetime;
        public float Size;
        public Color Color;
    }

    private readonly Particle[] _particles = new Particle[Capacity];
    private int _cursor;
    private int _activeCount;
    private MinigameRng _rng = new(0x31F0A7);

    private float _shakeIntensity;
    private float _shakeTimer;
    private float _shakeDuration;

    public Vector2 ShakeOffset { get; private set; }

    public void EmitBurst(
        Vector2 position,
        int count,
        Color color,
        float speedMin = 24f,
        float speedMax = 96f,
        float lifetime = 0.45f,
        float size = 2.5f)
    {
        var clamped = Math.Clamp(count, 1, Capacity);
        for (var i = 0; i < clamped; i++)
        {
            var angle = _rng.NextFloat(0f, MathF.Tau);
            var speed = _rng.NextFloat(speedMin, speedMax);
            if (!_particles[_cursor].Active)
                _activeCount++;

            _particles[_cursor] = new Particle
            {
                Active = true,
                Position = position,
                Velocity = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * speed,
                Age = 0f,
                Lifetime = MathF.Max(0.05f, lifetime * _rng.NextFloat(0.65f, 1.35f)),
                Size = MathF.Max(1f, size * _rng.NextFloat(0.75f, 1.3f)),
                Color = color,
            };
            _cursor = (_cursor + 1) % Capacity;
        }
    }

    public void AddShake(float intensity, float duration)
    {
        _shakeIntensity = MathF.Max(_shakeIntensity, intensity);
        _shakeDuration = MathF.Max(duration, 0.01f);
        _shakeTimer = MathF.Max(_shakeTimer, duration);
    }

    public void Clear()
    {
        Array.Clear(_particles);
        _activeCount = 0;
        _shakeIntensity = 0f;
        _shakeTimer = 0f;
        ShakeOffset = Vector2.Zero;
    }

    public void Update(float dt)
    {
        if (_activeCount > 0)
        {
            for (var i = 0; i < Capacity; i++)
            {
                if (!_particles[i].Active)
                    continue;

                _particles[i].Age += dt;
                if (_particles[i].Age >= _particles[i].Lifetime)
                {
                    _particles[i].Active = false;
                    _activeCount--;
                    continue;
                }

                _particles[i].Position += _particles[i].Velocity * dt;
                _particles[i].Velocity *= MathF.Max(0f, 1f - dt * 2.2f);
            }
        }

        if (_shakeTimer > 0f)
        {
            _shakeTimer = MathF.Max(0f, _shakeTimer - dt);
            var falloff = _shakeTimer / MathF.Max(0.01f, _shakeDuration);
            var amp = _shakeIntensity * falloff;
            ShakeOffset = new Vector2(_rng.NextFloat(-amp, amp), _rng.NextFloat(-amp, amp));
            if (_shakeTimer <= 0f)
                _shakeIntensity = 0f;
        }
        else
        {
            ShakeOffset = Vector2.Zero;
        }
    }

    public void Draw(MinigameDrawContext draw)
    {
        if (_activeCount == 0)
            return;

        for (var i = 0; i < Capacity; i++)
        {
            if (!_particles[i].Active)
                continue;

            var p = _particles[i];
            var alpha = 1f - p.Age / p.Lifetime;
            draw.Circle(p.Position, p.Size * (0.4f + 0.6f * alpha), p.Color.WithAlpha(p.Color.A * alpha));
        }
    }
}

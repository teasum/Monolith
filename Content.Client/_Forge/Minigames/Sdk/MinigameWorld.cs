using System.Numerics;
using Content.Shared._Forge.Minigames;

namespace Content.Client._Forge.Minigames;

/// <summary>
/// Lightweight 2D object for client minigame scenes (projectiles, targets, pickups, paddles, organs).
/// </summary>
public sealed class MinigameActor
{
    public int Id;
    public string Tag = string.Empty;
    public Vector2 Position;
    public Vector2 Velocity;
    public Vector2 Size = new(16f, 16f);
    public float Radius = 8f;
    public bool UseCircle = true;
    public Color Color = Color.White;
    public bool Alive = true;
    public float Lifetime;
    public float Age;
    public object? UserData;
}

/// <summary>
/// Minimal 2D actor container supporting movement integration, tag-based overlap queries, and pointer picking.
/// </summary>
public sealed class MinigameWorld
{
    private readonly List<MinigameActor> _actors = new();
    private int _nextId = 1;

    public IReadOnlyList<MinigameActor> Actors => _actors;

    public MinigameActor Spawn(
        string tag,
        Vector2 position,
        Vector2? size = null,
        float radius = 8f,
        bool useCircle = true,
        Color? color = null,
        float lifetime = 0f,
        object? userData = null)
    {
        var actor = new MinigameActor
        {
            Id = _nextId++,
            Tag = tag,
            Position = position,
            Size = size ?? new Vector2(radius * 2f, radius * 2f),
            Radius = radius,
            UseCircle = useCircle,
            Color = color ?? Color.White,
            Lifetime = lifetime,
            UserData = userData,
        };
        _actors.Add(actor);
        return actor;
    }

    public void Update(float dt)
    {
        for (var i = _actors.Count - 1; i >= 0; i--)
        {
            var a = _actors[i];
            if (!a.Alive)
            {
                _actors.RemoveAt(i);
                continue;
            }

            a.Age += dt;
            if (a.Lifetime > 0f && a.Age >= a.Lifetime)
            {
                _actors.RemoveAt(i);
                continue;
            }

            a.Position += a.Velocity * dt;
        }
    }

    public IEnumerable<(MinigameActor First, MinigameActor Second)> QueryOverlap(string tagA, string tagB)
    {
        var sameTag = tagA == tagB;
        for (var i = 0; i < _actors.Count; i++)
        {
            var a = _actors[i];
            if (!a.Alive || a.Tag != tagA)
                continue;

            for (var j = sameTag ? i + 1 : 0; j < _actors.Count; j++)
            {
                if (i == j)
                    continue;

                var b = _actors[j];
                if (!b.Alive || b.Tag != tagB)
                    continue;

                if (Overlaps(a, b))
                    yield return (a, b);
            }
        }
    }

    public MinigameActor? PickAt(Vector2 point, string? tag = null)
    {
        for (var i = _actors.Count - 1; i >= 0; i--)
        {
            var a = _actors[i];
            if (!a.Alive || (tag != null && a.Tag != tag))
                continue;

            if (a.UseCircle)
            {
                if (Vector2.DistanceSquared(point, a.Position) <= a.Radius * a.Radius)
                    return a;
            }
            else
            {
                var topLeft = a.Position - a.Size * 0.5f;
                if (MinigameMath.PointInRect(point, topLeft, a.Size))
                    return a;
            }
        }

        return null;
    }

    public void Clear()
    {
        _actors.Clear();
    }

    public static bool Overlaps(MinigameActor a, MinigameActor b)
    {
        if (a.UseCircle && b.UseCircle)
            return MinigameMath.CircleIntersects(a.Position, a.Radius, b.Position, b.Radius);

        if (!a.UseCircle && !b.UseCircle)
            return MinigameMath.RectIntersects(a.Position - a.Size * 0.5f, a.Size, b.Position - b.Size * 0.5f, b.Size);

        var circle = a.UseCircle ? a : b;
        var rect = a.UseCircle ? b : a;
        return MinigameMath.CircleRectIntersects(circle.Position, circle.Radius, rect.Position - rect.Size * 0.5f, rect.Size);
    }
}

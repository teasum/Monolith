using System.Numerics;

namespace Content.Shared._Forge.Minigames;

/// <summary>
/// Common deterministic 2D math, collision, and easing helpers shared by client rendering and server validators.
/// </summary>
public static class MinigameMath
{
    public static float Clamp01(float value)
    {
        if (value <= 0f)
            return 0f;
        if (value >= 1f)
            return 1f;
        return value;
    }

    public static float Lerp(float a, float b, float t)
    {
        return a + (b - a) * t;
    }

    public static float MoveTowards(float current, float target, float maxDelta)
    {
        var delta = target - current;
        if (MathF.Abs(delta) <= maxDelta)
            return target;

        return current + MathF.Sign(delta) * maxDelta;
    }

    public static Vector2 MoveTowards(Vector2 current, Vector2 target, float maxDelta)
    {
        var delta = target - current;
        var dist = delta.Length();
        if (dist <= maxDelta || dist <= 1e-6f)
            return target;

        return current + delta / dist * maxDelta;
    }

    public static float SmoothStep(float t)
    {
        t = Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    public static float EaseOutCubic(float t)
    {
        t = 1f - Clamp01(t);
        return 1f - t * t * t;
    }

    public static float EaseOutBack(float t)
    {
        const float C1 = 1.70158f;
        const float C3 = C1 + 1f;
        var x = Clamp01(t) - 1f;
        return 1f + C3 * x * x * x + C1 * x * x;
    }

    public static bool RectIntersects(Vector2 posA, Vector2 sizeA, Vector2 posB, Vector2 sizeB)
    {
        return posA.X < posB.X + sizeB.X
            && posA.X + sizeA.X > posB.X
            && posA.Y < posB.Y + sizeB.Y
            && posA.Y + sizeA.Y > posB.Y;
    }

    public static bool CircleIntersects(Vector2 centerA, float radiusA, Vector2 centerB, float radiusB)
    {
        var combined = radiusA + radiusB;
        return Vector2.DistanceSquared(centerA, centerB) <= combined * combined;
    }

    public static bool CircleRectIntersects(Vector2 circleCenter, float radius, Vector2 rectPos, Vector2 rectSize)
    {
        var closestX = Math.Clamp(circleCenter.X, rectPos.X, rectPos.X + rectSize.X);
        var closestY = Math.Clamp(circleCenter.Y, rectPos.Y, rectPos.Y + rectSize.Y);
        var dx = circleCenter.X - closestX;
        var dy = circleCenter.Y - closestY;
        return dx * dx + dy * dy <= radius * radius;
    }

    public static Vector2 ClosestPointOnSegment(Vector2 point, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        var lenSq = ab.LengthSquared();
        if (lenSq <= 1e-8f)
            return a;

        var t = Clamp01(Vector2.Dot(point - a, ab) / lenSq);
        return a + ab * t;
    }

    public static float DistanceToSegment(Vector2 point, Vector2 a, Vector2 b)
    {
        return Vector2.Distance(point, ClosestPointOnSegment(point, a, b));
    }

    public static float DistanceToPolyline(Vector2 point, IReadOnlyList<Vector2> polyline)
    {
        if (polyline.Count == 0)
            return float.MaxValue;
        if (polyline.Count == 1)
            return Vector2.Distance(point, polyline[0]);

        var best = float.MaxValue;
        for (var i = 0; i < polyline.Count - 1; i++)
        {
            var d = DistanceToSegment(point, polyline[i], polyline[i + 1]);
            if (d < best)
                best = d;
        }

        return best;
    }

    public static bool PointInRect(Vector2 point, Vector2 rectPos, Vector2 rectSize)
    {
        return point.X >= rectPos.X
            && point.X <= rectPos.X + rectSize.X
            && point.Y >= rectPos.Y
            && point.Y <= rectPos.Y + rectSize.Y;
    }

    public static bool IsFinite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }

    public static bool IsFinite(Vector2 value)
    {
        return IsFinite(value.X) && IsFinite(value.Y);
    }
}

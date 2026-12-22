using System.Numerics;

namespace Content.Client._Forge.Minigames;

public sealed class MinigameDropZone
{
    public string Id = string.Empty;
    public Vector2 Position;
    public float Radius = 20f;
    public string? AcceptedTag;
    public bool Occupied;
}

public sealed class MinigameDraggable
{
    public string Id = string.Empty;
    public string Tag = string.Empty;
    public Vector2 Position;
    public Vector2 HomePosition;
    public float Radius = 14f;
    public bool Locked;
    public MinigameDropZone? SnappedZone;
    public object? UserData;
}

/// <summary>
/// Reusable drag-and-drop controller with optional snap-to-zone matching (surgery organs, wiring, sorting, cards).
/// </summary>
public sealed class MinigameDragController
{
    public List<MinigameDraggable> Items { get; } = new();
    public List<MinigameDropZone> Zones { get; } = new();
    public MinigameDraggable? ActiveItem { get; private set; }
    public MinigameDraggable? HoveredItem { get; private set; }

    public Action<MinigameDraggable, MinigameDropZone>? OnDroppedOnZone;
    public Action<MinigameDraggable>? OnReleasedOutside;

    private Vector2 _grabOffset;

    public void Clear()
    {
        Items.Clear();
        Zones.Clear();
        ActiveItem = null;
        HoveredItem = null;
    }

    public void Update(MinigameInputState input)
    {
        var pointer = input.PointerPosition;
        HoveredItem = FindItemAt(pointer);

        if (ActiveItem == null)
        {
            if (input.PrimaryMouseJustPressed && HoveredItem is { Locked: false } grab)
            {
                ActiveItem = grab;
                _grabOffset = grab.Position - pointer;
                if (grab.SnappedZone != null)
                {
                    grab.SnappedZone.Occupied = false;
                    grab.SnappedZone = null;
                }
            }
            return;
        }

        if (input.PrimaryMouseDown)
        {
            ActiveItem.Position = pointer + _grabOffset;
            return;
        }

        var released = ActiveItem;
        ActiveItem = null;

        var zone = FindMatchingZone(released);
        if (zone != null)
        {
            released.Position = zone.Position;
            released.SnappedZone = zone;
            zone.Occupied = true;
            OnDroppedOnZone?.Invoke(released, zone);
        }
        else
        {
            released.Position = released.HomePosition;
            OnReleasedOutside?.Invoke(released);
        }
    }

    private MinigameDraggable? FindItemAt(Vector2 pointer)
    {
        for (var i = Items.Count - 1; i >= 0; i--)
        {
            var item = Items[i];
            if (Vector2.DistanceSquared(pointer, item.Position) <= item.Radius * item.Radius)
                return item;
        }

        return null;
    }

    private MinigameDropZone? FindMatchingZone(MinigameDraggable item)
    {
        MinigameDropZone? best = null;
        var bestDistSq = float.MaxValue;

        foreach (var zone in Zones)
        {
            if (zone.Occupied)
                continue;
            if (zone.AcceptedTag != null && zone.AcceptedTag != item.Tag)
                continue;

            var maxDist = zone.Radius + item.Radius * 0.5f;
            var distSq = Vector2.DistanceSquared(item.Position, zone.Position);
            if (distSq <= maxDist * maxDist && distSq < bestDistSq)
            {
                best = zone;
                bestDistSq = distSq;
            }
        }

        return best;
    }
}

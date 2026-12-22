using System.Numerics;

namespace Content.Shared._Forge.Minigames;

/// <summary>
/// Generic 2D grid container for tile-based minigames (Snake, Tetris, Minesweeper, Pipes, Match-3, Circuit puzzles).
/// </summary>
public sealed class MinigameGrid<T>
{
    private static readonly (int Dx, int Dy)[] FourDirs =
    {
        (1, 0),
        (-1, 0),
        (0, 1),
        (0, -1),
    };

    private static readonly (int Dx, int Dy)[] EightDirs =
    {
        (1, 0),
        (-1, 0),
        (0, 1),
        (0, -1),
        (1, 1),
        (1, -1),
        (-1, 1),
        (-1, -1),
    };

    private readonly T[] _cells;

    public int Width { get; }
    public int Height { get; }

    public MinigameGrid(int width, int height)
    {
        if (width <= 0)
            throw new ArgumentOutOfRangeException(nameof(width));
        if (height <= 0)
            throw new ArgumentOutOfRangeException(nameof(height));

        Width = width;
        Height = height;
        _cells = new T[width * height];
    }

    public T this[int x, int y]
    {
        get => _cells[y * Width + x];
        set => _cells[y * Width + x] = value;
    }

    public T this[Vector2i cell]
    {
        get => _cells[cell.Y * Width + cell.X];
        set => _cells[cell.Y * Width + cell.X] = value;
    }

    public bool InBounds(int x, int y)
    {
        return x >= 0 && y >= 0 && x < Width && y < Height;
    }

    public bool InBounds(Vector2i cell)
    {
        return InBounds(cell.X, cell.Y);
    }

    public void Clear()
    {
        Array.Clear(_cells);
    }

    public void Fill(T value)
    {
        Array.Fill(_cells, value);
    }

    public bool TryGet(int x, int y, out T value)
    {
        if (!InBounds(x, y))
        {
            value = default!;
            return false;
        }

        value = _cells[y * Width + x];
        return true;
    }

    public IEnumerable<Vector2i> Neighbors4(int x, int y)
    {
        foreach (var (dx, dy) in FourDirs)
        {
            var nx = x + dx;
            var ny = y + dy;
            if (InBounds(nx, ny))
                yield return new Vector2i(nx, ny);
        }
    }

    public IEnumerable<Vector2i> Neighbors8(int x, int y)
    {
        foreach (var (dx, dy) in EightDirs)
        {
            var nx = x + dx;
            var ny = y + dy;
            if (InBounds(nx, ny))
                yield return new Vector2i(nx, ny);
        }
    }

    /// <summary>
    /// Collects all 4-connected cells reachable from (<paramref name="startX"/>, <paramref name="startY"/>)
    /// that satisfy <paramref name="predicate"/>.
    /// </summary>
    public List<Vector2i> FloodFill(int startX, int startY, Func<int, int, T, bool> predicate)
    {
        var result = new List<Vector2i>();
        if (!InBounds(startX, startY) || !predicate(startX, startY, this[startX, startY]))
            return result;

        var visited = new bool[_cells.Length];
        var queue = new Queue<Vector2i>();
        var start = new Vector2i(startX, startY);
        visited[startY * Width + startX] = true;
        queue.Enqueue(start);

        while (queue.Count > 0)
        {
            var cur = queue.Dequeue();
            result.Add(cur);

            for (var i = 0; i < FourDirs.Length; i++)
            {
                var nx = cur.X + FourDirs[i].Dx;
                var ny = cur.Y + FourDirs[i].Dy;
                if (!InBounds(nx, ny))
                    continue;

                var idx = ny * Width + nx;
                if (visited[idx])
                    continue;

                if (!predicate(nx, ny, _cells[idx]))
                    continue;

                visited[idx] = true;
                queue.Enqueue(new Vector2i(nx, ny));
            }
        }

        return result;
    }

    public Vector2 CellToPosition(int x, int y, Vector2 origin, Vector2 cellSize)
    {
        return new Vector2(origin.X + x * cellSize.X, origin.Y + y * cellSize.Y);
    }

    public bool TryPositionToCell(Vector2 pos, Vector2 origin, Vector2 cellSize, out Vector2i cell)
    {
        if (cellSize.X <= 1e-6f || cellSize.Y <= 1e-6f)
        {
            cell = default;
            return false;
        }

        var cx = (int) MathF.Floor((pos.X - origin.X) / cellSize.X);
        var cy = (int) MathF.Floor((pos.Y - origin.Y) / cellSize.Y);
        cell = new Vector2i(cx, cy);
        return InBounds(cx, cy);
    }
}

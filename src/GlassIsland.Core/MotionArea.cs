namespace GlassIsland.Core;

public sealed class MotionArea
{
    readonly int _columns;
    readonly int _rows;
    readonly byte[] _previous;
    readonly bool[] _changed;
    bool _hasPrevious;
    public bool Any { get; private set; }

    public MotionArea(int columns, int rows)
    {
        if (columns <= 0 || rows <= 0) throw new ArgumentOutOfRangeException();
        _columns = columns;
        _rows = rows;
        _previous = new byte[columns * rows];
        _changed = new bool[columns * rows];
    }

    public void Add(ReadOnlySpan<byte> luma)
    {
        if (luma.Length != _previous.Length) throw new ArgumentException("Frame size does not match.", nameof(luma));
        if (_hasPrevious)
            for (int i = 0; i < luma.Length; i++)
                if (Math.Abs(luma[i] - _previous[i]) > 6) _changed[i] = true;
        luma.CopyTo(_previous);
        _hasPrevious = true;
        Any = _changed.Any(value => value);
    }

    public (int Left, int Top, int Right, int Bottom)? Box((int Left, int Top, int Right, int Bottom) within)
    {
        var bounds = (Left: Math.Clamp(within.Left, 0, _columns), Top: Math.Clamp(within.Top, 0, _rows),
            Right: Math.Clamp(within.Right, 0, _columns), Bottom: Math.Clamp(within.Bottom, 0, _rows));
        var visited = new bool[_changed.Length];
        (int Left, int Top, int Right, int Bottom)? best = null;
        long bestArea = 0;
        for (int y = bounds.Top; y < bounds.Bottom; y++)
            for (int x = bounds.Left; x < bounds.Right; x++)
            {
                int start = y * _columns + x;
                if (!_changed[start] || visited[start]) continue;
                var queue = new Queue<(int X, int Y)>();
                queue.Enqueue((x, y)); visited[start] = true;
                int left = x, right = x + 1, top = y, bottom = y + 1;
                while (queue.Count > 0)
                {
                    var cell = queue.Dequeue();
                    left = Math.Min(left, cell.X); right = Math.Max(right, cell.X + 1);
                    top = Math.Min(top, cell.Y); bottom = Math.Max(bottom, cell.Y + 1);
                    for (int ny = Math.Max(bounds.Top, cell.Y - 2); ny <= Math.Min(bounds.Bottom - 1, cell.Y + 2); ny++)
                        for (int nx = Math.Max(bounds.Left, cell.X - 2); nx <= Math.Min(bounds.Right - 1, cell.X + 2); nx++)
                        {
                            int index = ny * _columns + nx;
                            if (_changed[index] && !visited[index]) { visited[index] = true; queue.Enqueue((nx, ny)); }
                        }
                }
                long area = (long)(right - left) * (bottom - top);
                if (area > bestArea) { bestArea = area; best = (left, top, right, bottom); }
            }
        return best;
    }
}

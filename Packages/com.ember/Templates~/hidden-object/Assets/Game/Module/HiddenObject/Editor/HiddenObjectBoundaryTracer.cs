using System;
using System.Collections.Generic;

namespace Game.HiddenObject.Editor
{
    /// <summary>以占用格在左的有向单位边构造简单环。方向依次为右、上、左、下。</summary>
    internal sealed class HiddenObjectBoundaryTracer
    {
        private readonly int _stride;
        private readonly int _height;
        private readonly int[] _offset;
        private readonly Dictionary<int, int> _outgoing = new();
        private readonly Dictionary<int, int> _incoming = new();
        private int _edges;

        internal HiddenObjectBoundaryTracer(int width, int height)
        {
            _stride = width + 1;
            _height = height;
            _offset = new[] { 1, _stride, -1, -_stride };
        }

        private InvalidOperationException Error(int key, string reason)
            => new($"追踪 ({key % _stride},{key / _stride}) {reason}");

        internal void Edge(int x, int y, int direction)
        {
            int a = y * _stride + x;
            if (x < 0 || x >= _stride || y < 0 || y > _height || direction < 0 || direction > 3 ||
                direction == 0 && x == _stride - 1 || direction == 2 && x == 0 ||
                direction == 1 && y == _height || direction == 3 && y == 0)
                throw Error(a, "边越界或方向非法");
            int b = a + _offset[direction];
            _outgoing.TryGetValue(a, out int from);
            _outgoing.TryGetValue(b, out int reverse);
            if ((from & (1 << direction)) != 0 || (reverse & (1 << (direction ^ 2))) != 0)
                throw Error(a, "重复或反向重合边");
            if (++_edges > 65536) throw Error(a, "边界边数超过65536");
            _incoming.TryGetValue(b, out int to);
            _outgoing[a] = from | (1 << direction);
            _incoming[b] = to | (1 << direction);
        }

        internal static List<int[]> Trace(bool[] occupied, int width, int height)
        {
            var tracer = new HiddenObjectBoundaryTracer(width, height);
            bool At(int x, int y) => x >= 0 && y >= 0 && x < width && y < height && occupied[y * width + x];
            int cells = 0;
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                if (!At(x, y)) continue;
                cells++;
                if (!At(x, y - 1)) tracer.Edge(x, y, 0);
                if (!At(x + 1, y)) tracer.Edge(x + 1, y, 1);
                if (!At(x, y + 1)) tracer.Edge(x + 1, y + 1, 2);
                if (!At(x - 1, y)) tracer.Edge(x, y + 1, 3);
            }
            return tracer.Rings(cells);
        }

        private static bool Single(int mask) => mask != 0 && (mask & (mask - 1)) == 0;

        internal List<int[]> Rings(int cells)
        {
            var starts = new List<int>(_outgoing.Keys);
            starts.Sort();
            foreach (int key in starts)
            {
                int outgoing = _outgoing[key];
                if (!_incoming.TryGetValue(key, out int incoming)) throw Error(key, "边界未闭合");
                if (Single(incoming) && Single(outgoing)) continue;
                if (incoming == 5 && outgoing == 10 || incoming == 10 && outgoing == 5) continue;
                throw Error(key, "非法出入度");
            }

            var rings = new List<int[]>();
            var remaining = new Dictionary<int, int>(_outgoing);
            var path = new List<int>();
            var index = new Dictionary<int, int>();
            int budget = 4 * (_stride - 1) * _height, consumed = 0;
            long sum = 0;
            foreach (int start in starts)
            for (int first = 0; first < 4; first++)
            {
                if ((remaining[start] & (1 << first)) == 0) continue;
                int current = start, direction = first;
                path.Add(start);
                index.Add(start, 0);
                do
                {
                    int bit = 1 << direction;
                    if (--budget < 0 || (remaining[current] & bit) == 0)
                        throw Error(current, "步数超限或重复消费");
                    remaining[current] ^= bit;
                    consumed++;
                    current += _offset[direction];
                    if (!_outgoing.TryGetValue(current, out int mask)) throw Error(current, "边界未闭合");
                    // 棋盘格共点按入向左转。配对独立于消费顺序，构成边的置换。
                    direction = Single(mask) ? (mask == 1 ? 0 : mask == 2 ? 1 : mask == 4 ? 2 : 3)
                                             : (direction + 1) % 4;
                    if (!index.TryGetValue(current, out int begin))
                    {
                        index.Add(current, path.Count);
                        path.Add(current);
                        continue;
                    }

                    // 截出闭合后缀，保留接点，继续沿原置换行走。
                    long area = 0;
                    int b = current;
                    for (int i = path.Count - 1; i >= begin; i--)
                    {
                        int a = path[i];
                        area += (long)(a % _stride) * (b / _stride) - (long)(a / _stride) * (b % _stride);
                        if (i > begin) index.Remove(a);
                        b = a;
                    }
                    if (area == 0) throw Error(current, "退化环");
                    sum += area;
                    if (area > 0)
                    {
                        if (rings.Count == 16) throw Error(current, "外环达到17，限制16");
                        var ring = new int[path.Count - begin];
                        path.CopyTo(begin, ring, 0, ring.Length);
                        rings.Add(ring);
                    }
                    path.RemoveRange(begin + 1, path.Count - begin - 1);
                } while (current != start || direction != first);
                if (path.Count != 1) throw Error(start, "路径未闭合");
                path.Clear();
                index.Remove(start);
            }
            if (consumed != _edges || sum != 2L * cells)
                throw new InvalidOperationException($"追踪不完整，边 {consumed}/{_edges}，倍面积 {sum}/{2L * cells}");
            return rings;
        }
    }
}

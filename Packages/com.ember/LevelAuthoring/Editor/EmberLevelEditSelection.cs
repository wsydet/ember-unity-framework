using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    internal static class Selection
    {
        #region 内部方法
        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        private static bool Intersects(Vector2 a, Vector2 b, Rect box)
        {
            float min = 0, max = 1;
            for (int i = 0; i < 2; i++)
            {
                float delta = b[i] - a[i];
                if (delta == 0)
                {
                    if (a[i] < box.min[i] || a[i] > box.max[i]) return false;
                    continue;
                }
                float t = (box.min[i] - a[i]) / delta, u = (box.max[i] - a[i]) / delta;
                min = Mathf.Max(min, Mathf.Min(t, u));
                max = Mathf.Min(max, Mathf.Max(t, u));
            }
            return min <= max;
        }

        // 半平面裁切后按有向面积计算，只有接触边界的格面积为零。
        private static double Area(Contour path, Vector2Int cell)
        {
            var points = path.points.ToList();
            for (int edge = 0; edge < 4 && points.Count > 0; edge++)
            {
                int axis = edge / 2;
                float sign = edge % 2 == 0 ? 1 : -1;
                float bound = cell[axis] + edge % 2;
                var clipped = new List<Vector2>();
                var a = points.Last();
                foreach (var b in points)
                {
                    bool inside = (b[axis] - bound) * sign >= 0;
                    if (inside != ((a[axis] - bound) * sign >= 0))
                    {
                        Vector2 p = a + (b - a) * ((bound - a[axis]) / (b[axis] - a[axis]));
                        p[axis] = bound;
                        clipped.Add(p);
                    }
                    if (inside) clipped.Add(b);
                    a = b;
                }
                points = clipped;
            }
            double sum = 0;
            for (int i = 2; i < points.Count; i++)
                sum += Cross(points[i - 1] - points[0], points[i] - points[0]);
            return Math.Abs(sum) * (path.hole ? -1 : 1);
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        // 先按整个 owner 确定主判定，再测试局部命中。主段失活或落在间隙都不回退图框。
        internal static HashSet<string> PrimaryOwners(IEnumerable<Shape> shapes) =>
            shapes.Where(s=>s.primary && !s.observation && !s.visual).Select(s=>s.ownerId).ToHashSet();

        internal static bool Matches(Shape shape,ViewContext view,HashSet<string> primary)
        {
            if (!string.IsNullOrEmpty(view.purpose) && view.purpose!=shape.purpose) return false;
            if (view.query==ShapeQuery.Inspect) return true;
            if (shape.observation) return false;
            if (view.query==ShapeQuery.Visual) return shape.visual;
            if (primary.Contains(shape.ownerId)) return shape.primary && !shape.visual;
            return view.query==ShapeQuery.Default || view.query==ShapeQuery.Gameplay && !shape.visual;
        }

        internal static bool Visible(string layer,Scope scope) =>
            string.IsNullOrEmpty(scope.solo) ? !scope.hidden.Contains(layer) : scope.solo==layer;

        internal static bool Hits(Shape shape, Rect box, float tolerance)
        {
            if (shape.marker || shape.inactive) return false;
            bool inside = false;
            foreach (var path in shape.paths)
            {
                var points = path.points;
                var area = path.open ? Rect.MinMaxRect(box.xMin - tolerance, box.yMin - tolerance,
                    box.xMax + tolerance, box.yMax + tolerance) : box;
                for (int i = path.open ? 1 : 0; i < points.Length; i++)
                {
                    var a = points[i == 0 ? points.Length - 1 : i - 1];
                    var b = points[i];
                    if (Intersects(a, b, area)) return true;
                    var p = box.center;
                    if (!path.open && (a.y > p.y) != (b.y > p.y)
                        && p.x < a.x + (b.x - a.x) * (p.y - a.y) / (b.y - a.y)) inside = !inside;
                }
            }
            return inside;
        }

        internal static IEnumerable<Vector2Int> Footprint(Shape shape)
        {
            if (shape.marker) yield break;
            var all = shape.paths.SelectMany(c => c.points).ToArray();
            var min = Vector2Int.FloorToInt(all.Aggregate(Vector2.Min));
            var max = Vector2Int.CeilToInt(all.Aggregate(Vector2.Max));
            if ((long)(max.x - min.x + 1) * (max.y - min.y + 1) > 1000000)
                throw new InvalidDataException("轮廓范围过大 " + shape.ownerId);
            for (int x = min.x; x < max.x; x++)
            for (int y = min.y; y < max.y; y++)
            {
                var cell = new Vector2Int(x, y);
                if (shape.paths.Where(c => !c.open).Sum(c => Area(c, cell)) > 0) yield return cell;
            }
            foreach (var path in shape.paths.Where(c => c.open))
            for (int i = 1; i < path.points.Length; i++)
            {
                var a = path.points[i - 1];
                var b = path.points[i];
                for (int x = Mathf.FloorToInt(Mathf.Min(a.x,b.x)); x <= Mathf.FloorToInt(Mathf.Max(a.x,b.x)); x++)
                for (int y = Mathf.FloorToInt(Mathf.Min(a.y,b.y)); y <= Mathf.FloorToInt(Mathf.Max(a.y,b.y)); y++)
                    if (Intersects(a,b,new Rect(x,y,1,1))) yield return new Vector2Int(x,y);
            }
        }

        internal static string Reason(Document doc, Part part, Scope scope, Protection protection)
        {
            var layer = doc.layers.Single(l => l.id == part.layerId);
            if (!string.IsNullOrEmpty(layer.readOnlyReason)) return layer.readOnlyReason;
            if (!string.IsNullOrEmpty(part.opaque)) return "未知类型 " + part.kind;
            if (!scope.Includes(layer.id)) return "层未选中或不可见 " + layer.id;
            foreach (var locks in new Protection[] { scope, protection })
            {
                if (!string.IsNullOrEmpty(locks.reason)) return locks.reason;
                if (locks.layers.Contains(layer.id)) return "锁层 " + layer.id;
                if (locks.members.Contains(part.id)) return "锁成员 " + part.id;
            }
            return null;
        }

        internal static void Move(Document doc, Command intent, Scope scope)
        {
            var selected = intent.ids.ToHashSet();
            bool linked = scope.linked && scope.mode != SelectionMode.Single;
            var ids = doc.parts.Select(p => p.id).ToHashSet();
            if (selected.Count == 0 || !selected.IsSubsetOf(ids)) throw new InvalidDataException("成员缺失");
            if (linked)
            {
                if (intent.cellIds.Length > 0) throw new InvalidOperationException("联动需选择完整成员");
                int count;
                do
                {
                    count = selected.Count;
                    foreach (var group in doc.groups)
                        if (group.members.Any(selected.Contains)) selected.UnionWith(group.members);
                    foreach (var p in doc.parts)
                    foreach (var b in p.bindings.Where(b => b.follow && b.required))
                        if (selected.Contains(p.id) || selected.Contains(b.ownerId))
                        {
                            selected.Add(p.id);
                            selected.Add(b.ownerId);
                        }
                } while (count != selected.Count);
            }

            Vector2 delta = intent.to - intent.from;
            if (intent.snap > 0) delta = (Vector2)Vector2Int.RoundToInt(delta / intent.snap) * intent.snap;
            if (selected.Any(id => doc.Get(id).cells.Length != 0))
                delta = Vector2Int.RoundToInt(delta);
            var cells = intent.cellIds.ToHashSet();
            foreach (var id in selected)
            {
                var p = doc.Get(id);
                if (intent.cellIds.Length == 0) p.anchor += delta;
                foreach (var c in p.cells)
                    if (intent.cellIds.Length == 0 || cells.Remove(c.id)) c.position += Vector2Int.RoundToInt(delta);
            }
            if (cells.Count > 0) throw new InvalidDataException("所选格已失效");
            if (intent.cellIds.Length == 0)
                foreach (var g in doc.groups.Where(g => g.members.All(selected.Contains))) g.pivot += delta;
        }
        #endregion
    }
}

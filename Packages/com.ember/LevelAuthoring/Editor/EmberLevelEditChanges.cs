using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    internal static class Changes
    {
        #region 内部方法
        private static void Require(bool ok, string error)
        {
            if (!ok) throw new InvalidDataException(error);
        }

        private static void Unique(IEnumerable<string> ids)
        {
            var found = new HashSet<string>();
            foreach (string id in ids) Require(!string.IsNullOrWhiteSpace(id) && found.Add(id), "身份缺失或重复 " + id);
        }

        private static bool Valid(Vector2 point) => Mathf.Abs(point.x) <= 1000000 && Mathf.Abs(point.y) <= 1000000;

        private static void Matrix(Matrix4x4 m)
        {
            Require(Mathf.Abs(m.determinant) > 1e-8f, "不可逆变换");
            for (int i = 0; i < 16; i++) Require(Mathf.Abs(m[i]) <= 1000000, "非法矩阵");
            var v = new Vector3(1, 1, 0);
            Require((m.inverse.MultiplyPoint3x4(m.MultiplyPoint3x4(v)) - v).sqrMagnitude < .00001f, "变换往返误差");
        }

        private static Dictionary<string,Cell> Cells(Part part) =>
            part == null ? new() : part.cells.ToDictionary(c => c.id);

        private static IEnumerable<Address> Occupied(Document doc) =>
            doc.parts.SelectMany(p => p.cells.Select(c => new Address(p.layerId, c.position)));

        private static void CheckShapes(Document doc, Shape[] shapes)
        {
            var ids = new HashSet<(string,string)>();
            foreach (var s in shapes)
            {
                var owner = doc.Get(s.ownerId);
                Require(!string.IsNullOrEmpty(s.id) && ids.Add((s.ownerId,s.id)), "形状身份冲突 " + s.id);
                Require(string.IsNullOrEmpty(s.cellId) || owner.cells.Any(c => c.id == s.cellId), "形状格缺失");
                Require(s.marker || s.paths.Length > 0 && s.paths.All(p =>
                    p.points.Length >= (p.open ? 2 : 3) && p.points.All(Valid)), "无效轮廓 " + s.id);
            }
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        internal static void Validate(Document doc)
        {
            Require(Valid(doc.size) && doc.size.x > 0 && doc.size.y > 0 && Valid(doc.core.min) && Valid(doc.core.max), "房间尺寸无效");
            Matrix(doc.localToWorld);
            Matrix(doc.localToGrid);
            Unique(doc.layers.Select(l => l.id));
            Unique(doc.properties.Select(f => f.id));
            Unique(doc.parts.Select(p => p.id));
            Unique(doc.groups.Select(g => g.id));
            Unique(doc.parts.SelectMany(p => p.cells.Select(c => c.id)));
            var byId = doc.parts.ToDictionary(p => p.id);
            var layers = doc.layers.Select(l => l.id).ToHashSet();
            var seen = new HashSet<string>();
            var visiting = new HashSet<string>();
            void Visit(Part part)
            {
                if (seen.Contains(part.id)) return;
                Require(visiting.Add(part.id), "跟随环 " + part.id);
                foreach (var b in part.bindings)
                {
                    Matrix(b.transform);
                    bool exists = byId.TryGetValue(b.ownerId, out var owner);
                    Require(exists || !b.required, "绑定对象缺失 " + b.ownerId);
                    if (exists && b.follow) Visit(owner);
                }
                visiting.Remove(part.id);
                seen.Add(part.id);
            }
            foreach (var p in doc.parts)
            {
                Require(layers.Contains(p.layerId) && !string.IsNullOrWhiteSpace(p.kind) && p.version > 0, "层或类型无效 " + p.id);
                Require(Valid(p.anchor) && Valid(p.size) && p.size.x >= 0 && p.size.y >= 0 && Valid(p.visualOffset)
                    && Valid(p.clip.min) && Valid(p.clip.max) && p.path.All(Valid), "非法坐标 " + p.id);
                Matrix(p.transform);
                Unique(p.fields.Select(f => f.id));
                Unique(p.bindings.Select(b => b.id));
                Visit(p);
                foreach (var c in p.cells)
                {
                    Matrix(c.transform);
                    Require(Valid(c.position) && Valid(c.clip.min) && Valid(c.clip.max), "非法格 " + c.id);
                }
            }
            foreach (var g in doc.groups)
            {
                Unique(g.members);
                Require(Valid(g.pivot) && g.members.Length > 0 && g.members.All(byId.ContainsKey), "组成员缺失 " + g.id);
            }
            foreach (var clash in doc.parts.SelectMany(p => p.cells.Select(c =>
                (key:new Address(p.layerId, c.position), c.id))).GroupBy(t => t.key))
                Require(clash.Count() == 1, "格冲突 " + clash.Key + " " + string.Join(",",clash.Select(c => c.id)));
        }

        // 绑定变化需要旧、新目标的许可，目标本身不因此成为重建或写回的成员。
        internal static HashSet<string> BindingTargets(Document before,Document after)
        {
            var targets=new HashSet<string>();
            void Collect(Document side,Document other)
            {
                var others=other.parts.ToDictionary(p=>p.id);
                foreach (var p in side.parts.Where(p=>p.bindings.Length>0))
                foreach (var b in p.bindings)
                    if (!others.TryGetValue(p.id,out var peer) || !peer.bindings.Any(x=>x.id==b.id && Codec.Equal(x,b)))
                        targets.Add(b.ownerId);
            }
            Collect(before,after);
            Collect(after,before);
            return targets;
        }

        internal static Impact Inspect(IEmberLevelEditProvider provider, RoomKey key, Scope scope,
            Document live, Document before, Document after, bool applying, bool visualOnly = false,string slot="main")
        {
            Validate(before);
            Validate(after);
            var context = new EmberObjectContext(provider,key,slot);
            var protection = context.Protection();
            Require(string.IsNullOrEmpty(protection.reason), protection.reason);
            Require(Codec.Equal(before.layers,after.layers), "不能通过草稿变更层权限或用途");
            var rules = context.Rules();
            var resolved = after.Copy();
            foreach (var rule in rules) rule.Resolve(resolved);
            Require(Codec.Equal(resolved,after), "规则输出已变化，请重新生成候选");
            var impact = new Impact
            {
                oldShapes = context.Shapes(before.Copy(), new ViewContext()),
                newShapes = context.Shapes(after.Copy(), new ViewContext())
            };
            CheckShapes(before, impact.oldShapes);
            CheckShapes(after, impact.newShapes);
            var targets=BindingTargets(before,after);
            if (context.Fragments!=null)
            {
                EmberFragmentPlacement.CheckOrigins(before,after);
                EmberFragmentPlacement.ReferenceTargets(context.Fragments,before,after,targets);
                EmberFragmentPlacement.ReferenceTargets(context.Fragments,after,before,targets);
            }
            void CheckTargets(Document d,Shape[] shapes)
            {
                foreach (var p in d.parts.Where(x=>targets.Contains(x.id)))
                {
                    var reason=Selection.Reason(live,p,scope,protection) ?? Selection.Reason(d,p,scope,protection)
                        ?? context.Error(p,d);
                    Require(reason==null,"关联目标 "+p.id+" "+reason);
                    var footprint=shapes.Where(h=>h.ownerId==p.id).SelectMany(Selection.Footprint)
                        .Concat(p.cells.Select(c=>c.position)).Append(p.SelectionCell);
                    foreach (var cell in footprint)
                    {
                        var address=new Address(p.layerId,cell);
                        Require(!scope.cells.Contains(address) && !protection.cells.Contains(address),
                            "关联目标 "+p.id+" 锁格 "+address);
                    }
                }
            }
            CheckTargets(before,impact.oldShapes);
            CheckTargets(after,impact.newShapes);
            var members = new HashSet<string>();
            var writes = new HashSet<Address>();
            var reads = new HashSet<Address>();
            var warnings = new List<string>();
            var groups = before.groups.Concat(after.groups).GroupBy(g => g.id)
                .Where(g => g.Count() != 2 || !Codec.Equal(g.First(),g.Last()))
                .SelectMany(g => g.SelectMany(x => x.members)).ToHashSet();
            bool resized = before.size != after.size;
            if (visualOnly)
            {
                // 完整文档投影避免新增字段或未进入成员循环的改动漏检。
                var projection = before.Copy();
                foreach (var part in projection.parts)
                {
                    var changed = after.Get(part.id);
                    part.variant = changed.variant;
                    part.visualKey = changed.visualKey;
                    part.visualOffset = changed.visualOffset;
                }
                Require(Codec.Equal(projection,after), "仅允许修改表现键、变体或偏移");
            }
            var old = before.parts.ToDictionary(p => p.id);
            var next = after.parts.ToDictionary(p => p.id);
            foreach (var id in old.Keys.Union(next.Keys))
            {
                old.TryGetValue(id, out var a);
                next.TryGetValue(id, out var b);
                var shapesA = impact.oldShapes.Where(s => s.ownerId == id).ToArray();
                var shapesB = impact.newShapes.Where(s => s.ownerId == id).ToArray();
                if (Codec.Equal(a,b) && !groups.Contains(id) && Codec.Equal(shapesA,shapesB)) continue;
                members.Add(id);
                if (visualOnly)
                {
                    Require(Codec.Equal(shapesA.Where(s => !s.visual).ToArray(),
                        shapesB.Where(s => !s.visual).ToArray()), "表现命令改变判定 " + id);
                }
                var left = Cells(a);
                var right = Cells(b);
                bool structural = a == null || b == null || groups.Contains(id);
                if (!structural)
                {
                    var copy = Codec.Copy(a);
                    copy.cells = b.cells;
                    structural = !Codec.Equal(copy,b);
                }
                foreach (var cellId in left.Keys.Intersect(right.Keys))
                {
                    var x = left[cellId];
                    var y = right[cellId];
                    if (!string.IsNullOrEmpty(x.manual) && x.connections != y.connections)
                        warnings.Add($"手工片邻接变化 {cellId} {x.position} → {y.position}");
                }
                void InspectSide(Document doc, Part p, Dictionary<string,Cell> other, Shape[] shapes, Shape[] opposite)
                {
                    if (p == null) return;
                    string reason = Selection.Reason(live,p,scope,protection) ?? Selection.Reason(doc,p,scope,protection);
                    Require(reason == null, id + " " + reason);
                    var changed = new HashSet<string>();
                    foreach (var c in p.cells)
                    {
                        if (!structural && other.TryGetValue(c.id,out var peer) && Codec.Equal(c,peer)) continue;
                        changed.Add(c.id);
                        writes.Add(new Address(p.layerId,c.position));
                        for (int x = -1; x <= 1; x++)
                        for (int y = -1; y <= 1; y++)
                            reads.Add(new Address(p.layerId,c.position + new Vector2Int(x,y)));
                    }
                    foreach (var s in shapes)
                    {
                        if (!structural && !changed.Contains(s.cellId) && opposite.Any(t => t.id == s.id && Codec.Equal(t,s))) continue;
                        foreach (var cell in Selection.Footprint(s)) writes.Add(new Address(p.layerId,cell));
                    }
                    if (p.cells.Length == 0 && structural)
                    {
                        writes.Add(new Address(p.layerId,p.SelectionCell));
                        if (p.size != Vector2.zero)
                        {
                            var min = p.anchor;
                            var max = p.anchor + p.size;
                            var rect = new Shape {paths = new[] {new Contour {points = new[] {
                                min,new Vector2(max.x,min.y),max,new Vector2(min.x,max.y)}}}};
                            foreach (var cell in Selection.Footprint(rect)) writes.Add(new Address(p.layerId,cell));
                        }
                    }
                }
                InspectSide(before,a,right,shapesA,shapesB);
                InspectSide(after,b,left,shapesB,shapesA);
            }
            impact.members = members.ToArray();
            impact.reads = reads.ToArray();
            impact.writes = writes.ToArray();
            impact.added = Occupied(after).Except(Occupied(before)).ToArray();
            impact.removed = Occupied(before).Except(Occupied(after)).ToArray();
            impact.warnings = warnings.ToArray();
            foreach (var rule in rules) rule.Evaluate(before.Copy(), after.Copy(), impact);
            if (context.Terrain!=null)
            {
                // 规则可能补入轮廓未变的间接成员。保留前置检查集，旧新两侧同样受保护。
                members.UnionWith(impact.members);
                impact.members=members.ToArray();
                foreach (var side in new[]{before,after})
                foreach (var part in side.parts.Where(p=>members.Contains(p.id)))
                {
                    var reason=Selection.Reason(live,part,scope,protection) ?? Selection.Reason(side,part,scope,protection);
                    Require(reason==null,part.id+" "+reason);
                }
            }
            context.Check(before,after,impact);
            if (applying) context.CheckProduct(after);
            writes.UnionWith(impact.writes);
            impact.writes = writes.ToArray();
            if (context.Fragments!=null) EmberFragmentPlacement.CheckScope(before,after,scope,impact);
            foreach (var address in writes)
            {
                var layer = live.layers.Single(l => l.id == address.layer);
                Require(scope.Includes(address.layer) && !scope.layers.Contains(address.layer)
                    && !protection.layers.Contains(address.layer) && string.IsNullOrEmpty(layer.readOnlyReason),
                    "层不可写 " + address.layer);
                Require(!scope.cells.Contains(address) && !protection.cells.Contains(address), "锁格 " + address);
            }
            var outside = after.parts.Where(p => p.anchor.x < 0 || p.anchor.y < 0 ||
                p.anchor.x + p.size.x > after.size.x || p.anchor.y + p.size.y > after.size.y ||
                p.cells.Any(c => c.position.x < 0 || c.position.y < 0 || c.position.x + 1 > after.size.x || c.position.y + 1 > after.size.y));
            foreach (var p in outside)
            {
                Require(resized || !members.Contains(p.id) || old.TryGetValue(p.id,out var prior) &&
                    prior.anchor == p.anchor && prior.size == p.size && Codec.Equal(prior.cells,p.cells), "越界 " + p.id);
                impact.applyBlocks = impact.applyBlocks.Append("越界 " + p.id).ToArray();
            }
            Require(!applying || impact.applyBlocks.Length == 0, string.Join(", ",impact.applyBlocks));
            return impact;
        }
        #endregion
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    public enum EmberTerrainAction { Paint, Erase, Move, Lock, Unlock, Variant, Material }

    [Serializable]
    public sealed class EmberTerrainStroke
    {
        public EmberTerrainAction action;
        public string owner, material, manual, rule;
        public int seed;
        public Vector2Int delta;
        public Vector2Int[] points={};
        public string[] selected={};

        public Command Set(Command command)
        {
            command.kind=EmberTerrainProjection.COMMAND;
            command.payload=Codec.Json(this);
            return command;
        }
    }

    public sealed partial class EmberTerrainProjection
    {
        #region 内部参数
        internal const string COMMAND="ember.terrain.stroke.v1";
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private void Edit(Document d,Command command)
        {
            var stroke=Codec.Parse<EmberTerrainStroke>(command.payload);
            var part=d.Get(stroke.owner);
            if (!Policy.Owns(part)) throw new InvalidDataException("非地形成员 "+part.id);
            var selected=stroke.selected.ToHashSet();
            if (stroke.action==EmberTerrainAction.Paint)
            {
                if (string.IsNullOrWhiteSpace(stroke.material) || stroke.points.Length==0)
                    throw new InvalidDataException("未选择材质或格子");
                part.cells=part.cells.Concat(stroke.points.Distinct().Select((point,i)=>new Cell {
                    id=command.operationId+"/"+i,position=point,material=stroke.material,rule=stroke.rule,seed=stroke.seed})).ToArray();
                return;
            }
            var cells=part.cells.Where(c=>selected.Contains(c.id)).ToArray();
            if (cells.Length==0 || cells.Length!=selected.Count) throw new InvalidDataException("选格已失效");
            if (stroke.action==EmberTerrainAction.Erase)
            {
                part.cells=part.cells.Except(cells).ToArray();
                return;
            }
            foreach (var c in cells)
            {
                switch (stroke.action)
                {
                    case EmberTerrainAction.Move: c.position+=stroke.delta; break;
                    case EmberTerrainAction.Unlock: c.manual=""; break;
                    case EmberTerrainAction.Lock:
                        if (string.IsNullOrWhiteSpace(stroke.manual)) throw new InvalidDataException("请选择手工片");
                        c.manual=stroke.manual;
                        break;
                    case EmberTerrainAction.Material:
                        if (string.IsNullOrWhiteSpace(stroke.material)) throw new InvalidDataException("请选择材质");
                        c.material=stroke.material;
                        break;
                    case EmberTerrainAction.Variant: c.rule=stroke.rule; c.seed=stroke.seed; break;
                    default: throw new InvalidDataException("未知地形操作");
                }
            }
        }

        // 最后核对整个文档和所有判定。通用移动、带支撑的片段用各自命令，不能通过笔刷改组和碰撞。
        internal void Verify(Document before,Document after,Command command,Impact impact)
        {
            var expected=before.Copy();
            Edit(expected,command);
            if (!Codec.Equal(expected,after) || !Codec.Equal(impact.oldShapes.Where(h=>!h.visual).ToArray(),
                impact.newShapes.Where(h=>!h.visual).ToArray())) throw new InvalidDataException("地形笔刷改变了其他数据或判定");
        }

        private Dictionary<string,(Address address,Cell cell)> Index(Document d) =>
            d.parts.Where(Policy.Owns).SelectMany(p=>p.cells.Select(c=>(new Address(p.layerId,c.position),c)))
                .ToDictionary(pair=>pair.c.id);
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public void Expand(Document before,Command command,Document candidate)
        {
            if (command.kind==COMMAND) Edit(candidate,command);
        }

        public void Resolve(Document candidate) { }

        public void Evaluate(Document before,Document after,Impact impact)
        {
            Policy.Validate(before.Copy(),after.Copy());
            var left=Project(before);
            var right=Project(after);
            var oldIndex=Index(before);
            var newIndex=Index(after);
            var reads=impact.reads.ToHashSet();
            var writes=impact.writes.ToHashSet();
            var warnings=impact.warnings.ToList();
            var members=impact.members.ToHashSet();
            foreach (string id in left.Keys.Union(right.Keys).OrderBy(x=>x,StringComparer.Ordinal))
            {
                left.TryGetValue(id,out var a);
                right.TryGetValue(id,out var b);
                oldIndex.TryGetValue(id,out var previous);
                newIndex.TryGetValue(id,out var current);
                var (old,x)=previous;
                var (next,y)=current;
                if (a!=null && b!=null && !string.IsNullOrEmpty(x.manual) && !string.IsNullOrEmpty(y.manual) && a.mask!=b.mask)
                    warnings.Add($"手工片邻接变化 {id} {old.cell} → {next.cell} · {a.mask} → {b.mask}");
                if (Codec.Equal(x,y) && Codec.Equal(a?.shape,b?.shape)) continue;
                void Visit(Address at,Shape shape)
                {
                    members.Add(shape.ownerId);
                    writes.Add(at);
                    foreach (var pos in Selection.Footprint(shape)) writes.Add(new Address(at.layer,pos));
                    if (Codec.Equal(x,y) && old.Equals(next)) return;
                    reads.Add(at);
                    foreach (var delta in Steps) reads.Add(new Address(at.layer,at.cell+delta));
                    reads.UnionWith(Policy.Affected(before,after,at));
                }
                if (a!=null) Visit(old,a.shape);
                if (b!=null) Visit(next,b.shape);
            }
            impact.members=members.ToArray();
            impact.warnings=warnings.ToArray();
            impact.applyBlocks=impact.applyBlocks.Concat(right.Values.Select(r=>r.problem).Where(x=>x!=null)).ToArray();
            impact.reads=reads.ToArray();
            impact.writes=writes.ToArray();
        }

        /// <summary>将手工来源映射到目标房内格，ID 由调用方在手势开始固定。策略负责镜像及特殊裁切。</summary>
        public Cell Manual(Cell source,Part target,Vector2Int position,string id,bool mirrored)
        {
            if (!Policy.Owns(target) || string.IsNullOrEmpty(source.manual) || string.IsNullOrWhiteSpace(id))
                throw new InvalidDataException("手工片来源或目标无效");
            var result=Policy.MapManual(Codec.Copy(source),Codec.Copy(target),position,mirrored);
            if (string.IsNullOrWhiteSpace(result?.manual)) throw new InvalidDataException("手工片缺映射 "+source.manual);
            var copy=Codec.Copy(result);
            copy.id=id;
            copy.position=position;
            copy.seed=source.seed;
            return copy;
        }

        /// <summary>片段规则仅在 Expand 内调用。传入已展开的完整房内候选，不分配身份也不提交。保护由外层会话终检。</summary>
        public Impact Preflight(Document before,Document candidate)
        {
            var a=before.Copy();
            var b=candidate.Copy();
            Changes.Validate(a);
            Changes.Validate(b);
            var impact=new Impact();
            Evaluate(a,b,impact);
            if (impact.applyBlocks.Length!=0) throw new InvalidDataException(string.Join("、",impact.applyBlocks));
            foreach (var p in b.parts.Where(Policy.Owns))
            foreach (var c in p.cells)
                if (c.position.x<0 || c.position.y<0 || c.position.x+1>b.size.x || c.position.y+1>b.size.y)
                    throw new InvalidDataException("落位越界 "+c.position);
            return impact;
        }
        #endregion
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{

    /// <summary>同一手势复用命令与身份表。坐标和保护地址按编辑文档房内单位，外部层格偏移由适配器归一。</summary>
    public sealed class EmberFragmentPlacement : IEditRule
    {
        #region 内部参数
        private const string KIND="ember.fragment.place";
        private readonly EmberObjectContext _context;
        private EmberFragmentPolicy Policy => _context.Fragments;

        [Serializable] private sealed class Intent
        {
            public string id,hash,raw,stamp,group,placement,room,slot,operation;
            public int revision;
            public bool mirror;
            public Field[] layers,ids;
        }
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static string NewId() => Guid.NewGuid().ToString("N");

        private static bool HasOrigin(Part p) => !string.IsNullOrEmpty(p.placementId) ||
            !string.IsNullOrEmpty(p.libraryId) || !string.IsNullOrEmpty(p.blueprintId) ||
            !string.IsNullOrEmpty(p.blueprintHash) || p.blueprintRevision!=0;

        private static bool SameOrigin(Part a,Part b) => a.placementId==b.placementId &&
            a.libraryId==b.libraryId && a.blueprintId==b.blueprintId &&
            a.blueprintRevision==b.blueprintRevision && a.blueprintHash==b.blueprintHash;

        internal static Layer[] Targets(EmberFragmentPolicy policy,Layer source,Document doc) =>
            doc.layers.Where(l=>!string.IsNullOrWhiteSpace(l.role) && l.role==source.role &&
                policy.Purpose(l)==source.purpose).ToArray();

        internal static Part[] Targets(EmberFragmentPolicy policy,EmberFragment.Slot slot,Document doc) =>
            doc.parts.Where(p=>p.kind==slot.kind && p.version==slot.version && doc.layers.Any(l=>
                l.id==p.layerId && l.role==slot.role && policy.Purpose(l)==slot.purpose)).ToArray();

        private static Field[] Map(EmberFragmentPolicy policy,EmberFragment f,Document doc,Dictionary<string,string> choices)
        {
            var layers=f.layers.Select(source=>
            {
                var allowed=Targets(policy,source,doc);
                if (!choices.TryGetValue(source.id,out var target) && allowed.Length==1) target=allowed[0].id;
                if (allowed.All(l=>l.id!=target))
                    throw new InvalidDataException("需要唯一兼容层 "+source.role+" "+source.purpose);
                return new Field {id=source.id,value=target};
            }).ToArray();
            if (layers.Select(l=>l.value).Distinct().Count()!=layers.Length) throw new InvalidDataException("映射层重复");
            return layers;
        }

        private static void External(EmberFragmentPolicy policy,EmberFragment f,Document doc,Dictionary<string,string> ids)
        {
            foreach (var slot in f.external)
                if (!ids.TryGetValue(slot.id,out string target) || Targets(policy,slot,doc).All(p=>p.id!=target))
                    throw new InvalidDataException("请明确绑定 "+slot.id+" · "+slot.kind);
        }

        private Part Instantiate(Part p,Intent intent,Dictionary<string,string> layers,Dictionary<string,string> ids,
            EmberFragment f,Vector2 anchor)
        {
            var type=Policy.Type(p);
            if (EmberLevelEditSession.Playing && (!Policy.making || !type.making ||
                _context.Find(p) is { } t && !(t.reset && t.rebuild)))
                throw new InvalidOperationException("没有制作重建能力 "+p.kind);
            EmberFragmentLibrary.Remap(p,type,ids);
            p.id=ids[p.id];
            p.layerId=layers[p.layerId];
            p.libraryId=f.libraryId;
            p.blueprintId=f.id;
            p.blueprintRevision=f.revision;
            p.blueprintHash=intent.hash;
            p.placementId=intent.placement;
            if (intent.mirror)
            {
                if (type.mirror==null) throw new InvalidDataException("不支持镜像 "+p.kind);
                p.anchor.x=-p.anchor.x-p.size.x;
                p.visualOffset.x=-p.visualOffset.x;
                type.mirror(p);
            }
            p.anchor+=anchor;
            var terrain=_context.Terrain;
            if (p.cells.Length!=0 && (terrain==null || !terrain.Policy.Owns(p)))
                throw new InvalidDataException("缺少目标地形规则 "+p.kind);
            var fraction=f.reference-(Vector2)Vector2Int.FloorToInt(f.reference);
            for (int i=0;i<p.cells.Length;i++)
            {
                var c=p.cells[i];
                var delta=(Vector2)c.position-fraction;
                if (intent.mirror) delta.x=-delta.x-1;
                var point=anchor+delta;
                var pos=Vector2Int.RoundToInt(point);
                if ((point-(Vector2)pos).sqrMagnitude>1e-8f) throw new InvalidDataException("无法无损落格 "+point);
                if (!string.IsNullOrEmpty(c.manual)) p.cells[i]=terrain.Manual(c,p,pos,ids[c.id],intent.mirror);
                else
                {
                    c.id=ids[c.id];
                    c.position=pos;
                    c.resolved=c.connections="";
                }
            }
            return p;
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        internal EmberFragmentPlacement(EmberObjectContext context) { _context=context; }

        // 历史与合入可能在库离线时发生。仅凭两个快照核对，不依赖可变的组或库几何。
        internal static void CheckOrigins(Document before,Document after)
        {
            var old=before.parts.ToDictionary(p=>p.id);
            var origins=new Dictionary<string,Part>();
            foreach (var p in before.parts.Concat(after.parts).Where(HasOrigin))
            {
                if (string.IsNullOrWhiteSpace(p.placementId) || string.IsNullOrWhiteSpace(p.libraryId) ||
                    string.IsNullOrWhiteSpace(p.blueprintId) || p.blueprintRevision<1 ||
                    p.blueprintHash?.Length!=64 || !p.blueprintHash.All(Uri.IsHexDigit))
                    throw new InvalidDataException("不完整的蓝图出处 "+p.id);
                if (origins.TryGetValue(p.placementId,out var first) && !SameOrigin(first,p))
                    throw new InvalidDataException("同次放置的蓝图出处不一致 "+p.placementId);
                origins[p.placementId]=p;
            }
            foreach (var p in after.parts)
                if (old.TryGetValue(p.id,out var previous) && (HasOrigin(p) || HasOrigin(previous)) &&
                    !SameOrigin(previous,p)) throw new InvalidDataException("不可更改蓝图出处 "+p.id);
        }

        internal static void CheckCommand(Document before,Document after,Command command)
        {
            if (command.kind==KIND) return;
            var existing=before.parts.Select(p=>p.id).ToHashSet();
            if (after.parts.Any(p=>HasOrigin(p) && !existing.Contains(p.id)))
                throw new InvalidDataException("请用蓝图放置命令生成出处");
        }

        internal static void ReferenceTargets(EmberFragmentPolicy policy,Document side,Document other,HashSet<string> targets)
        {
            var peers=other.parts.ToDictionary(p=>p.id);
            var owners=side.parts.ToDictionary(p=>p.id);
            foreach (var p in side.parts)
            {
                var type=HasOrigin(p)?policy.Type(p):policy.describe(Codec.Copy(p));
                if (type==null || type.references.Length==0) continue;
                peers.TryGetValue(p.id,out var peer);
                foreach (var id in type.references)
                {
                    var field=p.fields.SingleOrDefault(f=>f.id==id);
                    if (field==null || string.IsNullOrEmpty(field.value) ||
                        !owners.TryGetValue(field.value,out var owner) ||
                        type.accepts?.Invoke(id,Codec.Copy(owner))!=true)
                        throw new InvalidDataException("关联目标缺失或不兼容 "+p.id+"/"+id);
                    if (peer==null || peer.kind!=p.kind || peer.version!=p.version ||
                        !peer.fields.Any(f=>f.id==id && Codec.Equal(f,field))) targets.Add(owner.id);
                }
            }
        }

        public static void Begin(Command command,EmberFragment f,bool mirror=false,
            Dictionary<string,string> layers=null,Dictionary<string,string> bindings=null)
        {
            var edit=command.Origin;
            var ctx=edit.FragmentContext(false);
            var policy=ctx.Fragments;
            var doc=edit.Snapshot();
            if (policy.libraryId!=f.libraryId || string.IsNullOrEmpty(command.operationId))
                throw new InvalidDataException("库或手势身份无效");
            var ids=f.parts.Select(p=>p.id).Concat(f.parts.SelectMany(p=>p.cells.Select(c=>c.id)))
                .ToDictionary(id=>id,id=>NewId());
            foreach (var s in f.external)
                if (bindings!=null && bindings.TryGetValue(s.id,out var target)) ids.Add(s.id,target);
            External(policy,f,doc,ids);
            command.kind=KIND;
            command.payload=Codec.Json(new Intent {id=f.id,revision=f.revision,hash=f.Hash,raw=f.rawHash,
                stamp=ctx.Stamp,room=Codec.Hash(ctx.Room),slot=ctx.Slot,operation=command.operationId,
                placement=NewId(),group=NewId(),mirror=mirror,layers=Map(policy,f,doc,layers??new()),
                ids=ids.Select(x=>new Field {id=x.Key,value=x.Value}).ToArray()});
        }

        public void Expand(Document before,Command command,Document candidate)
        {
            if (command.kind!=KIND) return;
            var intent=Codec.Parse<Intent>(command.payload);
            if (intent.stamp!=_context.Stamp || intent.room!=Codec.Hash(_context.Room) ||
                intent.slot!=_context.Slot || command.operationId!=intent.operation ||
                before.parts.Any(p=>p.placementId==intent.placement))
                throw new InvalidDataException("蓝图手势或依赖已失效");
            var f=EmberFragmentLibrary.Verify(Policy.libraryId,intent.id,intent.revision,intent.hash,intent.raw);
            if (before.localToGrid!=Matrix4x4.identity && f.parts.Any(p=>p.cells.Length>0))
                throw new InvalidDataException("请先把目标格与保护地址归一到房内单位格");
            var layers=intent.layers.ToDictionary(x=>x.id,x=>x.value);
            Map(Policy,f,before,layers);
            var ids=intent.ids.ToDictionary(x=>x.id,x=>x.value);
            External(Policy,f,before,ids);
            var added=f.parts.Select(p=>Instantiate(p,intent,layers,ids,f,command.to)).ToArray();
            var group=new Group {id=intent.group,pivot=command.to,members=added.Select(p=>p.id).ToArray()};
            candidate.parts=candidate.parts.Concat(added).ToArray();
            candidate.groups=candidate.groups.Append(group).ToArray();
            if (f.conditions.Length!=0)
            {
                if (Policy.validate==null || intent.mirror && Policy.mirrorConstraints==null)
                    throw new InvalidDataException("缺少约束或方向检查能力");
                if (intent.mirror) Policy.mirrorConstraints(f.conditions);
            }
            Policy.validate?.Invoke(candidate.Copy(),Codec.Copy(group),f.conditions);
            _context.Terrain?.Preflight(before,candidate);
        }

        public void Resolve(Document candidate) { }

        public void Evaluate(Document before,Document after,Impact impact)
        {
            foreach (var p in after.parts.Where(p=>!string.IsNullOrEmpty(p.placementId)))
            {
                var rect=new Rect(p.anchor,p.size);
                foreach (var other in after.parts.Where(o=>o.layerId==p.layerId && o.id!=p.id))
                    if ((impact.members.Contains(p.id) || impact.members.Contains(other.id)) &&
                        (Policy.overlap?.Invoke(Codec.Copy(p),Codec.Copy(other)) ??
                        (p.anchor==other.anchor && p.cells.Length==0 && other.cells.Length==0 ||
                        p.size.x>0 && p.size.y>0 && other.size.x>0 && other.size.y>0 &&
                        rect.Overlaps(new Rect(other.anchor,other.size)))))
                        throw new InvalidDataException("覆盖冲突 "+other.id+" "+other.anchor);
            }
            Policy.inspect?.Invoke(before,after,impact);
        }

        internal static void CheckScope(Document before,Document after,Scope scope,Impact impact)
        {
            var changed=before.parts.Concat(after.parts).Where(p=>impact.members.Contains(p.id)).ToArray();
            if (!changed.Any(p=>!string.IsNullOrEmpty(p.placementId))) return;
            var layers=changed.Select(p=>p.layerId).Concat(impact.writes.Select(w=>w.layer)).Distinct().ToArray();
            if (layers.Length>1 && !scope.linked) throw new InvalidOperationException("跨层蓝图请开启联动 "+string.Join("、",layers));
            if (layers.Any(l=>!scope.Includes(l))) throw new InvalidOperationException("蓝图层不在当前范围");
        }
        #endregion
    }
}

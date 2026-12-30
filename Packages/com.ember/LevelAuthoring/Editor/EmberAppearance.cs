using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    public interface IEmberAppearanceSource : IEmberWorkbenchSource
    {
        // 每个槽独立。Rooms 列出全部放置，reference 包括未打开的库、缓存与额外引用。
        EmberAppearanceMap Appearance(string slot);
    }

    [Serializable]
    public sealed class EmberAppearanceSelection
    {
        public string pack;
        public Field[] keys = {}, rooms = {};

        public void Choose(string variant,RoomKey room=null,string key=null)
        {
            if (room==null && key==null) { pack=variant; return; }
            var list=(room==null?keys:rooms).ToList();
            string id=room==null?key:Codec.Hash(room);
            list.RemoveAll(x=>x.id==id);
            if (!string.IsNullOrEmpty(variant)) list.Add(new Field {id=id,value=variant});
            if (room==null) keys=list.ToArray(); else rooms=list.ToArray();
        }
    }

    [Serializable]
    public sealed class EmberAppearanceHistory
    {
        public long revision;
        public int cursor;
        public EmberAppearanceSelection[] entries = {new()};
        public EmberAppearanceSelection Current => entries[cursor];
    }

    public sealed class EmberAppearanceItem
    {
        public string key, variant, revision;
        public Texture image;
        public Vector2 offset, size;
        public Rect uv = new(0,0,1,1);
        public Color tint = Color.white;
        public int order;
        public bool required;
        // 入库时填写 Inspect 的结果；未审的引用禁止挂载。
        public string[] risks;
    }

    public sealed class EmberAppearanceReference
    {
        public RoomKey room;
        public string origin, revision;
        public Part part;
    }

    public sealed class EmberAppearanceMap
    {
        public string revision, fallback, path, rawHash, incomplete;
        public EmberAppearanceHistory history = new();
        public EmberAppearanceItem[] items = {};
        public Func<RoomKey,string> chapter;
        public Func<EmberAppearanceReference[]> references;
        // 瓦片由所属规则给出实际裁切后的足迹。缺少转换时不能更换。
        public Func<Part,EmberAppearanceItem,Shape[]> cells;
        // 非格片的最终美术轮廓，含方向、裁切与偏移。返回 null 沿用单图框。
        public Func<Part,EmberAppearanceItem,Shape[]> regions;

        /// <summary>由提供者在 Appearance(slot) 中读取本槽独立文件。旧格式、坏稿留原件。</summary>
        public void ReadHistory(string relativePath)
        {
            var bytes=ApplyTransaction.Read(relativePath);
            var loaded=bytes==null?new EmberAppearanceHistory():Codec.Unpack<EmberAppearanceHistory>(bytes);
            if (loaded.cursor<0 || loaded.cursor>=loaded.entries.Length || loaded.revision<0)
                throw new InvalidDataException("表现历史或版本无效 "+relativePath);
            path=relativePath;
            history=loaded;
            rawHash=Codec.HashBytes(bytes);
        }

        internal static Contour Box(Rect r) => new() {points=new[]{r.min,new Vector2(r.xMax,r.yMin),r.max,new Vector2(r.xMin,r.yMax)}};
        public string Stamp => Codec.Hash(revision+"|"+rawHash+"|"+Codec.Hash(history)+"|"+fallback+"|"+
            string.Join("\n",items.Select(i=>i.key+"|"+i.variant+"|"+i.revision+"|"+(bool)i.image+"|"+
                (i.risks==null?"未审":string.Join("|",i.risks)))));

        public EmberAppearanceResult Resolve(RoomKey room,Part p) => ResolveBinding(room,p.visualKey,p.variant);

        // 仅在单次投影中借用，下一次重新读取映射与历史。只在实际命中时报告重复键。
        internal sealed class Projection
        {
            internal readonly ILookup<(string,string),EmberAppearanceItem> items;
            internal readonly ILookup<string,Field> keys;
            internal readonly string roomVariant;

            internal Projection(EmberAppearanceMap map,RoomKey room)
            {
                var current=map.history.Current;
                string id=Codec.Hash(room);
                roomVariant=current.rooms.SingleOrDefault(x=>x.id==id)?.value;
                keys=current.keys.ToLookup(x=>x.id);
                items=map.items.ToLookup(x=>(x.key,x.variant));
            }
        }

        public EmberAppearanceResult ResolveBinding(RoomKey room,string key,string variant=null) =>
            ResolveBinding(room,key,variant,null);

        internal EmberAppearanceResult ResolveBinding(RoomKey room,string key,string variant,Projection index)
        {
            var selection=history.Current;
            string basis="实例";
            void Try(string name,string value)
            {
                if (!string.IsNullOrEmpty(variant)) return;
                variant=value;
                basis=name;
            }
            string roomKey=index==null && selection.rooms.Length>0?Codec.Hash(room):null;
            Try("房间",index==null?selection.rooms.SingleOrDefault(x=>x.id==roomKey)?.value:index.roomVariant);
            Try("章节",chapter?.Invoke(room));
            Try("单键",index==null?selection.keys.SingleOrDefault(x=>x.id==key)?.value:index.keys[key].SingleOrDefault()?.value);
            Try("整套",selection.pack);
            Try("默认",fallback);
            var item=index==null?items.SingleOrDefault(x=>x.key==key && x.variant==variant):index.items[(key,variant)].SingleOrDefault();
            return new EmberAppearanceResult {item=item,source=basis,variant=variant,map=this};
        }
    }

    public sealed class EmberAppearanceResult
    {
        public EmberAppearanceItem item;
        public string source, variant;
        internal EmberAppearanceMap map;
        public bool Unsafe => item!=null && (item.risks==null || item.risks.Length!=0 || string.IsNullOrEmpty(item.revision) ||
            !(item.size.x>=0 && item.size.y>=0 && item.size.x<=100000 && item.size.y<=100000 &&
              Mathf.Abs(item.offset.x)<=100000 && Mathf.Abs(item.offset.y)<=100000 &&
              item.uv.width>0 && item.uv.height>0 && item.uv.xMin>=0 && item.uv.xMax<=1 && item.uv.yMin>=0 && item.uv.yMax<=1));
        public bool Required => item==null || item.required;
        public string Problem => Unsafe ? "未审或行为风险 "+string.Join("、",item.risks??Array.Empty<string>()) :
            item==null || !item.image ? "缺图 "+variant : null;
        public Rect Bounds(Part p) => new(p.anchor+p.visualOffset+(item?.offset??Vector2.zero),
            item==null || item.size==Vector2.zero ? p.size : item.size);

        internal void Apply(EmberCanvasStyle s,Part p)
        {
            s.image=Problem==null?item.image:null;
            if (Problem!=null) { s.label+=" · "+Problem; return; }
            s.bounds=Bounds(p);
            s.tint=item.tint;
            s.uv=item.uv;
            s.orderOffset=item.order;
        }

        internal Shape[] Shapes(Part p)
        {
            if (p.cells.Length>0)
            {
                if (map.cells==null) throw new InvalidDataException("未提供格片足迹 "+p.id);
                var shapes=map.cells(Codec.Copy(p),item);
                if (shapes==null || p.cells.Any(c=>!shapes.Any(s=>s.cellId==c.id)) || shapes.Any(s=>s.ownerId!=p.id || !s.visual || s.marker ||
                    !p.cells.Any(c=>c.id==s.cellId))) throw new InvalidDataException("格片足迹不完整 "+p.id);
                return shapes;
            }
            if (Problem!=null) return Array.Empty<Shape>();
            if (map.regions!=null && map.regions(p.Clone(),item) is { } regions)
            {
                if (regions.Length==0 || regions.Any(s=>s.ownerId!=p.id || !s.visual || s.marker ||
                    s.observation || s.primary || !string.IsNullOrEmpty(s.cellId)))
                    throw new InvalidDataException("美术分段无效 "+p.id);
                Changes.CheckShapes(new[]{p},regions);
                return regions;
            }
            var r=Bounds(p);
            if (!(r.width>0 && r.height>0)) throw new InvalidDataException("表现尺寸未知 "+p.id);
            return new[]{new Shape {ownerId=p.id,id="appearance",visual=true,paths=new[]{EmberAppearanceMap.Box(r)}}};
        }
    }

    public sealed class EmberAppearanceChange
    {
        public RoomKey room;
        public string origin, member, key, before, after, problem;
        public Vector2 point;
        public bool changed;
        public Address[] footprint;
    }

    public sealed class EmberAppearancePlan
    {
        public EmberAppearanceChange[] Changes { get; internal set; }
        public string Block { get; internal set; }
        public string Digest { get; internal set; }
        public EmberAppearanceMap Preview { get; internal set; }
        internal EmberLevelEditSession owner;
        internal EmberAppearanceSelection selection;
        internal int direction;
        internal string rawHash;
        internal string[] keys;
    }

    public static class EmberAppearance
    {
        #region 内部参数
        public static event Action<string,string,string[]> Invalidated;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static EmberAppearancePlan Build(EmberLevelEditSession edit,EmberAppearanceSelection selection,int direction)
        {
            var source=edit.AppearanceSource();
            var slot=edit.Slot;
            var map=source.Appearance(slot);
            var next=Codec.Copy(map.history);
            var plan=new EmberAppearancePlan {owner=edit,selection=selection==null?null:Codec.Copy(selection),direction=direction,
                rawHash=map.rawHash,Block=map.incomplete};
            if (direction==0)
            {
                next.entries=next.entries.Take(next.cursor+1).Append(Codec.Copy(selection)).ToArray();
                next.cursor++;
            }
            else next.cursor+=Math.Sign(direction);
            if (next.cursor<0 || next.cursor>=next.entries.Length || next.Current==null)
                throw new InvalidOperationException("无可用表现历史");
            next.revision=checked(next.revision+1);
            var preview=plan.Preview=new EmberAppearanceMap {history=next,items=map.items,path=map.path,
                fallback=map.fallback,chapter=map.chapter,cells=map.cells,regions=map.regions,revision=map.revision};
            var rows=new List<EmberAppearanceChange>();
            var stamps=new List<string> {map.Stamp,Codec.Hash(next),map.path};
            void Block(string message)
            {
                if (string.IsNullOrEmpty(plan.Block)) plan.Block=message;
            }
            if (string.IsNullOrWhiteSpace(map.revision) || string.IsNullOrWhiteSpace(map.path) ||
                source is not IEmberLevelRecovery recovery || !recovery.Owns(edit.Key,map.path))
                Block("没有安全写入能力，仅预览");
            if (map.references==null) Block("未提供完整库与缓存引用");
            if (map.items.Any(x=>string.IsNullOrWhiteSpace(x.key) || string.IsNullOrWhiteSpace(x.variant)) ||
                map.items.GroupBy(x=>(x.key,x.variant)).Any(g=>g.Count()!=1)) Block("表现登记无效或重复");
            if (!string.IsNullOrEmpty(next.Current.pack) && map.items.All(i=>i.variant!=next.Current.pack) ||
                next.Current.keys.Any(k=>map.items.All(i=>i.key!=k.id || i.variant!=k.value)) ||
                next.Current.rooms.Any(r=>map.items.All(i=>i.variant!=r.value))) Block("选择的表现不存在");
            void Inspect(RoomKey room,Part part,string origin,Document doc,Scope scope,Protection protection,Document live=null)
            {
                if (string.IsNullOrEmpty(part.visualKey)) return;
                var a=map.Resolve(room,part);
                var b=preview.Resolve(room,part);
                string Name(EmberAppearanceResult r) => r.source+"/"+r.variant+"@"+r.item?.revision;
                var row=new EmberAppearanceChange {room=Codec.Copy(room),origin=origin,member=part.id,key=part.visualKey,
                    point=part.anchor,before=Name(a),after=Name(b),problem=b.Problem,changed=a.variant!=b.variant};
                rows.Add(row);
                stamps.Add(Codec.Hash(room)+origin+Codec.Hash(part)+row.before+row.after+row.problem);
                if (!row.changed) return;
                if (b.Problem!=null && (b.Required || b.Unsafe)) Block(room.roomId+" "+part.id+" "+part.visualKey+" "+b.Problem);
                if (doc==null) return;
                try
                {
                    IEnumerable<Shape> ChangedArt()
                    {
                        EmberTerrainProjection Terrain(EmberAppearanceMap mapping) => source is IEmberTerrainSource
                            ? new EmberObjectContext(source,room,slot,mapping).Terrain : null;
                        var old=Terrain(map);
                        var nextTerrain=Terrain(preview);
                        bool managed=old?.Policy.Owns(part)==true;
                        if (managed!=(nextTerrain?.Policy.Owns(part)==true))
                            throw new InvalidDataException("换图改变地形归属 "+part.id);
                        if (!managed) return a.Shapes(part).Concat(b.Shapes(part));
                        if (map.cells==null || preview.cells==null) throw new InvalidDataException("未提供格片足迹 "+part.id);
                        var left=old.Project(doc.Copy());
                        var right=nextTerrain.Project(doc.Copy());
                        var changed=new List<Shape>();
                        foreach (var c in part.cells)
                        {
                            var x=left[c.id];
                            var y=right[c.id];
                            if (x.problem!=null || y.problem!=null) throw new InvalidDataException(x.problem??y.problem);
                            // Shape 含最终顶点、格身份、图键、UV 与色调。相同键仍可能切换纹理。
                            if (x.style.image==y.style.image && Codec.Equal(x.shape,y.shape)) continue;
                            changed.Add(x.shape);
                            changed.Add(y.shape);
                        }
                        row.changed=changed.Count!=0;
                        return changed;
                    }
                    row.footprint=ChangedArt().SelectMany(Selection.Footprint)
                        .Distinct().Select(c=>new Address(part.layerId,c)).ToArray();
                    stamps.Add(string.Join("|",row.footprint.Select(c=>c.ToString())));
                    if (!row.changed) return;
                    var error=Selection.Reason(live,part,scope,protection) ?? Selection.Reason(doc,part,scope,protection);
                    if (error!=null) Block(room.roomId+" "+part.id+" "+error);
                    foreach (var cell in row.footprint)
                        if (scope.cells.Contains(cell) || protection.cells.Contains(cell)) Block(room.roomId+" "+part.id+" 锁格 "+cell);
                }
                catch (Exception ex) { Block(ex.Message); }
            }

            var entries=source.Rooms;
            if (entries.Any(x=>x.key.adapterId!=edit.Key.adapterId) ||
                entries.GroupBy(x=>(Codec.Hash(x.key),x.slot)).Any(g=>g.Count()!=1))
                throw new InvalidDataException("房间登记重复或跨适配器");
            var rooms=entries.GroupBy(r=>Codec.Hash(r.key)).Select(g=>g.First().key).ToArray();
            if (!rooms.Any(r=>Codec.Equal(r,edit.Key))) Block("缺少当前放置");
            if (next.Current.rooms.Any(x=>rooms.All(r=>Codec.Hash(r)!=x.id))) Block("房间覆盖身份未知");
            plan.keys=map.items.Select(i=>i.key).Distinct().Where(k=>rooms.Any(r=>
                map.ResolveBinding(r,k).variant!=preview.ResolveBinding(r,k).variant)).ToArray();
            foreach (var room in rooms)
            {
                var context=new EmberObjectContext(source,room,slot,map);
                var candidate=new EmberObjectContext(source,room,slot,preview);
                var protection=context.Protection();
                stamps.Add(context.Stamp);
                var docs=edit.AppearanceDocuments(room,rooms,out var scope,out string stamp);
                stamps.Add(stamp+Codec.Hash(scope)+Codec.Hash(protection));
                foreach (var pair in docs)
                {
                    var d=pair.Value;
                    foreach (var part in d.parts)
                    {
                        Inspect(room,part,pair.Key,d,scope,protection,docs["来源"]);
                        if (!string.IsNullOrEmpty(part.visualKey) && rows.Last().changed && context.Error(part,d)!=null)
                            Block(room.roomId+" "+part.id+" "+context.Error(part,d));
                    }
                    if (source is IEmberContextualSource)
                    {
                        Shape[] Gameplay(EmberObjectContext c) => c.Shapes(d.Copy(),new ViewContext()).Where(h=>!h.visual).ToArray();
                        if (!Codec.Equal(Gameplay(context),Gameplay(candidate))) Block(room.roomId+" 换图改变判定");
                    }
                }
            }
            if (map.references!=null)
                foreach (var reference in map.references())
                {
                    if (string.IsNullOrEmpty(reference.revision) || !rooms.Any(r=>Codec.Equal(r,reference.room)))
                        Block("引用版本或目标不明 "+reference.origin);
                    stamps.Add(reference.revision);
                    Inspect(reference.room,reference.part,reference.origin,null,null,null);
                }
            plan.Changes=rows.ToArray();
            plan.Digest=Codec.Hash(string.Join("\n",stamps));
            return plan;
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public static EmberAppearancePlan Review(EmberLevelEditSession edit,EmberAppearanceSelection selection,int historyDirection=0) =>
            EmberLevelEditSession.Serial(()=>Build(edit,selection,historyDirection));

        public static void Confirm(EmberAppearancePlan ticket)
        {
            var edit=ticket.owner;
            var keys=EmberLevelEditSession.Serial(()=>
            {
                var p=Build(edit,ticket.selection,ticket.direction);
                if (!string.IsNullOrEmpty(p.Block) || p.Digest!=ticket.Digest)
                    throw new InvalidOperationException(p.Block ?? "表现、权限或引用已变化，请重核");
                var map=p.Preview;
                var source=edit.AppearanceSource();
                var item=ApplyTransaction.Stage(edit.Key,map.path,p.rawHash,Codec.Pack(map.history));
                ApplyTransaction.Write(edit.Key,edit.Slot,new List<ApplyTransaction.Item>{item},()=>
                {
                    var actual=source.Appearance(edit.Slot);
                    if (!Codec.Equal(actual.history,map.history)) throw new IOException("表现回读不符");
                },()=>source.Appearance(edit.Slot));
                return p.keys;
            });
            Notify(edit.Key.adapterId,edit.Slot,keys);
        }

        public static void Notify(string adapter,string slot,params string[] keys)
        {
            var listeners=Invalidated;
            if (listeners==null) return;
            foreach (Action<string,string,string[]> listener in listeners.GetInvocationList())
            {
                try { listener(adapter,slot,keys.ToArray()); }
                catch (Exception ex)
                {
                    Ember.Basic.EmberDebug.LogWarning(Ember.Basic.LogTags.CoreEditor,
                        $"表现变更通知失败，请重新打开预览 | 适配器={adapter} 槽={slot} 原因={ex.Message}");
                }
            }
        }
        #endregion
    }
}

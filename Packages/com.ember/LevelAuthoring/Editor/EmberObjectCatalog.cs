using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    /// <summary>可选的房槽重载。返回完整规则和基础形状，受管对象的形状随后由登记项接管。</summary>
    public interface IEmberContextualSource : IEmberWorkbenchSource
    {
        IEditRule[] Rules(EmberObjectContext context);
        Protection Protection(EmberObjectContext context);
        Shape[] Shapes(EmberObjectContext context,Document document,ViewContext view);
        EmberCanvasStyle Style(EmberObjectContext context,Part part,Shape shape);
    }

    public interface IEmberObjectSource : IEmberWorkbenchSource
    {
        // 每次返回只读快照。字段、验证逻辑、外部引用或重建策略变化须更新 revision。
        EmberObjectCatalog Objects(RoomKey room, string slot);
    }

    public sealed class EmberObjectCatalog
    {
        public string revision;
        public EmberObjectType[] types = {};
        // 由旧适配器完整管理的成员。其余未登记成员一律只读。
        public Func<Part,bool> legacy;
    }

    public sealed class EmberObjectField
    {
        public string id, title, type = "text", initial;
        public string[] choices = {};
        public double min = double.MinValue, max = double.MaxValue;
        public bool required = true;

        internal bool Accepts(Field field)
        {
            if (field.type != type) return false;
            string v = field.value;
            if (string.IsNullOrWhiteSpace(v)) return !required;
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            return type switch
            {
                "number" => double.TryParse(v,System.Globalization.NumberStyles.Float,invariant,out var n)
                    && n >= min && n <= max && !double.IsInfinity(n),
                "int" => int.TryParse(v,System.Globalization.NumberStyles.Integer,invariant,out var i) && i >= min && i <= max,
                "bool" => v is "true" or "false",
                "choice" => choices.Contains(v),
                "text" => true,
                _ => false
            };
        }
    }

    public sealed class EmberObjectPort
    {
        public string id, relation, socket;
        public string[] kinds = {};
        public bool required, follow;
        public Func<Part,bool> accepts;
    }

    public sealed class EmberObjectType
    {
        public string id, title, category, layerRole, readOnlyReason, visualKey;
        public string[] visualKeys = {};
        public Texture icon;
        public int version = 1, minPoints, maxPoints;
        public bool current = true, rebuild, reset;
        public EmberObjectField[] fields = {};
        public EmberObjectPort[] ports = {};
        public Func<Part> create;
        public Func<Part,Document,string> validate;
        public Func<Matrix4x4,bool> transform;
        public Func<Part,ViewContext,Shape[]> shapes;
        // 只在显示和诊断时调用。返回有轮廓的观察项，不计入占格、历史、运行时或写目标。
        public Func<Part,ViewContext,Shape[]> observations;
        public Func<Part,Shape,EmberCanvasStyle> style;
        public Action<EmberRoomCanvas,Part> handles;

        public Part Create(string identity,string layer,Vector2 point)
        {
            if (!current || !string.IsNullOrEmpty(readOnlyReason) || create == null)
                throw new InvalidOperationException(readOnlyReason ?? "旧版或未登记放置工厂 "+id);
            var part = Codec.Copy(create());
            part.id = identity;
            part.kind = id;
            part.layerId = layer;
            part.anchor = point;
            part.version = version;
            part.visualKey = visualKey;
            part.fields = fields.Select(f=>new Field {id=f.id,type=f.type,value=f.initial}).ToArray();
            return part;
        }

        internal string Error(Part p,Document doc)
        {
            if (!current) return "旧版只读";
            if (!string.IsNullOrEmpty(readOnlyReason)) return readOnlyReason;
            if (doc.layers.Single(l=>l.id==p.layerId).role!=layerRole) return "图层用途不同";
            if (!(transform?.Invoke(p.transform) ?? p.transform.Equals(Matrix4x4.identity))) return "变换未获支持";
            if (p.path.Length<minPoints || p.path.Length>maxPoints) return "路径点数无效";
            if (fields.Length!=p.fields.Length) return "字段数量不同";
            foreach (var f in fields)
            {
                var value=p.fields.SingleOrDefault(a=>a.id==f.id);
                if (value==null || !f.Accepts(value)) return "参数无效 "+f.id;
            }
            if ((p.visualKey??"")!=(visualKey??"") && !visualKeys.Contains(p.visualKey)) return "表现插槽无效";
            foreach (var b in p.bindings)
            {
                var port=ports.SingleOrDefault(a=>a.id==b.id);
                var target=doc.parts.SingleOrDefault(a=>a.id==b.ownerId);
                if (port==null || target==null || target.id==p.id || (port.socket??"")!=(b.socket??"") ||
                    (port.relation??"")!=(b.relation??"") || port.follow!=b.follow || port.required!=b.required ||
                    !port.kinds.Contains(target.kind) || port.accepts?.Invoke(target)==false)
                    return "端点无效 "+b.id+" → "+b.ownerId;
            }
            foreach (var port in ports)
                if (port.required && p.bindings.All(b=>b.id!=port.id)) return "缺少端点 "+port.id;
            return validate?.Invoke(p,doc);
        }
    }

    /// <summary>一次解析绑定房、放置与槽。旧提供者保持原路径，资源版本不并入房稿谱系。</summary>
    public sealed class EmberObjectContext
    {
        #region 内部参数
        private readonly IEmberLevelEditProvider _source;
        private readonly EmberObjectCatalog _catalog;
        public RoomKey Room { get; }
        public string Slot { get; }
        public EmberAppearanceMap Map { get; }
        public string Stamp { get; }
        public EmberTerrainProjection Terrain { get; }
        public EmberFragmentPolicy Fragments { get; }
        public EmberObjectType[] Types => _catalog?.types ?? Array.Empty<EmberObjectType>();
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private bool Legacy(Part p) => _catalog==null || Types.All(t=>t.id!=p.kind) && _catalog.legacy?.Invoke(p)==true;

        private static bool Unique(IEnumerable<string> ids)
        {
            var seen=new HashSet<string>();
            return ids.All(x=>!string.IsNullOrWhiteSpace(x) && seen.Add(x));
        }

        private static Shape Marker(Part p,string error)
        {
            var r=new Rect(p.anchor,Vector2.Max(p.size,Vector2.one*.4f));
            return new Shape {ownerId=p.id,id="diagnostic",condition=error,inactive=true,
                paths=new[]{EmberAppearanceMap.Box(r)}};
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public EmberObjectContext(IEmberLevelEditProvider source,RoomKey room,string slot,EmberAppearanceMap map=null)
        {
            if ((source is IEmberObjectSource or IEmberAppearanceSource or IEmberContextualSource or IEmberFragmentSource) &&
                (string.IsNullOrWhiteSpace(slot) || !ReferenceEquals(source,EmberLevelAdapters.Get(room.adapterId))))
                throw new InvalidOperationException("房槽或登记已失效");
            _source=source;
            Room=Codec.Copy(room);
            Slot=slot;
            if (source is IEmberObjectSource objects)
            {
                _catalog=objects.Objects(Codec.Copy(room),slot);
                if (string.IsNullOrWhiteSpace(_catalog?.revision) || !Unique(Types.Select(t=>t.id+"@"+t.version)) ||
                    !Unique(Types.Where(t=>t.current).Select(t=>t.id)) || Types.Any(t=>string.IsNullOrWhiteSpace(t.id) ||
                        t.version<1 || t.shapes==null || t.style==null || !Unique(t.fields.Select(f=>f.id)) ||
                        !Unique(t.ports.Select(f=>f.id)))) throw new InvalidDataException("类型登记缺失或重复");
            }
            if (source is IEmberAppearanceSource appearance)
                Map=map ?? appearance.Appearance(slot) ?? throw new InvalidDataException("缺少表现配置");
            Stamp=(_catalog?.revision??"")+"|"+Map?.Stamp;
            if (source is IEmberTerrainSource terrain && terrain.Terrain(this) is { } policy)
            {
                Terrain=new EmberTerrainProjection(this,policy);
                Stamp+="|"+policy.Revision;
            }
            if (source is IEmberFragmentSource fragments && fragments.Fragments(this) is { } library)
            {
                if (string.IsNullOrWhiteSpace(library.libraryId) || string.IsNullOrWhiteSpace(library.revision) ||
                    library.describe==null) throw new InvalidDataException("蓝图库契约不完整");
                Fragments=library;
                Stamp+="|"+Codec.Hash(library.libraryId)+"|"+library.revision;
            }
        }

        public EmberObjectType Find(Part p) => Types.SingleOrDefault(t=>t.id==p.kind && t.version==p.version);
        public IEditRule[] Rules()
        {
            var rules=_source is IEmberContextualSource contextual ? contextual.Rules(this) : _source.Rules(Codec.Copy(Room));
            if (Fragments!=null) rules=rules.Append(new EmberFragmentPlacement(this)).ToArray();
            return Terrain==null?rules:rules.Append(Terrain).ToArray();
        }
        public Protection Protection() => (_source is IEmberContextualSource contextual ?
            contextual.Protection(this) : _source.GetProtection(Codec.Copy(Room))) ?? throw new InvalidDataException("缺少保护");
        public string Error(Part p,Document d)
        {
            if (Legacy(p)) return null;
            var t=Find(p);
            if (t==null || !string.IsNullOrEmpty(p.opaque)) return "未知类型或版本，原文只读 "+p.kind+" v"+p.version;
            return t.Error(p,d);
        }

        public Shape[] Shapes(Document d,ViewContext view)
        {
            using var timing=EmberWorkspaceTiming.Measure("Objects.Shapes");
            var baseDoc=_catalog==null?d:d.Copy();
            var shapes=_source is IEmberContextualSource contextual ? contextual.Shapes(this,baseDoc,view) : _source.Shapes(baseDoc,view);
            if (_catalog==null && Map==null && Terrain==null) return shapes;
            var owners=d.parts.ToDictionary(p=>p.id);
            var result=new List<Shape>(shapes.Length);
            var visible=new HashSet<string>();
            bool Replaced(Part p) => Map!=null && !string.IsNullOrEmpty(p.visualKey) &&
                (p.cells.Length==0 || Map.cells!=null);
            var terrain=Terrain==null?null:d.parts.Where(p=>Terrain.Policy.Owns(p)).Select(p=>p.id).ToHashSet();
            foreach (var h in shapes)
            {
                var owner=owners[h.ownerId];
                if (!Legacy(owner) || h.visual && (terrain?.Contains(owner.id)==true || Replaced(owner))) continue;
                result.Add(h);
                if (!h.marker) visible.Add(h.ownerId);
            }
            EmberAppearanceMap.Projection index=null;
            foreach (var p in d.parts)
            {
                if (!Legacy(p))
                {
                    var error=Error(p,d);
                    if (error!=null) result.Add(Marker(p,error));
                    else result.AddRange(Find(p).shapes(Codec.Copy(p),view).Select(h=>
                    {
                        if (h.visual) throw new InvalidDataException("判定不能包含美术 "+p.id);
                        h.ownerId=p.id;
                        if (!h.marker) visible.Add(p.id);
                        return h;
                    }));
                }
                if (terrain?.Contains(p.id)==true)
                {
                    if (!Legacy(p)) throw new InvalidDataException("地形与对象目录重复接管 "+p.id);
                    continue;
                }
                if (!Replaced(p)) continue;
                index??=new EmberAppearanceMap.Projection(Map,Room);
                var art=Map.ResolveBinding(Room,p.visualKey,p.variant,index);
                var images=art.Shapes(p);
                result.AddRange(images);
                if (art.Problem!=null && !visible.Contains(p.id) && images.Length==0)
                {
                    var bounds=art.Unsafe?new Rect(p.anchor+p.visualOffset,p.size):art.Bounds(p);
                    if (bounds.width<=0 || bounds.height<=0) bounds.size=Vector2.one;
                    result.Add(new Shape {ownerId=p.id,id="missing-art",marker=true,visual=true,
                        condition=art.Problem,paths=new[]{EmberAppearanceMap.Box(bounds)}});
                }
            }
            if (Terrain!=null) result.AddRange(Terrain.Project(d).Values.Select(x=>x.shape));
            return result.ToArray();
        }

        public Shape[] Components(Document d,ViewContext view)
        {
            var shapes=Shapes(d,view);
            if (!Types.Any(t=>t.observations!=null)) return shapes;
            List<Shape> all=null;
            foreach (var p in d.parts)
            {
                var observe=Find(p)?.observations;
                if (observe==null || Error(p,d)!=null) continue;
                foreach (var h in observe(p.Clone(),view))
                {
                    if (h.marker || h.primary || string.IsNullOrWhiteSpace(h.purpose))
                        throw new InvalidDataException("观察项缺少用途或轮廓，或声明了主判定 "+p.id);
                    h.ownerId=p.id;
                    h.observation=true;
                    all??=shapes.ToList();
                    all.Add(h);
                }
            }
            if (all==null) return shapes;
            var result=all.ToArray();
            Changes.CheckShapes(d.parts,result);
            return result;
        }

        internal static bool IsPlaceholder(Shape h) => h.visual && h.marker && h.id=="missing-art";

        public EmberCanvasStyle Style(Part p,Shape shape)
        {
            if (shape.observation)
                return new EmberCanvasStyle {role=EmberCanvasRole.Action,label=shape.purpose};
            if (shape.visual && Terrain?.Style(shape) is { } cellStyle) return cellStyle;
            if (IsPlaceholder(shape))
            {
                var points=shape.paths[0].points;
                return new EmberCanvasStyle {role=EmberCanvasRole.Decoration,label=p.id+" · "+shape.condition,
                    bounds=new Rect(points[0],points[2]-points[0])};
            }
            var t=Find(p);
            var s=Legacy(p) ? (_source is IEmberContextualSource contextual ? contextual.Style(this,p,shape) :
                (_source as IEmberWorkbenchSource)?.Style(Room,p,shape)) :
                t==null || shape.id=="diagnostic" ? new EmberCanvasStyle {role=EmberCanvasRole.Action,label=p.id} : shape.visual ? new EmberCanvasStyle {role=EmberCanvasRole.Decoration} : t.style(p,shape);
            if (!shape.primary && Map!=null && !string.IsNullOrEmpty(p.visualKey) && s!=null && p.cells.Length==0)
                Map.Resolve(Room,p).Apply(s,p);
            return s;
        }

        internal void CheckProduct(Document after)
        {
            if (Map==null) return;
            foreach (var p in after.parts.Where(p=>!string.IsNullOrEmpty(p.visualKey)))
            {
                var art=Map.Resolve(Room,p);
                if (art.Problem!=null && (art.Required || art.Unsafe))
                    throw new InvalidDataException(Room.roomId+" / "+p.id+" / "+p.visualKey+" "+art.Problem);
            }
        }

        internal void Check(Document before,Document after,Impact impact,bool making=false)
        {
            if (making && Fragments!=null)
                foreach (var p in before.parts.Concat(after.parts).Where(p=>impact.members.Contains(p.id) &&
                    !string.IsNullOrEmpty(p.placementId)))
                    if (!Fragments.making || !Fragments.Type(p).making)
                        throw new InvalidOperationException("蓝图成员不可重建 "+p.id);
            if (making && Terrain!=null && !Terrain.Policy.Making && before.parts.Concat(after.parts)
                .Any(p=>impact.members.Contains(p.id) && Terrain.Policy.Owns(p)))
                throw new InvalidOperationException("地形未声明运行时重建与重试");
            if (_catalog==null && Map==null) return;
            foreach (var d in new[]{before,after})
            foreach (var p in d.parts.Where(x=>impact.members.Contains(x.id) || x.bindings.Any(b=>impact.members.Contains(b.ownerId))))
            {
                var error=Error(p,d);
                var t=Find(p);
                if (error!=null) throw new InvalidDataException(Room.roomId+" / "+p.id+" "+error);
                if (making && t!=null && !(t.rebuild && t.reset)) throw new InvalidOperationException("未声明重建与重试 "+p.id);
                if (d!=after || Map==null || string.IsNullOrEmpty(p.visualKey)) continue;
                if (p.cells.Length!=0 && Map.cells==null) throw new InvalidDataException("未提供格片保护范围 "+p.id);
                var art=Map.Resolve(Room,p);
                if (art.Problem!=null)
                {
                    string message=Room.roomId+" / "+p.id+" / "+p.visualKey+" "+art.Problem;
                    if (art.Unsafe) throw new InvalidDataException(message);
                    impact.warnings=impact.warnings.Append(message).ToArray();
                    if (art.Required) impact.applyBlocks=impact.applyBlocks.Append(message).ToArray();
                }
            }
            foreach (var p in before.parts.Where(x=>impact.members.Contains(x.id)))
            {
                var b=after.parts.SingleOrDefault(x=>x.id==p.id);
                if (b!=null && (p.kind!=b.kind || p.version!=b.version) && (!Legacy(p) || !Legacy(b)))
                    throw new InvalidDataException("类型变更需显式迁移 "+p.id);
            }
        }
        #endregion
    }
}

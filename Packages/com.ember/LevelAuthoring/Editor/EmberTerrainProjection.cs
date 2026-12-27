using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    /// <summary>按房与槽返回稳定策略，未接管的房返回 null。基础 Shapes 不重复提交地形美术。</summary>
    public interface IEmberTerrainSource : IEmberContextualSource
    {
        EmberTerrainPolicy Terrain(EmberObjectContext context);
    }

    public sealed class EmberTerrainImage
    {
        public string key, problem;
        public Texture image;
        public Color tint=Color.white;
        public Rect uv=new(0,0,1,1);
        public Vector2 size=Vector2.one, offset, pivot=Vector2.one*.5f, anchor=Vector2.one*.5f;
        public Matrix4x4 transform=Matrix4x4.identity;
    }

    /// <summary>房内单位格，格地址已含平移。额外依赖必须由 Signature 列全，规则或资源改变需更新 revision。</summary>
    public abstract class EmberTerrainPolicy
    {
        #region 内部参数
        internal readonly Dictionary<string,EmberTerrainImage> Cache=new();
        internal readonly Dictionary<string,int> Masks=new();
        public abstract string Revision { get; }
        public virtual bool Making => false;
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public abstract bool Owns(Part part);
        public virtual bool Connected(Cell a,Cell b) => b!=null && a.material==b.material;
        // Mask 只使用邻域、当前格和 Signature 声明的输入。额外依赖（例如画外延伸）需列入 Signature。
        public virtual int Mask(Document d,Part p,Cell c,int neighbors) => neighbors;
        public virtual string Signature(Document d,Part p,Cell c) => "";
        public virtual IEnumerable<Address> Affected(Document before,Document after,Address changed) => Array.Empty<Address>();
        public abstract EmberTerrainImage Resolve(EmberObjectContext context,Part p,Cell c,int mask,string signature);
        public virtual void Validate(Document before,Document after) { }
        public virtual Cell MapManual(Cell source,Part target,Vector2Int position,bool mirrored) => null;

        // 复用运行时规则位序和优先级。选库时检查整表，局部求值不生成或释放 Tilemap 持有的 Sprite。
        public static string[] Audit(EmberTerrainTile tile) => EmberTerrainEditing.ValidateRules(tile);
        public static EmberTerrainImage Tile(EmberTerrainTile tile,int mask)
        {
            if (!tile) return new EmberTerrainImage {problem="地形样式缺失"};
            int i=tile.Evaluate(mask,out var conflict);
            if (conflict || i<0) return new EmberTerrainImage {problem=conflict?"同优先级冲突":"缺形"};
            var rule=tile.Rules[i];
            var sprite=rule.sprite;
            if (!sprite || sprite.packed) return new EmberTerrainImage {problem="缺图或需要图集映射"};
            var r=sprite.rect;
            var t=sprite.texture;
            return new EmberTerrainImage {key=tile.Id+"@"+tile.Version+"/"+i,image=t,
                uv=new Rect(r.x/t.width,r.y/t.height,r.width/t.width,r.height/t.height),
                transform=Matrix4x4.TRS(Vector3.zero,Quaternion.Euler(0,0,90*rule.quarterTurns),
                    new Vector3(rule.mirrorX?-1:1,1,1))};
        }
        #endregion
    }

    public sealed class EmberTerrainResult
    {
        public Shape shape;
        public EmberCanvasStyle style;
        public int mask;
        public string problem;
    }

    /// <summary>不向文档写回派生图或邻接。缓存只持有由策略借出的纹理，不能接管其生命周期。</summary>
    public sealed partial class EmberTerrainProjection : IEditRule
    {
        #region 内部参数
        internal static readonly Vector2Int[] Steps={Vector2Int.right,Vector2Int.up,Vector2Int.left,Vector2Int.down,
            new(1,1),new(-1,1),new(-1,-1),new(1,-1)};
        internal readonly EmberTerrainPolicy Policy;
        private readonly EmberObjectContext _context;
        private readonly Dictionary<string,EmberCanvasStyle> _styles=new();
        public int LastEvaluations { get; private set; }
        public int LastMasks { get; private set; }
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        internal EmberTerrainProjection(EmberObjectContext context,EmberTerrainPolicy policy)
        {
            _context=context;
            Policy=policy;
            if (string.IsNullOrWhiteSpace(policy.Revision)) throw new InvalidDataException("地形规则版本缺失");
        }

        private static EmberTerrainResult Build(Part p,Cell c,int mask,EmberTerrainImage art)
        {
            string problem=art?.problem ?? (art==null || !art.image || string.IsNullOrEmpty(art.key)?"缺形或缺图":null);
            if (problem!=null) art=new EmberTerrainImage {tint=Color.magenta,key="?"};
            var clip=c.clip;
            var uv=art.uv;
            if (!(clip.width>0 && clip.height>0 && clip.xMin>=0 && clip.yMin>=0 && clip.xMax<=1 && clip.yMax<=1 &&
                uv.width>0 && uv.height>0 && uv.xMin>=0 && uv.yMin>=0 && uv.xMax<=1 && uv.yMax<=1 &&
                art.size.x>0 && art.size.y>0)) throw new InvalidDataException("裁切或图尺寸无效 "+c.id);
            var matrix=p.transform*c.transform*art.transform;
            Vector2 Project(Vector2 v) => (Vector2)c.position+p.visualOffset+art.offset+art.anchor+
                (Vector2)matrix.MultiplyPoint3x4(Vector2.Scale(v-art.pivot,art.size));
            var quad=EmberAppearanceMap.Box(clip).points.Select(Project).ToArray();
            var dx=quad[1]-quad[0];
            var dy=quad[3]-quad[0];
            if (!(Mathf.Abs(dx.x*dy.y-dy.x*dx.y)>1e-8f)) throw new InvalidDataException("格片投影退化 "+c.id);
            var rect=new Rect(uv.min+Vector2.Scale(uv.size,clip.min),Vector2.Scale(uv.size,clip.size));
            var style=new EmberCanvasStyle {image=art.image,uv=rect,tint=art.tint,role=EmberCanvasRole.Decoration,
                bounds=Rect.MinMaxRect(quad.Min(v=>v.x),quad.Min(v=>v.y),quad.Max(v=>v.x),quad.Max(v=>v.y)),
                label=problem??art.key,terrainQuad=quad};
            // 同轮廓换图也必须经现有成员保护。手工片只比较实际图，邻接变化单列提示。
            var stamp=Codec.Value(art.key)+Codec.Value(rect)+Codec.Value(art.tint)+Codec.Value(problem)+
                (string.IsNullOrEmpty(c.manual)?"/"+mask:"");
            return new EmberTerrainResult {style=style,mask=mask,problem=problem,shape=new Shape {
                ownerId=p.id,id="tile/"+c.id,cellId=c.id,visual=true,condition=stamp,
                paths=new[]{new Contour {points=quad}}}};
        }

        internal EmberCanvasStyle Style(Shape h) => _styles.TryGetValue(h.cellId??"",out var s)?s:null;
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        // 供采用统一图幅的 Map.cells 使用。换图审核另取真实房间投影，以覆盖依赖邻接的变体。
        public static Shape[] Footprints(Part p,EmberAppearanceItem item)
        {
            if (item==null || !item.image) throw new InvalidDataException("格片图缺失 "+p.id);
            var art=new EmberTerrainImage {key=item.key,image=item.image,uv=item.uv,offset=item.offset,
                size=item.size==Vector2.zero?Vector2.one:item.size};
            return p.cells.Select(c=>Build(p,c,0,art).shape).ToArray();
        }

        public Dictionary<string,EmberTerrainResult> Project(Document d)
        {
            LastEvaluations=0;
            LastMasks=0;
            var parts=d.parts.Where(Policy.Owns).ToArray();
            var grid=parts.SelectMany(p=>p.cells.Select(c=>(p,c))).ToDictionary(x=>new Address(x.p.layerId,x.c.position),x=>x.c);
            var hashes=grid.Values.ToDictionary(c=>c.id,c=>Codec.Hash(c));
            var result=new Dictionary<string,EmberTerrainResult>();
            var scope=Codec.Hash(_context.Room)+Codec.Value(_context.Slot)+Codec.Value(Policy.Revision);
            foreach (var p in parts)
            {
                var header=Codec.Copy(p);
                header.cells=Array.Empty<Cell>();
                var binding=string.IsNullOrEmpty(p.visualKey)?null:_context.Map?.Resolve(_context.Room,p);
                var prefix=scope+Codec.Hash(header)+Codec.Value(binding?.variant)+Codec.Value(binding?.item?.revision)+
                    Codec.Value(binding?.Problem);
                foreach (var c in p.cells)
                {
                    if (!string.IsNullOrEmpty(c.connections) || !string.IsNullOrEmpty(c.resolved))
                        throw new InvalidDataException("格片使用旧派生格式，请先转换 "+c.id);
                    string extra=Policy.Signature(d,p,c);
                    var identity=prefix+hashes[c.id]+Codec.Value(extra);
                    var around=Steps.Select(step=>grid.TryGetValue(new Address(p.layerId,c.position+step),out var b)?b:null).ToArray();
                    var neighborhood=identity+string.Join("/",around.Select(b=>b==null?"":hashes[b.id]));
                    if (!Policy.Masks.TryGetValue(neighborhood,out var mask))
                    {
                        LastMasks++;
                        int neighbors=0;
                        for (int i=0;i<Steps.Length;i++)
                            if (around[i]!=null && Policy.Connected(c,around[i])) neighbors|=1<<i;
                        mask=Policy.Mask(d,p,c,neighbors);
                        if (Policy.Masks.Count>=8192) Policy.Masks.Clear();
                        Policy.Masks[neighborhood]=mask;
                    }
                    var key=identity+"/"+mask;
                    var cache=Policy.Cache;
                    if (!cache.TryGetValue(key,out var art) || !art.image)
                    {
                        LastEvaluations++;
                        art=binding?.Problem!=null ? new EmberTerrainImage {problem=binding.Problem} :
                            Policy.Resolve(_context,p,c,mask,extra);
                        if (cache.Count>=8192) cache.Clear();
                        if (art?.image && art.problem==null) cache[key]=art;
                    }
                    var row=Build(p,c,mask,art);
                    if (row.problem!=null) row.problem=$"{_context.Room.roomId}/{p.layerId}/{p.id} {c.position} {c.material}/{c.rule}/{c.manual} 邻域 {mask} {row.problem}";
                    result.Add(c.id,row);
                    _styles[c.id]=row.style;
                }
            }
            return result;
        }
        #endregion
    }
}

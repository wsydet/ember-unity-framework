using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{

    public interface IEmberFragmentSource : IEmberWorkbenchSource
    {
        EmberFragmentPolicy Fragments(EmberObjectContext context);
    }

    /// <summary>只登记可移植的值。禁止登记正式身份、房级单例、运行引用或不透明参数。</summary>
    public sealed class EmberFragmentType
    {
        public bool art, making;
        public string[] values={}, references={};
        // 有引用的类型必须按字段声明可接受的目标。传入的是候选文档中的值副本。
        public Func<string,Part,bool> accepts;
        // 镜像前几何已反射。类型须处理本地路径、朝向、偏移以外的矩阵、端口和格裁切。
        public Action<Part> mirror;
    }

    public sealed class EmberFragmentPolicy
    {
        public string libraryId, revision;
        public Func<Part,EmberFragmentType> describe;
        public Func<Layer,string> purpose;
        public Func<Document,string[],Vector2,Field[]> constraints;
        public Action<Field[]> mirrorConstraints;
        // 放置检查包括净空、能力及外部端点。后续合入和历史仅依赖最终文档。
        public Action<Document,Group,Field[]> validate;
        // 可选净空预览。回调只读候选副本，返回房内轮廓。
        public Func<Document,Group,Field[],Rect[]> clearance;
        public Func<Part,Part,bool> overlap;
        public Action<Document,Document,Impact> inspect;
        public bool making;
        internal string Purpose(Layer layer) => (purpose==null?layer.purpose:purpose(Codec.Copy(layer)))??"";

        internal EmberFragmentType Type(Part p)
        {
            var t=describe(Codec.Copy(p));
            if (t==null || !string.IsNullOrEmpty(p.opaque) ||
                p.fields.Any(f=>t.values.Contains(f.id)==t.references.Contains(f.id)) ||
                t.references.Any(id=>t.accepts==null || !p.fields.Any(f=>f.id==id)))
                throw new InvalidDataException("不可复制或未声明字段 "+p.kind+" v"+p.version+" "+p.id);
            return t;
        }
    }

    [Serializable]
    public sealed class EmberFragment
    {
        [Serializable] public sealed class Slot
        {
            public string id,kind,role,purpose;
            public int version;
        }

        public int format=1,revision;
        public string libraryId,id,title,tags,origin;
        public Vector2 reference;
        public Layer[] layers;
        public Part[] parts;
        public Field[] conditions;
        public Slot[] external;
        [NonSerialized] public string rawHash;
        public string Hash => Codec.Hash(this);
    }

    /// <summary>一个文件对应一个不可变修订。读取旧版不需要打开源房间。</summary>
    public static class EmberFragmentLibrary
    {
        #region 内部方法
        internal static string Root(string library) => "UserSettings/Ember/LevelFragments/v1/"+Codec.Hash(library);
        private static string PathFor(EmberFragment f) => Root(f.libraryId)+"/"+Codec.Hash(f.id)+"-"+f.revision+".json";

        private static EmberFragment ReadFile(string path,string library)
        {
            ApplyTransaction.CheckPath(path);
            if (new FileInfo(path).Length>32*1024*1024) throw new IOException("蓝图过大 "+path);
            var bytes=File.ReadAllBytes(path);
            var f=Codec.Unpack<EmberFragment>(bytes);
            if (f.format!=1 || f.libraryId!=library || f.revision<1 || string.IsNullOrWhiteSpace(f.id) ||
                f.parts.Length==0 || PathFor(f)!=path || f.parts.Any(p=>!string.IsNullOrEmpty(p.opaque) ||
                    !string.IsNullOrEmpty(p.placementId) || !string.IsNullOrEmpty(p.libraryId) ||
                    !string.IsNullOrEmpty(p.blueprintId) || p.blueprintRevision!=0 || !string.IsNullOrEmpty(p.blueprintHash)))
                throw new InvalidDataException("蓝图身份或格式无效 "+path);
            f.rawHash=Codec.HashBytes(bytes);
            return f;
        }

        internal static EmberFragment Verify(string library,string id,int revision,string hash,string raw)
        {
            var f=ReadFile(PathFor(new EmberFragment {libraryId=library,id=id,revision=revision}),library);
            if (f.Hash!=hash || f.rawHash!=raw) throw new IOException("蓝图原文变化，请重新选择");
            return f;
        }

        private static void References(Part p,EmberFragmentType type,Func<string,string> map)
        {
            foreach (var b in p.bindings) b.ownerId=map(b.ownerId);
            foreach (var f in p.fields.Where(f=>type.references.Contains(f.id))) f.value=map(f.value);
        }

        internal static void Remap(Part p,EmberFragmentType type,Dictionary<string,string> ids) =>
            References(p,type,id=>ids.TryGetValue(id,out var value)?value:throw new InvalidDataException("引用未绑定 "+id));

        private static EmberFragment Capture(EmberObjectContext ctx,Document doc,string[] members,Vector2 anchor,
            string title,string tags,EmberFragment previous)
        {
            var policy=ctx.Fragments;
            if (string.IsNullOrWhiteSpace(title) || members.Length==0 || members.Distinct().Count()!=members.Length)
                throw new InvalidDataException("请填写标题并选择完整成员");
            if (previous!=null && previous.libraryId!=policy.libraryId) throw new InvalidDataException("跨库更新");
            var selected=members.Select(doc.Get).ToArray();
            if (selected.Any(p=>p.cells.Length>0) && doc.localToGrid!=Matrix4x4.identity)
                throw new InvalidDataException("请先把来源格与保护地址归一到房内单位格");
            foreach (var p in selected)
                if (ctx.Error(p,doc) is { } reason) throw new InvalidDataException(reason);
            var layers=doc.layers.Where(l=>selected.Any(p=>p.layerId==l.id)).ToArray();
            if (layers.Any(l=>string.IsNullOrWhiteSpace(l.role))) throw new InvalidDataException("来源层缺少用途");
            var ids=members.Select((id,i)=>(id,i)).ToDictionary(x=>x.id,x=>"m"+x.i);
            var external=new Dictionary<string,EmberFragment.Slot>();
            string Map(string id)
            {
                if (ids.TryGetValue(id,out string local)) return local;
                if (external.TryGetValue(id,out var existing)) return existing.id;
                var owner=doc.Get(id);
                var layer=doc.layers.Single(l=>l.id==owner.layerId);
                var slot=new EmberFragment.Slot {id="s"+external.Count,kind=owner.kind,version=owner.version,
                    role=layer.role,purpose=policy.Purpose(layer)};
                external.Add(id,slot);
                return slot.id;
            }
            var result=new EmberFragment {libraryId=policy.libraryId,id=previous?.id??Guid.NewGuid().ToString("N"),
                revision=checked((previous?.revision??0)+1),title=title,tags=tags,reference=anchor,
                origin=Codec.Hash(ctx.Room)+"/"+Codec.Hash(doc),
                conditions=policy.constraints?.Invoke(doc.Copy(),members.ToArray(),anchor)??Array.Empty<Field>(),
                layers=layers.Select((l,i)=>new Layer {id="l"+i,role=l.role,purpose=policy.Purpose(l)}).ToArray()};
            int cell=0;
            result.parts=selected.Select(source=>
            {
                var type=policy.Type(source);
                foreach (var field in source.fields.Where(x=>type.references.Contains(x.id)))
                    if (!type.accepts(field.id,Codec.Copy(doc.Get(field.value))))
                        throw new InvalidDataException("来源引用不兼容 "+source.id+"/"+field.id);
                var p=Codec.Copy(source);
                p.id=ids[source.id];
                p.layerId="l"+Array.FindIndex(layers,l=>l.id==source.layerId);
                p.anchor-=anchor;
                p.libraryId=p.blueprintId=p.placementId=p.blueprintHash="";
                p.blueprintRevision=0;
                References(p,type,Map);
                foreach (var c in p.cells)
                {
                    c.id="c"+cell++;
                    c.position-=Vector2Int.FloorToInt(anchor);
                    c.connections=c.resolved="";
                }
                return p;
            }).ToArray();
            result.external=external.Values.ToArray();
            return result;
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        /// <summary>适配器读写外部层时使用。文档、保护地址和地形投影始终共用房内单位格。</summary>
        public static Vector2Int ConvertCell(Vector2Int cell,Matrix4x4 fromGrid,Matrix4x4 toGrid)
        {
            if (!(Mathf.Abs(fromGrid.determinant)>1e-8f && Mathf.Abs(toGrid.determinant)>1e-8f) ||
                fromGrid.GetRow(3)!=new Vector4(0,0,0,1) || toGrid.GetRow(3)!=new Vector4(0,0,0,1))
                throw new InvalidDataException("格变换不可逆或非仿射");
            var matrix=toGrid*fromGrid.inverse;
            var origin=matrix.MultiplyPoint3x4((Vector2)cell);
            var result=Vector2Int.RoundToInt(origin);
            foreach (var delta in new[]{Vector2Int.zero,Vector2Int.right,Vector2Int.up,Vector2Int.one})
            {
                var a=(Vector3)(Vector2)(cell+delta);
                var b=(Vector3)(Vector2)(result+delta);
                if (!((matrix.MultiplyPoint3x4(a)-b).sqrMagnitude<1e-8f &&
                    (matrix.inverse.MultiplyPoint3x4(b)-a).sqrMagnitude<1e-8f))
                    throw new InvalidDataException("无法无损换算格 "+cell);
            }
            return result;
        }

        public static EmberFragment[] Read(string library,Action<string> error=null)
        {
            var root=Root(library);
            ApplyTransaction.CheckPath(root);
            if (!Directory.Exists(root)) return Array.Empty<EmberFragment>();
            var entries=new List<EmberFragment>();
            foreach (var file in Directory.EnumerateFiles(root,"*.json"))
            {
                try { entries.Add(ReadFile(root+"/"+Path.GetFileName(file),library)); }
                catch (Exception ex) when (error!=null) { error(Path.GetFileName(file)+" "+ex.Message); }
            }
            return entries.OrderBy(f=>f.title).ThenBy(f=>f.id).ThenByDescending(f=>f.revision).ToArray();
        }

        public static EmberAppearanceReference[] ReferencesFor(string library,IEnumerable<RoomKey> rooms) =>
            (from f in Read(library) from p in f.parts where !string.IsNullOrEmpty(p.visualKey)
             from room in rooms select new EmberAppearanceReference {room=room,origin=f.title+"/"+f.id+" v"+f.revision,
                 revision=f.Hash,part=Codec.Copy(p)}).ToArray();

        public static EmberFragment Save(EmberLevelEditSession edit,string[] members,Vector2 anchor,
            string title,string tags="",EmberFragment previous=null) => EmberLevelEditSession.Serial(()=>
        {
            var ctx=edit.FragmentContext();
            var doc=edit.Snapshot();
            var scope=edit.CurrentScope;
            if (members.Any(id=>!scope.Includes(doc.Get(id).layerId)))
                throw new InvalidDataException("成员层不在选区范围");
            var f=Capture(ctx,doc,members,anchor,title,tags,previous);
            var path=PathFor(f);
            ApplyTransaction.CheckPath(path);
            Directory.CreateDirectory(Root(f.libraryId));
            var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                var bytes=Codec.Pack(f);
                File.WriteAllBytes(temp,bytes);
                if (!Codec.Equal(f,Codec.Unpack<EmberFragment>(File.ReadAllBytes(temp))) ||
                    edit.FragmentContext().Stamp!=ctx.Stamp) throw new IOException("蓝图回读或依赖变化");
                if (previous!=null) Verify(f.libraryId,f.id,previous.revision,previous.Hash,previous.rawHash);
                ApplyTransaction.CheckPath(path);
                File.Move(temp,path);
                f.rawHash=Codec.HashBytes(bytes);
                return f;
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        });
        #endregion
    }
}

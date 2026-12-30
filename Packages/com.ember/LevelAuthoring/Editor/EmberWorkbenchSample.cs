using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ember.Core.Editor;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    /// <summary>显式启动的编辑器示例。源按房保存，首次应用前只读内建值。</summary>
    internal partial class EmberWorkbenchSample : IEmberWorkbenchSource,IEmberLevelRecovery,IDisposable
    {
        #region 内部参数
        [Serializable] private sealed class Data { public long revision; public Document doc; }
        private Texture2D _figure,_tile;
        private readonly Dictionary<string,(RectInt[] strips,Texture2D image)> _images=new();
        internal static readonly Color TriggerTint=new(.65f,.55f,.97f,.52f);
        private readonly EmberWorkbenchExtension[] _extensions;
        public string Id { get; }
        public string UnavailableReason => null;
        public string TrialStatus => "示例只提供制作试玩";
        public bool TrialReady => false;
        public bool IsCleaning => false;
        public EmberRoomEntry[] Rooms => SampleRooms();
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private EmberRoomEntry Entry(string id,string title) => new() {label=title,key=new RoomKey {
            adapterId=Id,levelId="example",roomId=id,placementId="origin",graphGuid="catalog",
            definitionGuid=id,hostGuid="editor",contentGuidOrPath=Codec.Hash(Id+id).Substring(0,32)}};

        internal static Texture2D Texture(bool figure)
        {
            var t=new Texture2D(16,16,TextureFormat.RGBA32,false) {hideFlags=HideFlags.HideAndDontSave,filterMode=FilterMode.Point};
            for (int y=0;y<16;y++)
            for (int x=0;x<16;x++)
            {
                Color c=y>13?new Color(.68f,.81f,.36f):((x+3*y)%11==0?new Color(.23f,.44f,.32f):new Color(.14f,.33f,.25f));
                if (figure)
                {
                    c=Color.clear;
                    if (x>=4 && x<=11 && y>=3 && y<=13) c=y<9?new Color(.96f,.47f,.2f):new Color(.37f,.82f,.99f);
                    if (x>=10 && x<=14 && y>=9 && y<=10) c=Color.yellow;
                    if (x==10 && y==12) c=Color.black;
                    if (y<3 && (x==5 || x==10)) c=Color.white;
                }
                t.SetPixel(x,y,c);
            }
            t.Apply();
            return t;
        }

        // 示例闭合轮廓均为轴对齐矩形。画布贴图和世界碰撞按相同的奇偶规则保留孔洞。
        internal static IEnumerable<Rect> Strips(Shape shape)
        {
            var rects=shape.paths.Where(path=>!path.open).Select(Bounds).ToArray();
            var ys=rects.SelectMany(b=>new[]{b.yMin,b.yMax}).Distinct().OrderBy(y=>y).ToArray();
            for (int i=1;i<ys.Length;i++)
            {
                var xs=rects.Where(b=>b.yMin<=ys[i-1] && b.yMax>=ys[i])
                    .SelectMany(b=>new[]{b.xMin,b.xMax}).OrderBy(x=>x).ToArray();
                for (int j=1;j<xs.Length;j+=2)
                    if (xs[j]>xs[j-1]) yield return Rect.MinMaxRect(xs[j-1],ys[i-1],xs[j],ys[i]);
            }
        }

        private void MapStrips(EmberCanvasStyle style,Part part,Shape shape)
        {
            var rows=Strips(shape).ToArray();
            if (rows.Length==0) { style.image=null; return; }
            var bounds=Rect.MinMaxRect(rows.Min(b=>b.xMin),rows.Min(b=>b.yMin),rows.Max(b=>b.xMax),rows.Max(b=>b.yMax));
            style.bounds=new Rect(bounds.min+part.visualOffset,bounds.size);
            // 每个对象只交付一张图。示例最小步长为四分之一单位，每步保留整张 16 像素砖纹。
            int width=Mathf.Clamp(Mathf.RoundToInt(bounds.width*64),1,1024);
            int height=Mathf.Clamp(Mathf.RoundToInt(bounds.height*64),1,1024);
            Vector2Int Pixel(Vector2 point) => Vector2Int.RoundToInt(Rect.PointToNormalized(bounds,point)*new Vector2(width,height));
            var strips=rows.Select(b=>new RectInt(Pixel(b.min),Pixel(b.max)-Pixel(b.min))).ToArray();
            if (!_images.TryGetValue(part.id,out var entry) || !entry.image || !entry.strips.SequenceEqual(strips))
            {
                if (entry.image) UnityEngine.Object.DestroyImmediate(entry.image);
                var image=new Texture2D(width,height,TextureFormat.RGBA32,false)
                    {hideFlags=HideFlags.HideAndDontSave,filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
                var pixels=new Color32[width*height];
                var tile=_tile.GetPixels32();
                // 白盒单独计算区域透明度，仅将美术透明度写入贴图。
                if (style.role==EmberCanvasRole.Action)
                    for (int i=0;i<tile.Length;i++) tile[i].a=(byte)Mathf.RoundToInt(255*TriggerTint.a);
                foreach (var strip in strips)
                for (int y=0;y<strip.height;y++)
                for (int x=0;x<strip.width;x++)
                    pixels[(strip.y+y)*width+strip.x+x]=tile[(y*_tile.height/strip.height)*_tile.width+x*_tile.width/strip.width];
                image.SetPixels32(pixels);
                image.Apply();
                _images[part.id]=entry=(strips,image);
            }
            style.image=entry.image;
        }

        private static Part Block(string id,string kind,Rect r) => new() {id=id,kind=kind,layerId=kind,
            size=r.size,anchor=r.min,variant="常态"};

        private static Document CreateRoom(bool large)
        {
            float w=large?32:19;
            var sign=Block("标牌","图形",new Rect(6,4,1,1));
            sign.bindings=new[]{new Binding {id="pin",ownerId="底座",required=true,follow=true}};
            return new Document {size=new Vector2(w,14),core=new Rect(1,1,w-2,12),
                layers=new[]{"结构","图形","区域","参照"}.Select((s,i)=>new Layer {id=s,role=s,order=i}).ToArray(),
                groups=new[]{new Group {id="组合",members=new[]{"底座","标牌"},pivot=new Vector2(5,4)}},
                parts=new[]{Block("底座","结构",new Rect(2,2,6,2)),sign,
                    Block("拱门","结构",new Rect(11,2,6,5)),Block("台面","结构",new Rect(3,9,4,.25f)),
                    Block("提示","区域",new Rect(8,4,3,3)),Block("向导","参照",new Rect(3,4,2,2)),
                    Block("独立方块","结构",new Rect(large?21:13,9,3,2))}};
        }

        private static Contour Quad(Rect r,bool hole=false) => new() {hole=hole,
            points=new[]{r.min,new Vector2(r.xMax,r.yMin),r.max,new Vector2(r.xMin,r.yMax)}};

        private string PathFor(RoomKey key)
        {
            var known=Rooms.Single(r=>Codec.Equal(r.key,key));
            return _folder+known.key.roomId+".json";
        }

        private sealed class Batch : IApplyBatch
        {
            internal EmberWorkbenchSample sample;
            internal long revision;
            public ApplyTarget[] Targets { get; set; }
            public byte[] Stage(string path) => Codec.Pack(new Data {revision=revision,doc=Targets.Single().after});
            public void Restore() => sample.Read(Targets.Single().key);
            public void Verify()
            {
                var target=Targets.Single();
                if (!Codec.Equal(sample.Read(target.key).document,target.after)) throw new IOException("示例回读不同");
            }
        }

        private void Catalog(EmberRoomCanvas canvas,Rect area)
        {
            foreach (var entry in Rooms)
            {
                if (GUI.Button(new Rect(area.x+20,area.y+20,160,38),"进入 "+entry.label))
                    canvas.Jump(entry.key,entry.slot);
                area.y+=48;
            }
        }

        private static void Variant(EmberRoomCanvas c,Rect r)
        {
            if (c.Scope.selection.Length!=1 || !string.IsNullOrEmpty(c.Edit.Snapshot().Get(c.Scope.selection[0]).visualKey) || !GUI.Button(r,"切换示例配色")) return;
            var cmd=c.Begin();
            cmd.kind="replace"; cmd.visualOnly=true; cmd.candidate=c.Edit.Snapshot();
            var p=cmd.candidate.Get(cmd.ids.Single());
            p.variant=p.variant=="常态"?"冷色":"常态";
            c.Propose(cmd);
            c.Confirm();
        }

        private static void Place(EmberRoomCanvas c,EventType type,Vector2 p)
        {
            if (type==EventType.MouseUp) return;
            var cmd=c.Gesture;
            cmd.kind="replace"; cmd.candidate=c.Edit.Snapshot();
            var a=c.Snap<=0?p:(Vector2)Vector2Int.RoundToInt(p/c.Snap)*c.Snap;
            cmd.candidate.parts=cmd.candidate.parts.Append(Block("块"+cmd.operationId.Substring(0,6),
                "结构",new Rect(a,Vector2.one))).ToArray();
            c.Propose(cmd);
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        internal EmberWorkbenchSample(string suffix="")
        {
            Id="ember-workbench-example"+suffix;
            _folder="UserSettings/Ember/LevelWorkbenchSample"+suffix+"/";
            LoadGraph();
            _extensions=new[]{
                new EmberWorkbenchExtension {id="catalog",panel=EmberPanel.Page,title="房间册",draw=Catalog},
                new EmberWorkbenchExtension {allowInMaking=true,id="block",panel=EmberPanel.Objects,title="放置方块",pointer=Place},
                new EmberWorkbenchExtension {allowInMaking=true,id="tone",panel=EmberPanel.Properties,title="配色",draw=Variant}}.Concat(EmberRoomPanels.Properties()).ToArray();
        }

        public virtual EmberWorkbenchExtension[] Extensions(RoomKey room) => _extensions;
        public virtual EmberCanvasStyle Style(RoomKey room,Part p,Shape shape)
        {
            if (!_figure) _figure=Texture(true);
            if (!_tile) _tile=Texture(false);
            bool actor=p.kind=="参照", action=p.kind=="区域";
            var style=new EmberCanvasStyle {role=actor?EmberCanvasRole.Essential:action?EmberCanvasRole.Action:
                shape.visual?EmberCanvasRole.Decoration:p.id=="台面"?EmberCanvasRole.Surface:EmberCanvasRole.Solid,
                gameplay=action || p.kind=="结构",resize=p.kind=="结构" && p.id!="拱门" && p.id!="台面",
                bounds=new Rect(p.anchor+p.visualOffset,p.size),label=p.id,
                tint=p.variant=="冷色"?Color.cyan:p.kind=="图形"?new Color(1,.6f,.25f):Color.white,
                image=actor?_figure:p.id=="台面"?null:_tile};
            if (action) style.tint=p.variant==ICE_SWITCH?Color.cyan:new Color(TriggerTint.r,TriggerTint.g,TriggerTint.b);
            if (action || p.id=="拱门") MapStrips(style,p,shape);
            return style;
        }

        public virtual Shape[] Shapes(Document document,ViewContext view)
        {
            var list=new List<Shape>();
            foreach (var p in document.parts)
            {
                var r=new Rect(p.anchor,p.size);
                var shape=new Shape {ownerId=p.id,id="outline",paths=new[]{Quad(r)}};
                if (p.id=="拱门") shape.paths=new[]{Quad(r),Quad(new Rect(r.min+Vector2.one*1.25f,new Vector2(3.5f,2.5f)),true),
                    Quad(new Rect(r.min+Vector2.right*6.5f,Vector2.one))};
                if (p.id=="台面") shape.paths=new[]{new Contour {open=true,points=new[]{p.anchor,p.anchor+Vector2.right*p.size.x}}};
                if (p.kind=="区域") { shape.normal=Vector2.up; shape.condition="启用 ↑"; }
                if (p.kind!="图形") list.Add(shape);
                if (p.kind=="图形" || p.kind=="参照" || p.kind=="结构" && p.id!="拱门" && p.id!="台面")
                    list.Add(new Shape {ownerId=p.id,id="image",visual=true,paths=new[]{Quad(new Rect(p.anchor+p.visualOffset,p.size))}});
            }
            return list.ToArray();
        }

        public virtual SourceSnapshot Read(RoomKey key)
        {
            string path=PathFor(key);
            var bytes=ApplyTransaction.Read(path);
            var data=bytes==null?new Data {doc=CreateRoom(key.roomId=="arc")}:Codec.Unpack<Data>(bytes);
            if (bytes==null && key.roomId=="gallery") EmberRoomGeometry.Set(data.doc,EmberEnvironment.CATEGORY,"jade");
            if (bytes==null && Initial(key.roomId) is { } room) EmberTone.Write(data.doc,room.initial);
            return new SourceSnapshot {key=key,document=data.doc,revision=data.revision,geometryVersion="1",dependencies="1",
                lineage=Id+"."+key.roomId,fingerprint=Codec.Hash(data),files=new[]{new SourceFile {path=path,
                    rawHash=Codec.HashBytes(bytes),memoryHash=Codec.Hash(data.doc)}}};
        }

        public bool Owns(RoomKey key,string path) => PathFor(key)==path ||
            path.StartsWith(_folder+"appearance-",StringComparison.Ordinal) &&
            System.Text.RegularExpressions.Regex.IsMatch(path.Substring(_folder.Length),@"^appearance-[0-9a-fA-F]{64}\.json$") ||
            Codec.Equal(key,Rooms.First().key) && (path==PresetPath("cool") || path==PresetPath("warm") || path==GraphPath);
        public void Reconcile(RoomKey key,bool committed)
        {
            LoadGraph();
            _undoTone.Clear();
            _redoTone.Clear();
            Read(key);
        }
        public virtual Protection GetProtection(RoomKey key) => new();
        public virtual IEditRule[] Rules(RoomKey key) => new IEditRule[] {new EmberRoomGeometry(this,key)};
        public IApplyBatch Prepare(SourceSnapshot live,Document candidate,Impact impact)
        {
            if (Frame(live.key,candidate).issues.Length!=0) throw new InvalidOperationException("请先修复越界");
            return new Batch {sample=this,revision=live.revision+1,Targets=new[]{new ApplyTarget {
                key=live.key,after=candidate,paths=new[]{PathFor(live.key)}}}};
        }
        public IEnumerable<EmberLevelDescriptor> Discover() => _host==null?Array.Empty<EmberLevelDescriptor>():new[]{_host.Level(Id)};
        public IEnumerable<EmberLevelDiagnostic> Validate(EmberLevelDescriptor level,EmberLevelTrialRequest trial) =>
            Array.Empty<EmberLevelDiagnostic>();
        public EmberLevelDescriptor Create(string folder,string name,EmberLevelDescriptor original) => throw new NotSupportedException();
        public void BeginTrial(EmberLevelTrialRequest frozen) => throw new NotSupportedException();
        public void StopTrial() { }
        public void Dispose()
        {
            EmberLevelAdapters.Unregister(this);
            if (_figure) UnityEngine.Object.DestroyImmediate(_figure);
            if (_tile) UnityEngine.Object.DestroyImmediate(_tile);
            foreach (var entry in _images.Values)
                if (entry.image) UnityEngine.Object.DestroyImmediate(entry.image);
            _images.Clear();
        }
        #endregion
    }
}

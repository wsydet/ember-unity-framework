using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    internal partial class EmberWorkbenchSample : IEmberRoomGeometry,IEmberEnvironmentSource,IEmberCanvasWash
    {
        #region 内部参数
        private readonly string _folder;
        private EmberEnvironmentPreset _preview;
        private sealed class Lease : IDisposable
        {
            internal Action release;
            public void Dispose() { release?.Invoke(); release=null; }
        }
        internal bool Previewing => _preview!=null;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static Vector2 Unit(RoomKey room) => new(room.roomId=="arc"?32:19,14);
        private static EmberRoomModel Model(int x,int y) => new() {id=x+"x"+y,title=x+" × "+y,screens=new Vector2Int(x,y)};
        private static float PortY(Document d) => d.size.y-10;
        private static string Target(RoomKey key) => key.roomId=="arc"?"露台":"回廊";
        private string PresetPath(string id) => _folder+id+".settings";
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public EmberRoomSizes Sizes(RoomKey room,string version,Document doc) => new() {
            version=version, current=EmberRoomGeometry.Stored(doc)??Model(1,1),
            minimum=Vector2Int.one,maximum=new Vector2Int(5,4),customId="custom",
            choices=new[] {Model(1,1),Model(2,1),Model(1,2),Model(2,2)},
            unavailable=version=="1"?"":"不支持几何版本 "+version};

        public Rect Core(RoomKey room,string version,EmberRoomModel model,out Vector2 size)
        {
            size=Vector2.Scale(Unit(room),model.screens);
            return new Rect(Vector2.one,size-Vector2.one*2);
        }

        public bool AbsolutePath(RoomKey key,Part part) => false;
        public Field[] Remap(RoomKey key,Document before,EmberRoomModel model,Vector2 delta) => Array.Empty<Field>();

        public EmberCanvasIssue[] Inspect(RoomKey room,Document doc)
        {
            var issues=new List<EmberCanvasIssue>();
            foreach (var p in doc.parts)
            {
                var min=p.anchor+Vector2.Min(Vector2.zero,p.visualOffset);
                var max=p.anchor+p.size+Vector2.Max(Vector2.zero,p.visualOffset);
                if (min.x<0 || min.y<0 || max.x>doc.size.x || max.y>doc.size.y)
                    issues.Add(new EmberCanvasIssue {message="越界 · "+p.id,member=p.id,point=p.anchor});
            }
            if (room.roomId=="arc" && doc.size.x!=Unit(room).x)
                issues.Add(new EmberCanvasIssue {message="右口 / 1 与边界分离 · 保留连接",point=new Vector2(Unit(room).x,PortY(doc))});
            return issues.ToArray();
        }

        public virtual EmberCanvasFrame Frame(RoomKey room,Document d)
        {
            var unit=Unit(room);
            var issues=Inspect(room,d);
            float w=d.size.x,h=d.size.y;
            bool a=room.roomId=="arc";
            float x=a?unit.x:0, y=PortY(d);
            var screens=Sizes(room,"1",d).current.screens;
            var ports=new[]{new EmberCanvasPort {id="side",start=new Vector2(x,y),end=new Vector2(x,y+3),
                direction=a?Vector2.left:Vector2.right,label=a?"双向 · 右 / 1":"双向 · 左 / 1",target=Target(room),
                error=a && w!=x?"离边":"",protection=new Rect(a?x-1:x,y,1,3)}};
            return new EmberCanvasFrame {camera=new Rect(1,h-13,16,10),
                screens=(from i in Enumerable.Range(0,Mathf.Clamp(screens.x,1,5))
                         from j in Enumerable.Range(0,Mathf.Clamp(screens.y,1,4))
                         select new Rect(new Vector2(i*unit.x,j*unit.y),unit)).ToArray(),
                protection=new[]{new Rect(0,0,w,1),new Rect(0,h-1,w,1),new Rect(0,0,1,h),new Rect(w-1,0,1,h)},
                ports=room.roomId=="gallery"?Array.Empty<EmberCanvasPort>():ports,issues=issues};
        }

        public EmberEnvironmentKind[] Categories(RoomKey key) => new[] {
            new EmberEnvironmentKind {id="jade",label="青绿",preset="cool"},
            new EmberEnvironmentKind {id="amber",label="琥珀",preset="warm"}};

        public string Inherit(RoomKey key,out string source)
        {
            source="示例分区";
            return key.roomId=="deck"?"amber":"jade";
        }

        public bool CanEditPreset(string id) => id=="cool" || id=="warm";
        public EmberEnvironmentPreset ReadPreset(string id)
        {
            if (!CanEditPreset(id)) return null;
            var data=ApplyTransaction.Read(PresetPath(id));
            var preset=data==null?new EmberEnvironmentPreset {id=id,revision="0",parameters=new[]{
                new EmberEnvironmentParameter {id="strength",label="色彩强度",value=.15f,minimum=0,maximum=1}}}
                :Codec.Unpack<EmberEnvironmentPreset>(data);
            preset.references=Rooms.Select(e=>e.key).Where(k=>{
                var field=Read(k).document.properties.SingleOrDefault(f=>f.id==EmberEnvironment.CATEGORY);
                var category=Categories(k).FirstOrDefault(x=>x.id==field?.value) ??
                    Categories(k).Single(x=>x.id==Inherit(k,out _));
                return category.preset==id;
            }).ToArray();
            return preset;
        }

        public IDisposable PreviewEnvironment(RoomKey key,EmberEnvironmentPreset value)
        {
            _preview=value;
            return new Lease {release=()=>{if (ReferenceEquals(_preview,value)) _preview=null;}};
        }

        public void ReplacePreset(EmberEnvironmentPreset expected,EmberEnvironmentParameter[] parameters)
        {
            if (!CanEditPreset(expected.id)) throw new InvalidOperationException();
            var path=PresetPath(expected.id);
            string before=ApplyTransaction.Stamp(path);
            if (!Codec.Equal(ReadPreset(expected.id),expected)) throw new IOException("共享预设已变化");
            var next=Codec.Copy(expected);
            next.revision=Guid.NewGuid().ToString("N");
            next.parameters=parameters;
            next.references=Array.Empty<RoomKey>();
            var key=Rooms.First().key;
            var item=ApplyTransaction.Stage(key,path,before,Codec.Pack(next));
            ApplyTransaction.Write(key,"environment",new List<ApplyTransaction.Item> {item},()=>{
                if (!Codec.Equal(Codec.Unpack<EmberEnvironmentPreset>(ApplyTransaction.Read(path)),next))
                    throw new IOException("预设回读不符");
            },()=>{});
        }

        public Color Wash(RoomKey key,Document document)
        {
            if (_preview==null && EmberTone.Read(document) is { } room)
                return ToneColor(SampleCatalog.Resolve(_graph.chapters[ChapterIndex(key.roomId)],room));
            var p=_preview??EmberEnvironment.Resolve(this,key,document).preset;
            if (p==null) return Color.clear;
            var value=p.parameters[0].value*.42f;
            return p.id=="warm"?new Color(.95f,.47f,.18f,value):new Color(.05f,.7f,.72f,value);
        }
        #endregion
    }
}

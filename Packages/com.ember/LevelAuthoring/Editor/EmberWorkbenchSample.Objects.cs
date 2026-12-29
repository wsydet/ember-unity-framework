using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    internal partial class EmberWorkbenchSample : IEmberObjectSource,IEmberAppearanceSource,IEmberFragmentSource
    {
        #region 内部参数
        internal string ActiveSlot => _slot;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private string ArtPath(string slot) => _folder+"appearance-"+Codec.Hash(slot)+".json";

        private static Shape[] Region(Part p,ViewContext view)
        {
            bool enabled=p.fields.Single(f=>f.id=="enabled").value=="true";
            string phase=p.fields.Single(f=>f.id=="phase").value;
            bool active=enabled && (string.IsNullOrEmpty(view.phase) || phase=="any" || phase==view.phase);
            string direction=p.fields.Single(f=>f.id=="direction").value;
            return p.path.Select((point,index)=>new Shape {id="segment"+index,primary=true,
                paths=new[]{Quad(new Rect(p.anchor+point,new Vector2(.75f,p.size.y)))},
                normal=direction=="up"?Vector2.up:Vector2.right,inactive=!active,
                purpose="trigger",condition=(active?"启用":"关闭")+" · "+phase,
                referencePoint=p.fields.Single(f=>f.id=="point").value}).ToArray();
        }

        private static EmberObjectType Type(string id,string title,string key,bool safe) => new()
        {
            id=id,title=title,category="感应区",layerRole="区域",visualKey=key,rebuild=safe,reset=safe,
            create=()=>new Part {size=new Vector2(2,1),path=new[]{Vector2.zero,new Vector2(1.25f,0)}},
            minPoints=1,maxPoints=4,
            fields=new[]{
                new EmberObjectField {id="enabled",title="启用",type="bool",initial="true"},
                new EmberObjectField {id="direction",title="方向",type="choice",choices=new[]{"up","right"},initial="up"},
                new EmberObjectField {id="point",title="判定点",type="choice",choices=new[]{"center","feet"},initial="feet"},
                new EmberObjectField {id="phase",title="阶段",type="choice",choices=new[]{"any","first","second"},initial="any"},
                new EmberObjectField {id="delay",title="延时 (秒)",type="number",min=0,max=60,initial="0"}
            },
            ports=new[]{new EmberObjectPort {id="base",relation="anchor",socket="top",kinds=new[]{"结构"},follow=true}},
            validate=(p,d)=>p.path.Any(v=>v.x<0 || v.y<0 || v.x+.75f>p.size.x || v.y+1>p.size.y) ||
                p.size!=new Vector2(2,1) || p.cells.Length!=0 ? "区域或路径超出范围" :
                p.path.Any(v=>p.path.Count(other=>Mathf.Abs(v.x-other.x)<.75f)>1) ? "作用区重叠" : null,
            shapes=Region,
            observations=(p,view)=>new[]{new Shape {id="route",purpose="路径",displayLayerId="参照",
                paths=new[]{new Contour {open=true,points=new[]{p.anchor,p.anchor+Vector2.right*p.size.x}}}}},
            style=(p,s)=>new EmberCanvasStyle {role=EmberCanvasRole.Action,gameplay=true,label=title}
        };
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public virtual EmberObjectCatalog Objects(RoomKey room,string slot) => new()
        {
            revision="2",
            legacy=p=>p.kind is "区域" or "图形" or "结构" or "参照",
            types=new[]{Type("paired","双段感应","signal",true),Type("fixed","静态感应","indicator",false),
                Type("bare","白盒感应","bare",true)}
        };

        public virtual EmberFragmentPolicy Fragments(EmberObjectContext context) => new()
        {
            libraryId=Id,revision="1",making=true,
            describe=p=>p.version!=1 || p.id is "拱门" or "台面" ? null :
                p.kind is "结构" or "图形" or "区域" ? new EmberFragmentType {art=p.kind=="图形",making=true} :
                context.Find(p) is { } type ? new EmberFragmentType {making=type.reset && type.rebuild,
                    values=type.fields.Select(f=>f.id).ToArray()} : null
        };

        public virtual EmberAppearanceMap Appearance(string slot)
        {
            var path=ArtPath(slot);
            if (!_tile) _tile=Texture(false);
            var map=new EmberAppearanceMap {revision="1",fallback="暖",
                items=(from key in new[]{"signal","indicator","bare"} from variant in new[]{"暖","冷"}
                    select new EmberAppearanceItem {key=key,variant=variant,revision="1",risks=Array.Empty<string>(),
                        image=key=="bare"?null:_tile,tint=variant=="冷"?Color.cyan:new Color(1,.65f,.32f)}).ToArray(),
                references=()=>EmberFragmentLibrary.ReferencesFor(Id,Rooms.Select(r=>r.key))};
            map.ReadHistory(path);
            return map;
        }
        #endregion
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    public sealed partial class EmberRoomCanvas
    {
        #region 内部参数
        private int _libraryControl;
        private string _libraryStamp;
        private readonly EmberObjectPanels _objects=new();
        internal EmberAppearancePlan AppearancePreview;
        internal EmberObjectContext Objects => new(_provider,Key,_edit.Slot,AppearancePreview?.Preview);
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private void ReleaseLibrary()
        {
            if (_libraryControl!=0 && GUIUtility.hotControl==_libraryControl) GUIUtility.hotControl=0;
            _libraryControl=0;
        }

        private bool Transfer(Event e,int id,bool inside)
        {
            if (_libraryControl==0) return false;
            if (e.type is EventType.Ignore or EventType.MouseLeaveWindow or EventType.MouseDown ||
                e.type is EventType.MouseDrag or EventType.MouseUp && e.button!=0 ||
                e.rawType==EventType.MouseUp && e.type!=EventType.MouseUp || GUIUtility.hotControl!=_libraryControl ||
                e.type==EventType.KeyDown && e.keyCode==KeyCode.Escape) { Cancel(); return false; }
            if (e.type==EventType.MouseUp) { ReleaseLibrary(); return true; }
            if (e.type!=EventType.MouseDrag || !inside) return false;
            if (_libraryStamp!=Objects.Stamp+Codec.Hash(_provider.Read(Key))+Edit.Version)
                throw new InvalidOperationException("拖动期间来源变更");
            ReleaseLibrary();
            Down(e);
            _button=0;
            GUIUtility.hotControl=_control=id;
            return true;
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        /// <summary>在本窗口库条目的 MouseDown 调用。点击选型，拖入后由画布接管至抬起。</summary>
        public void ArmLibraryTool(string tool)
        {
            if (Page!="" || Event.current.type!=EventType.MouseDown || Event.current.button!=0)
                throw new InvalidOperationException("请从当前房间的库条目拖入");
            SelectTool(EmberCanvasMode.Move,tool);
            _libraryStamp=Objects.Stamp+Codec.Hash(_provider.Read(Key))+Edit.Version;
            GUI.FocusControl(null);
            EditorGUIUtility.editingTextField=false;
            GUIUtility.hotControl=_libraryControl=GUIUtility.GetControlID(FocusType.Passive);
            Event.current.Use();
        }

        public void JumpTo(RoomKey room,string slot,string member,Vector2 point)
        {
            if (Making!=null) throw new InvalidOperationException("制作中请返回工作台定位");
            Jump(room,slot);
            var c=Workbench.Current;
            if (c==null || c.Edit.Slot!=slot || !Codec.Equal(c.Key,room)) throw new InvalidOperationException("定位目标变化");
            var d=c.Edit.Snapshot();
            var p=d.parts.FirstOrDefault(x=>x.id==member);
            bool writable=p!=null && c.Objects.Error(p,d)==null &&
                Selection.Reason(d,p,c.Scope,c.Objects.Protection())==null;
            c.Locate(p?.anchor??point,writable?member:null);
            if (!writable) c.Status="仅定位 · "+member;
        }
        #endregion
    }

    internal sealed class EmberObjectPanels
    {
        #region 内部参数
        private const string TOOL="ember.object.place";
        private string _search="",_picked,_basis,_key,_choice,_bufferStamp;
        private Part _buffer,_prototype;
        private int _range;
        private bool _available;
        internal readonly EmberWorkbenchExtension[] Extensions;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static Layer LayerFor(Document doc,Scope s,EmberObjectType t)
        {
            var list=doc.layers.Where(x=>x.role==t.layerRole && s.Includes(x.id)).ToArray();
            return list.Length==1?list[0]:list.FirstOrDefault(x=>x.id==s.active);
        }

        internal static string LayerBlock(Layer layer,Scope scope,Protection protection)
        {
            if (!string.IsNullOrEmpty(layer.readOnlyReason)) return layer.readOnlyReason;
            if (!string.IsNullOrEmpty(scope.reason)) return scope.reason;
            if (!string.IsNullOrEmpty(protection.reason)) return protection.reason;
            return scope.layers.Contains(layer.id) || protection.layers.Contains(layer.id)
                ? layer.id+" 层已锁定" : null;
        }

        private void Place(EmberRoomCanvas c,EventType type,Vector2 point)
        {
            if (type==EventType.MouseUp) return;
            var context=c.Objects;
            var t=context.Types.Single(x=>x.id==_picked && x.current);
            if (_basis!=context.Stamp) throw new InvalidOperationException("目录已变化，请重新选型");
            var doc=c.Edit.Snapshot();
            var layer=LayerFor(doc,c.Scope,t) ?? throw new InvalidOperationException("请选择唯一目标层 "+t.layerRole);
            var block=LayerBlock(layer,c.Scope,context.Protection());
            if (block!=null) throw new InvalidOperationException(block);
            var cmd=c.Gesture;
            cmd.kind="replace";
            cmd.candidate=doc;
            var part=Codec.Copy(_prototype);
            part.id=cmd.operationId;
            part.layerId=layer.id;
            part.anchor=c.Snap<=0?point:(Vector2)Vector2Int.RoundToInt(point/c.Snap)*c.Snap;
            cmd.candidate.parts=cmd.candidate.parts.Append(part).ToArray();
            c.Propose(cmd);
        }

        private void Library(EmberRoomCanvas c)
        {
            var ctx=c.Objects;
            var doc=c.Edit.Snapshot();
            var scope=c.Scope;
            var protection=ctx.Protection();
            EmberWorkbenchGUI.Group("对象库 · 点击或拖入");
            _search=EditorGUILayout.TextField(_search,EditorStyles.toolbarSearchField);
            _available=GUILayout.Toggle(_available,"仅可用");
            foreach (var t in ctx.Types)
            {
                string label=t.title+" · "+t.category;
                if ((label+t.id+t.layerRole).IndexOf(_search,StringComparison.OrdinalIgnoreCase)<0) continue;
                var layer=LayerFor(doc,scope,t);
                string reason=!t.current?"旧版只读":t.create==null?"无工厂":c.Making!=null && !(t.reset && t.rebuild)?
                    "需返回非 Play 编辑":layer==null?"选择 "+t.layerRole+" 层":
                    LayerBlock(layer,scope,protection)??t.readOnlyReason;
                if (_available && !string.IsNullOrEmpty(reason)) continue;
                var art=ctx.Map?.ResolveBinding(c.Key,t.visualKey);
                var rect=EditorGUILayout.GetControlRect(false,46);
                var image=art?.Problem==null && art?.item!=null?art.item.image:t.icon;
                EmberWorkbenchGUI.ResourceRow(rect,image,art?.item?.tint??Color.white,label,
                    t.layerRole+" · v"+t.version+" "+(art?.Problem??art?.variant),
                    _picked==t.id && c.Scope.tool==TOOL,reason,label+" · "+t.id);
                if (!GUI.enabled || Event.current.type!=EventType.MouseDown || Event.current.button!=0 || !rect.Contains(Event.current.mousePosition)) continue;
                if (!string.IsNullOrEmpty(reason)) { c.Notice(reason,MessageType.Warning); continue; }
                _picked=t.id;
                _basis=ctx.Stamp;
                _prototype=t.Create("preview",layer.id,Vector2.zero);
                c.ArmLibraryTool(TOOL);
                c.Status="已选择 "+t.title+" · 点击画布或拖入放置";
                c.Repaint();
            }
            if (_prototype!=null && c.Scope.tool==TOOL && _basis==ctx.Stamp)
                Ports(ctx.Find(_prototype),_prototype,c.Edit.Snapshot());
            foreach (var p in doc.parts.Where(p=>ctx.Find(p)!=null))
            {
                var error=ctx.Error(p,doc) ?? Selection.Reason(doc,p,scope,protection);
                if (!GUILayout.Button(ctx.Find(p).title+" · "+p.anchor.ToString("F2"))) continue;
                c.SelectTool(EmberCanvasMode.Move);
                c.Locate(p.anchor,error==null?p.id:null);
                c.Right=true;
                c.RightScroll=Vector2.zero;
                if (error!=null) c.Notice(error,MessageType.Warning);
                else c.Status="定位 · "+p.id;
                GUIUtility.ExitGUI();
            }
        }

        private static string Pick(string value,IEnumerable<string> values)
        {
            var options=values.Distinct().ToArray();
            int prior=Array.IndexOf(options,value??"");
            int next=EditorGUILayout.Popup(prior,options.Select(x=>string.IsNullOrEmpty(x)?"继承 / 无":x).ToArray());
            return next<0?value:options[next];
        }

        private static void Ports(EmberObjectType t,Part p,Document d)
        {
            foreach (var port in t.ports)
            {
                GUILayout.Label("关联 · "+port.id+(port.required?" *":""));
                var old=p.bindings.SingleOrDefault(x=>x.id==port.id);
                var target=Pick(old?.ownerId,d.parts.Where(x=>x.id!=p.id && port.kinds.Contains(x.kind) &&
                    port.accepts?.Invoke(x)!=false).Select(x=>x.id).Prepend(""));
                if (target==(old?.ownerId??"")) continue;
                var list=p.bindings.Where(x=>x.id!=port.id).ToList();
                if (!string.IsNullOrEmpty(target)) list.Add(new Binding {id=port.id,ownerId=target,required=port.required,
                    socket=port.socket,relation=port.relation,follow=port.follow});
                p.bindings=list.ToArray();
            }
        }

        private void Properties(EmberRoomCanvas c,EmberObjectContext ctx,Document d,Part p)
        {
            var t=ctx.Find(p);
            var error=ctx.Error(p,d);
            if (error!=null) { EditorGUILayout.HelpBox(error,MessageType.Warning); return; }
            if (t==null && string.IsNullOrEmpty(p.visualKey)) return;
            var stamp=Codec.Hash(p)+ctx.Stamp+c.Edit.Version;
            if (_bufferStamp!=stamp) { _bufferStamp=stamp; _buffer=Codec.Copy(p); }
            if (t!=null)
            {
                GUILayout.Label(t.title+" · v"+t.version,EditorStyles.boldLabel);
                if (c.Making!=null && !(t.reset && t.rebuild)) { GUILayout.Label("未声明安全重建及重试"); return; }
                if (c.Mode!=EmberCanvasMode.Visual)
                {
                    foreach (var f in t.fields)
                    {
                        var field=_buffer.fields.Single(x=>x.id==f.id);
                        GUILayout.Label(f.title??f.id);
                        field.value=f.type=="bool"?Pick(field.value,new[]{"true","false"}):
                            f.type=="choice"?Pick(field.value,f.choices):EditorGUILayout.TextField(field.value);
                    }
                    Ports(t,_buffer,d);
                    for (int i=0;i<_buffer.path.Length;i++)
                        _buffer.path[i]=EditorGUILayout.Vector2Field("局部点 "+(i+1),_buffer.path[i]);
                    if (_buffer.path.Length<t.maxPoints && GUILayout.Button("新增控制点"))
                        _buffer.path=_buffer.path.Append(Vector2.zero).ToArray();
                    if (_buffer.path.Length>t.minPoints && GUILayout.Button("移除末点"))
                        _buffer.path=_buffer.path.Take(_buffer.path.Length-1).ToArray();
                    t.handles?.Invoke(c,_buffer);
                }
            }
            if (ctx.Map!=null && c.Mode!=EmberCanvasMode.Gameplay && !string.IsNullOrEmpty(p.visualKey))
            {
                var resolved=ctx.Map.Resolve(c.Key,p);
                GUILayout.Label(p.visualKey+" · "+resolved.source+" / "+resolved.variant);
                if (t!=null && t.visualKeys.Length>0) _buffer.visualKey=Pick(_buffer.visualKey,t.visualKeys.Prepend(t.visualKey));
                _buffer.variant=Pick(_buffer.variant,ctx.Map.items.Where(x=>x.key==_buffer.visualKey).Select(x=>x.variant).Prepend(""));
                _buffer.visualOffset=EditorGUILayout.Vector2Field("图形偏移",_buffer.visualOffset);
            }
            if (GUILayout.Button("预览参数"))
            {
                c.Cancel();
                var cmd=c.Begin();
                cmd.kind="replace";
                cmd.candidate=d.Copy();
                var edited=Codec.Copy(_buffer);
                if (c.Mode==EmberCanvasMode.Visual)
                {
                    edited=Codec.Copy(p);
                    edited.variant=_buffer.variant;
                    edited.visualKey=_buffer.visualKey;
                    edited.visualOffset=_buffer.visualOffset;
                }
                if (c.Mode==EmberCanvasMode.Gameplay)
                {
                    edited.variant=p.variant;
                    edited.visualKey=p.visualKey;
                    edited.visualOffset=p.visualOffset;
                }
                var projection=Codec.Copy(p);
                projection.variant=edited.variant;
                projection.visualKey=edited.visualKey;
                projection.visualOffset=edited.visualOffset;
                cmd.visualOnly=Codec.Equal(projection,edited);
                cmd.candidate.parts=cmd.candidate.parts.Select(x=>x.id==p.id?edited:x).ToArray();
                c.Propose(cmd);
                GUIUtility.ExitGUI();
            }
            if (c.Preview!=null && c.Gesture==null && c.FieldName==null && GUILayout.Button("确认参数"))
            { c.Confirm(); GUIUtility.ExitGUI(); }
            if (GUILayout.Button("还原输入")) { c.Cancel(); _bufferStamp=null; GUIUtility.ExitGUI(); }
        }

        private void Shared(EmberRoomCanvas c,EmberAppearanceMap map)
        {
            EmberWorkbenchGUI.Group("共享表现 · "+c.Edit.Slot);
            if (c.Making!=null) { GUILayout.Label("共享换图请返回工作台"); return; }
            var plan=c.AppearancePreview;
            if (plan!=null)
            {
                if (!string.IsNullOrEmpty(plan.Block)) EditorGUILayout.HelpBox(plan.Block,MessageType.Warning);
                else if (GUILayout.Button("确认批次"))
                {
                    EmberAppearance.Confirm(plan);
                    c.Cancel();
                    GUIUtility.ExitGUI();
                }
                if (GUILayout.Button("取消预览")) { c.Cancel(); GUIUtility.ExitGUI(); }
                foreach (var row in plan.Changes)
                {
                    var label=row.room.roomId+" / "+row.room.placementId+" "+row.origin+" "+row.member+" / "+row.key+
                        " "+row.before+" → "+row.after+" "+row.problem+
                        (row.footprint==null?"":"\n"+string.Join(" ",row.footprint.Select(x=>x.ToString())));
                    if (GUILayout.Button(label,EditorStyles.wordWrappedLabel))
                    { c.JumpTo(row.room,c.Edit.Slot,row.member,row.point); GUIUtility.ExitGUI(); }
                }
                return;
            }
            _range=GUILayout.Toolbar(_range,new[]{"整套","单键","本房"});
            var keys=map.items.Select(x=>x.key).Distinct().ToArray();
            if (keys.Length==0) return;
            if (!keys.Contains(_key)) _key=keys[0];
            if (_range==1) _key=Pick(_key,keys);
            _choice=Pick(_choice,map.items.Where(x=>_range!=1 || x.key==_key).Select(x=>x.variant).Prepend(""));
            void Review(int direction)
            {
                c.Cancel();
                var selection=Codec.Copy(map.history.Current);
                selection.Choose(_choice??"",_range==2?c.Key:null,_range==1?_key:null);
                c.AppearancePreview=EmberAppearance.Review(c.Edit,selection,direction);
                c.Repaint();
                GUIUtility.ExitGUI();
            }
            if (GUILayout.Button("预览引用及缺口")) Review(0);
            if (map.history.cursor>0 && GUILayout.Button("回切表现")) Review(-1);
            if (map.history.cursor+1<map.history.entries.Length && GUILayout.Button("重做表现")) Review(1);
        }

        private void Inspector(EmberRoomCanvas c)
        {
            var ctx=c.Objects;
            var d=c.Edit.Snapshot();
            if (c.Scope.selection.Length==1 && c.AppearancePreview==null)
            {
                var p=d.parts.FirstOrDefault(x=>x.id==c.Scope.selection[0]);
                if (p!=null) Properties(c,ctx,d,p);
            }
            if (ctx.Map!=null && c.Preview==null) Shared(c,ctx.Map);
            foreach (var part in d.parts)
            {
                string reason=ctx.Error(part,d) ?? (string.IsNullOrEmpty(part.visualKey)?null:ctx.Map?.Resolve(c.Key,part).Problem);
                if (reason!=null && GUILayout.Button(c.Key.roomId+" / "+part.id+" / "+part.visualKey+" "+reason,EditorStyles.wordWrappedLabel))
                { c.Locate(part.anchor,ctx.Error(part,d)==null?part.id:null); GUIUtility.ExitGUI(); }
            }
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        internal EmberObjectPanels()
        {
            Extensions=new[]{
                new EmberWorkbenchExtension {id=TOOL,panel=EmberPanel.Objects,layout=Library,pointer=Place,allowInMaking=true},
                new EmberWorkbenchExtension {id="ember.object.form",panel=EmberPanel.Properties,layout=Inspector,allowInMaking=true}
            };
        }
        #endregion
    }
}

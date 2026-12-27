using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{

    internal sealed class EmberFragmentPanel
    {
        #region 内部参数
        internal readonly EmberWorkbenchExtension Tool;
        internal Rect[] Clearance { get; private set; }=Array.Empty<Rect>();
        private readonly Dictionary<string,string> _layers=new(),_bindings=new();
        private readonly HashSet<string> _omit=new();
        private EmberFragment[] _entries;
        private readonly List<string> _errors=new();
        private EmberFragment _picked;
        private string _library,_search="",_name="新蓝图",_tags="";
        private bool _art,_mirror,_capture,_details;
        private Vector2 _anchor;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private void Place(EmberRoomCanvas c,EventType type,Vector2 point)
        {
            if (type==EventType.MouseUp) return;
            var command=c.Gesture;
            if (_picked==null) throw new InvalidOperationException("请先选择蓝图");
            if (type==EventType.MouseDown) EmberFragmentPlacement.Begin(command,_picked,_mirror,_layers,_bindings);
            command.to=c.Snap>0?(Vector2)Vector2Int.RoundToInt(point/c.Snap)*c.Snap:point;
            c.Propose(command);
            var policy=c.Objects.Fragments;
            if (policy.clearance!=null)
            {
                var d=c.Preview.After.Copy();
                var conditions=Codec.Copy(_picked).conditions;
                if (_mirror && conditions.Length>0) policy.mirrorConstraints(conditions);
                Clearance=policy.clearance(d,d.groups.Last(),conditions)??Array.Empty<Rect>();
            }
            else Clearance=Array.Empty<Rect>();
        }

        private void Pick(EmberFragment item)
        {
            _picked=item;
            _layers.Clear();
            _bindings.Clear();
            _mirror=false;
        }

        private static void Choose(string label,string key,string[] options,Dictionary<string,string> map,bool automatic)
        {
            GUILayout.Label(label,EditorStyles.miniBoldLabel);
            var list=new[]{options.Length==0?"无兼容目标":"请选择"}.Concat(options).ToArray();
            int index=map.TryGetValue(key,out var value)?Array.IndexOf(list,value):automatic && options.Length==1?1:0;
            int next=EditorGUILayout.Popup(Math.Max(0,index),list);
            if (next>0) map[key]=list[next]; else map.Remove(key);
        }

        private void Mapping(EmberObjectContext ctx,Document doc)
        {
            var policy=ctx.Fragments;
            bool safe=_picked.conditions.Length==0 || policy.mirrorConstraints!=null;
            foreach (var p in _picked.parts)
            {
                var t=policy.Type(p);
                safe&=t.mirror!=null;
                if (EmberLevelEditSession.Playing && !t.making) GUILayout.Label("不可制作 · "+p.kind);
            }
            using (new EditorGUI.DisabledScope(!safe))
                _mirror=GUILayout.Toggle(_mirror && safe,safe?"水平镜像":"成员或约束不支持镜像");
            foreach (var l in _picked.layers)
                Choose(l.role+" · "+l.purpose,l.id,EmberFragmentPlacement.Targets(policy,l,doc).Select(x=>x.id).ToArray(),_layers,true);
            foreach (var s in _picked.external)
                Choose("外部 "+s.id+" · "+s.kind,s.id,EmberFragmentPlacement.Targets(policy,s,doc).Select(x=>x.id).ToArray(),_bindings,false);
            foreach (var condition in _picked.conditions)
                GUILayout.Label(condition.id+" · "+condition.value,EditorStyles.wordWrappedMiniLabel);
            GUILayout.Label("来源锚点 "+_picked.reference.ToString("F2"),EditorStyles.miniLabel);
            _details=EditorGUILayout.Foldout(_details,"修订与出处",true);
            if (_details)
                GUILayout.Label(_picked.libraryId+" / "+_picked.id+" v"+_picked.revision+" · "+_picked.Hash+
                    "\n源 "+_picked.origin,EditorStyles.wordWrappedMiniLabel);
        }

        private void Capture(EmberRoomCanvas c,Document doc,EmberFragmentPolicy policy)
        {
            _capture=EditorGUILayout.Foldout(_capture,"存为蓝图 · "+c.Scope.selection.Length+" 项",true);
            if (!_capture) return;
            _name=EditorGUILayout.TextField(_name);
            GUILayout.Label("标签",EditorStyles.miniLabel);
            _tags=EditorGUILayout.TextField(_tags);
            _anchor=EditorGUILayout.Vector2Field("共同锚点",_anchor);
            var selected=doc.parts.Where(p=>c.Scope.selection.Contains(p.id)).ToArray();
            foreach (var g in doc.groups.Where(g=>g.members.Intersect(c.Scope.selection).Any() &&
                g.members.Except(c.Scope.selection).Any()))
            {
                if (!GUILayout.Button("选整组 · "+g.members.Length+" 项",GUILayout.Height(22))) continue;
                var scope=c.Scope;
                var protection=c.Objects.Protection();
                foreach (var id in g.members)
                {
                    var part=doc.Get(id);
                    var reason=Selection.Reason(doc,part,scope,protection) ?? c.Objects.Error(part,doc);
                    if (reason!=null) throw new InvalidOperationException("无法选整组 "+id+" "+reason);
                }
                scope.selection=scope.selection.Union(g.members).ToArray();
                c.SetScope(scope);
                _anchor=g.pivot;
                _omit.Clear();
                GUIUtility.ExitGUI();
            }
            if (selected.Length!=0 && GUILayout.Button("取组轴或首项位置"))
                _anchor=doc.groups.FirstOrDefault(g=>g.members.Contains(selected[0].id))?.pivot??selected[0].anchor;
            _art=GUILayout.Toolbar(_art?1:0,new[]{"仅玩法","带美术"})==1;
            var ids=new List<string>();
            foreach (var layer in selected.GroupBy(p=>p.layerId))
            {
                var allowed=layer.Where(p=>_art || policy.describe(Codec.Copy(p))?.art!=true).ToArray();
                if (allowed.Length==0) continue;
                if (!GUILayout.Toggle(!_omit.Contains(layer.Key),layer.Key+" · "+allowed.Length))
                { _omit.Add(layer.Key); continue; }
                _omit.Remove(layer.Key);
                foreach (var p in allowed)
                {
                    ids.Add(p.id);
                    GUILayout.Label(p.id+" "+p.kind+" "+(p.anchor-_anchor).ToString("F2")+
                        string.Concat(p.bindings.Select(b=>" → "+b.ownerId)),EditorStyles.wordWrappedMiniLabel);
                }
            }
            if (selected.Any(p=>ids.Contains(p.id) && p.bindings.Any(b=>!ids.Contains(b.ownerId))))
                GUILayout.Label("缺少关联项，补选或在放置时绑定",EditorStyles.wordWrappedMiniLabel);
            foreach (var p in doc.parts.Where(p=>!ids.Contains(p.id) && p.bindings.Any(b=>ids.Contains(b.ownerId))))
                GUILayout.Label("未包含附着项 "+p.id,EditorStyles.wordWrappedMiniLabel);
            using (new EditorGUI.DisabledScope(ids.Count==0))
            {
                bool save=GUILayout.Button("另存新蓝图");
                if (save || _picked!=null && GUILayout.Button("更新选中版本 → v"+(_picked.revision+1)))
                {
                    Pick(EmberFragmentLibrary.Save(c.Edit,ids.ToArray(),_anchor,_name,_tags,save?null:_picked));
                    _entries=null;
                    _capture=false;
                    c.Status="已保存 "+_name+" v"+_picked.revision;
                    c.Repaint();
                    GUIUtility.ExitGUI();
                }
            }
        }

        private static void Thumbnail(EmberObjectContext ctx,EmberFragment f,Rect area)
        {
            EditorGUI.DrawRect(area,new Color(.07f,.1f,.12f));
            var bounds=new Bounds(Vector3.zero,Vector3.one*.15f);
            foreach (var p in f.parts)
            {
                bounds.Encapsulate(p.anchor);
                bounds.Encapsulate(p.anchor+Vector2.Max(p.size,Vector2.one*.5f));
            }
            float scale=Mathf.Min(area.width/bounds.size.x,area.height/bounds.size.y)*.86f;
            Vector2 Point(Vector2 v) => area.center+Vector2.Scale(v-(Vector2)bounds.center,new Vector2(scale,-scale));
            foreach (var p in f.parts.OrderBy(x=>x.order))
            {
                var art=string.IsNullOrEmpty(p.visualKey)?null:ctx.Map?.Resolve(ctx.Room,p);
                var size=Vector2.Max(p.size,Vector2.one*.5f);
                var r=new Rect(Point(p.anchor+p.visualOffset+Vector2.up*size.y),size*scale);
                EditorGUI.DrawRect(r,art?.Problem!=null?Color.magenta:art?.item.tint??new Color(.26f,.66f,.63f));
                if (art?.item?.image && art.Problem==null)
                {
                    var old=GUI.color;
                    GUI.color=art.item.tint;
                    GUI.DrawTextureWithTexCoords(r,art.item.image,art.item.uv);
                    GUI.color=old;
                }
            }
            EditorGUI.DrawRect(new Rect(Point(Vector2.zero)-Vector2.one*2,Vector2.one*4),Color.yellow);
        }

        private void Layout(EmberRoomCanvas c)
        {
            try
            {
                var ctx=c.Objects;
                var policy=ctx.Fragments;
                var doc=c.Edit.Snapshot();
                if (_library!=policy.libraryId) { _library=policy.libraryId; _entries=null; Pick(null); }
                if (c.Making==null) Capture(c,doc,policy);
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label("蓝图库",EditorStyles.boldLabel);
                    if (GUILayout.Button("刷新",GUILayout.Width(48))) { _entries=null; Pick(null); }
                }
                _search=EditorGUILayout.TextField(_search,EditorStyles.toolbarSearchField);
                if (_entries==null)
                {
                    _errors.Clear();
                    _entries=EmberFragmentLibrary.Read(_library,_errors.Add);
                }
                foreach (var error in _errors) GUILayout.Label(error,EditorStyles.wordWrappedMiniLabel);
                foreach (var f in _entries)
                {
                    string text=f.title+" v"+f.revision+" "+f.tags+" "+f.id+" "+f.libraryId+
                        string.Join(" ",f.parts.Select(p=>p.kind))+string.Join(" ",f.layers.Select(l=>l.role+" "+l.purpose));
                    if (text.IndexOf(_search,StringComparison.OrdinalIgnoreCase)<0) continue;
                    var r=EditorGUILayout.GetControlRect(false,52);
                    if (_picked?.id==f.id && _picked.revision==f.revision)
                        EditorGUI.DrawRect(r,new Color(.12f,.38f,.39f));
                    Thumbnail(ctx,f,new Rect(r.x+2,r.y+3,64,46));
                    GUI.Label(new Rect(r.x+70,r.y+4,r.width-70,20),f.title+" v"+f.revision);
                    GUI.Label(new Rect(r.x+70,r.y+24,r.width-70,20),f.id.Substring(0,Math.Min(f.id.Length,6))+" · "+f.parts.Length+" 项",EditorStyles.miniLabel);
                    var e=Event.current;
                    if (e.type==EventType.MouseDown && e.button==0 && r.Contains(e.mousePosition))
                    {
                        Pick(f);
                        c.ArmLibraryTool(Tool.id);
                        c.Repaint();
                    }
                }
                if (_entries.Length==0) GUILayout.Label("选择成员，展开「存为蓝图」",EditorStyles.wordWrappedMiniLabel);
                if (_picked!=null) Mapping(ctx,doc);
            }
            catch (ExitGUIException) { throw; }
            catch (Exception ex) { c.Status=ex.Message; GUILayout.Label(ex.Message,EditorStyles.wordWrappedMiniLabel); }
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        internal EmberFragmentPanel()
        {
            Tool=new EmberWorkbenchExtension {id="ember.fragment",title="蓝图",panel=EmberPanel.Fragments,
                layout=Layout,pointer=Place,allowInMaking=true};
        }
        #endregion
    }
}

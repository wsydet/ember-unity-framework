using System;
using System.Linq;
using Ember.LevelAuthoring.Editor.Editing;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.PaletteExample
{
    /// <summary>来源注册完成后持有本对象，解绑来源前 Dispose。示例素材使用房间示例的结构和区域层。</summary>
    public sealed class EmberPaletteExample : IEmberWorkspacePalette,IEmberWorkspaceDrop,IDisposable
    {
        #region 内部参数
        private readonly IEmberWorkspaceRegistration _registration;
        private readonly IEmberToneWorld _world;
        private readonly EmberTonePanel _panel=new();
        private readonly EmberTonePalette _palette=new();
        private static readonly string[] Categories={"地形","交互物"};
        private int _category;
        private long _binding;
        private string _armed,_selected,_message;
        private Vector2 _scroll;
        public bool ResetArtVisibility => true;
        public bool Available { get; set; }=true;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private void Report(EmberWorkspaceResult result) => _message=result.Reason;

        private void Tile(Rect rect,string key,string label,EmberWorkspaceCommands commands)
        {
            var e=Event.current;
            GUI.Box(rect,(_selected==key?"●  ":"")+label);
            if (e.button!=0) return;
            if (e.type==EventType.MouseDown && rect.Contains(e.mousePosition))
            {
                _armed=key;
                _selected=key;
                e.Use();
            }
            else if (e.type==EventType.MouseDrag && _armed==key)
            {
                _armed=null;
                _selected=null;
                Report(commands.Drag(key));
            }
            else if (e.type==EventType.MouseUp) _armed=null;
        }

        private void Tools(EmberWorkspaceContext view,EmberWorkspaceCommands commands)
        {
            var area=view.Area;
            var scope=view.Scope;
            var layers=view.Snapshot().layers;
            var left=new Rect(area.x,area.y,Mathf.Min(220,area.width*.55f),area.height);
            _scroll=GUI.BeginScrollView(left,_scroll,new Rect(0,0,198,34+layers.Length*54));
            try
            {
                GUI.Label(new Rect(4,0,180,24),"图层  /  编辑范围",EditorStyles.boldLabel);
                int row=0;
                foreach (var layer in layers)
                {
                    string id=layer.id;
                    float y=26+54*row++;
                    if (GUI.Button(new Rect(2,y,190,22),(scope.active==id?"●  ":"")+id))
                        Report(commands.Layer(EmberLayerAction.Single,id));
                    void Toggle(int n,string title,EmberLayerAction action,bool value)
                    {
                        if (GUI.Toggle(new Rect(2+n*48,y+23,48,21),value,title,EditorStyles.miniButton)!=value)
                            Report(commands.Layer(action,id,!value));
                    }
                    Toggle(0,"显",EmberLayerAction.Visible,!scope.hidden.Contains(id));
                    Toggle(1,"淡",EmberLayerAction.Dim,scope.dimmed.Contains(id));
                    Toggle(2,"独",EmberLayerAction.Solo,scope.solo==id);
                    Toggle(3,"锁",EmberLayerAction.Lock,scope.layers.Contains(id));
                }
            }
            finally { GUI.EndScrollView(); }
            float x=left.xMax+5,w=area.xMax-x-5;
            Rect Row(float y,float height=22) => new(x,area.y+y,w,height);
            GUI.Label(Row(0),"素材  /  拖到房间或点选放置",EditorStyles.boldLabel);
            if (_world?.Catalog==null)
            {
                Tile(Row(28,38),"block","■  地块 · 结构",commands);
                Tile(Row(71,38),"switch","◆  机关 · 区域",commands);
            }
            else
            {
                int category=GUI.Toolbar(Row(26),_category,Categories);
                if (_binding!=view.Stamp.Binding || category!=_category)
                {
                    _binding=view.Stamp.Binding;
                    _category=category;
                    _selected=null;
                }
                var current=_world.Catalog.Resolve(_world.Chapter(view).Settings,EmberTone.Read(view));
                _palette.Draw(Row(52,Mathf.Max(120,area.height-110)),view,commands,
                    _world.Catalog,Categories[_category],current.ToneId);
                _selected=_palette.Selected;
            }
            float bottom=_world?.Catalog==null?120:Mathf.Max(172,area.height-56);
            if (GUI.Button(Row(bottom),view.White?"切换美术":"切换白盒"))
                Report(commands.Execute(EmberWorkspaceAction.White,white:!view.White));
            if (GUI.Button(Row(bottom+26),"全部可编辑层")) Report(commands.Layer(EmberLayerAction.All));
            if (_world?.Catalog==null)
                GUI.Label(Row(173,60),$"当前层  {scope.active}\n已选  {string.Join(", ",scope.selection)}\n{_message}",EditorStyles.wordWrappedLabel);
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public EmberPaletteExample(IEmberWorkbenchSource source)
        {
            _world=source as IEmberToneWorld;
            _registration=EmberWorkspace.Register(source,"example.palette",this);
        }
        public void Dispose() => _registration.Dispose();

        public EmberWorkspaceItem Describe(EmberWorkspaceContext view,EmberWorkspaceBlock block) =>
            block==EmberWorkspaceBlock.Navigation && view.Role==EmberWorkspaceRole.World && _world?.Catalog!=null
            ?new EmberWorkspaceItem(""):new("",visible:block==EmberWorkspaceBlock.ToolsBody && view.Role==EmberWorkspaceRole.Tools ||
                block==EmberWorkspaceBlock.Pointer && _selected!=null,replace:true);

        public bool Draw(EmberWorkspaceContext view,EmberWorkspaceBlock block,EmberWorkspaceCommands commands)
        {
            if (block==EmberWorkspaceBlock.Navigation)
            {
                _panel.Draw(view,commands,_world,preview=>
                {
                    var area=EditorGUILayout.GetControlRect(false,28);
                    EditorGUI.DrawRect(area,preview.Background=="沙丘"?new Color(.9f,.45f,.18f):
                        preview.Background=="雪原"?new Color(.05f,.7f,.72f):Color.gray);
                    EditorGUI.DrawRect(area,preview.Effect=="夜色"?new Color(.12f,.12f,.5f,.55f):
                        preview.Effect=="金光"?new Color(1,.8f,.3f,.4f):Color.clear);
                });
                return true;
            }
            if (block==EmberWorkspaceBlock.ToolsBody) { Tools(view,commands); return true; }
            var e=Event.current;
            if (block!=EmberWorkspaceBlock.Pointer || e.type!=EventType.MouseDown || e.button!=0 || _selected==null) return false;
            Vector2 local=view.LocalToScreen.inverse.MultiplyPoint3x4(e.mousePosition);
            var grid=view.LocalToGrid;
            var cell=Vector2Int.FloorToInt(grid.MultiplyPoint3x4(local));
            Vector2 anchor=grid.inverse.MultiplyPoint3x4(new Vector3(cell.x,cell.y));
            _message=Error(_selected,view.Scope.active);
            if (_message==null && new Rect(Vector2.zero,view.Size).Contains(local))
            {
                var preview=commands.Execute(EmberWorkspaceAction.Preview,Add(view,_selected,anchor));
                Report(preview.Accepted?commands.Execute(EmberWorkspaceAction.Commit):preview);
            }
            _selected=null;
            _palette.Clear();
            return true;
        }

        private string Error(string key,string layer) => !Available?"素材不可用":
            key=="block" && layer=="结构" || (key=="switch" ||
                _world?.Catalog?.Find(key)?.FamilyId=="switch") && layer=="区域"?null:"请选择素材对应层";

        public string Check(EmberWorkspaceContext view,EmberDropPoint point) => Error(point.Key,point.Layer);

        private Document Add(EmberWorkspaceContext view,string key,Vector2 anchor)
        {
            var doc=view.Snapshot();
            string id=view.Scope.active;
            doc.parts=doc.parts.Append(new Part {id=key+Guid.NewGuid().ToString("N"),kind=id,layerId=id,
                size=Vector2.one,anchor=anchor,variant=_world?.Catalog?.Find(key)?.VariantId??"常态"}).ToArray();
            return doc;
        }

        public Document Build(EmberWorkspaceContext view,EmberDropPoint point) => Add(view,point.Key,point.Snapped);

        public void Update(EmberWorkspaceContext view,EmberDropPoint point,EmberDropPhase phase)
        {
            if (phase is EmberDropPhase.Accepted or EmberDropPhase.Cancel or EmberDropPhase.Rejected)
            {
                _message=point.Reason;
                _palette.Clear();
                _selected=_armed=null;
            }
            if (phase!=EmberDropPhase.Paint) return;
            Vector2 p=view.LocalToScreen.MultiplyPoint3x4(point.Snapped);
            float size=view.Scope.zoom;
            EditorGUI.DrawRect(new Rect(p.x,p.y-size,size,size),point.Allowed?
                new Color(.2f,1,.6f,.55f):new Color(1,.22f,.16f,.6f));
            GUI.Label(new Rect(p.x,p.y,260,24),point.Reason??point.Key+"  "+point.Cell,EditorStyles.whiteBoldLabel);
        }
        #endregion
    }
}

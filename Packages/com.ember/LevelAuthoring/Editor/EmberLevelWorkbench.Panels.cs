using System;
using System.Linq;
using Ember.Core.Editor;
using Ember.LevelAuthoring.Editor.Editing;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor
{
    internal enum EmberLevelPanelRole { Legacy, Room, World, Tools }

    public partial class EmberLevelWorkbench
    {
        #region 内部参数
        internal virtual EmberLevelPanelRole Role => EmberLevelPanelRole.Legacy;
        private bool OwnsCanvas => Workspace.Window==this;
        [SerializeField] private string _graphId;
        [NonSerialized] private Vector2 _worldScroll;
        [NonSerialized] private bool _showInspector;
        [NonSerialized] private bool _navigationExpanded;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static string PanelTitle(EmberLevelPanelRole role) => role switch
        {
            EmberLevelPanelRole.Room => "房间编辑画布",
            EmberLevelPanelRole.World => "世界地图与拼接",
            EmberLevelPanelRole.Tools => "制作工具与属性",
            _ => "2D 关卡工作台"
        };

        private void DrawWorld(EmberRoomCanvas c)
        {
            var graphs=c.Extensions.Where(x=>x.panel==EmberPanel.Graph && x.draw!=null).ToArray();
            var edit=c.Edit;
            float w=position.width,h=position.height;
            EmberWorkbenchGUI.Surface(new Rect(0,0,w,h));
            EmberWorkbenchGUI.Banner(new Rect(4,2,w-8,22),c.DisplayTitle);
            float y=ExtraToolbar(c,26);
            if (DrawNavigation(c,ref y)) return;
            if (graphs.Length==0)
            {
                GUILayout.Space(y);
                EmberWorkbenchGUI.Banner(EditorGUILayout.GetControlRect(false,28),
                    "世界地图  /  "+edit.Key.roomId+" · "+Short(edit.Slot),icon:"Prefab Icon",tip:edit.Slot);
                GUILayout.Label("当前来源未提供拼接图。选择房间继续制作。",EditorStyles.wordWrappedLabel);
                using var scroll=new EditorGUILayout.ScrollViewScope(_worldScroll);
                _worldScroll=scroll.scrollPosition;
                var entries=c.Source?.Rooms.Where(r=>r?.key?.adapterId==c.Key.adapterId).ToArray()
                    ?? Array.Empty<EmberRoomEntry>();
                var labels=RoomLabels(entries);
                for (int i=0;i<entries.Length;i++)
                {
                    var entry=entries[i];
                    bool current=entry.slot==edit.Slot && Codec.Equal(entry.key,c.Key);
                    using var disabled=new EditorGUI.DisabledScope(current);
                    string title=(current?"当前 · ":"进入 · ")+labels[i]+" · "+entry.key.placementId;
                    if (EmberWorkbenchGUI.Button(EditorGUILayout.GetControlRect(false,30),title,current))
                    {
                        c.Jump(entry.key,entry.slot);
                        GUIUtility.ExitGUI();
                    }
                }
                return;
            }

            int index=Math.Max(0,Array.FindIndex(graphs,g=>g.id==_graphId));
            int next=EditorGUI.Popup(new Rect(4,y+2,130,20),index,graphs.Select(g=>g.title).ToArray());
            if (next!=index)
            {
                c.Cancel();
                _graphId=graphs[next].id;
                GUIUtility.ExitGUI();
            }
            bool narrow=w<555 && graphs[index].inspector!=null;
            if (narrow)
            {
                if (EmberWorkbenchGUI.Button(new Rect(140,y+1,Mathf.Min(104,w-144),22),
                    _showInspector?"返回拼接图":"图属性",_showInspector,tip:"图资产使用 Unity 全局撤销与重做"))
                {
                    _showInspector=!_showInspector;
                    GUIUtility.ExitGUI();
                }
            }
            else EmberWorkbenchGUI.Banner(new Rect(140,y,w-144,24),"图资产使用 Unity 全局撤销与重做",MessageType.Warning);
            y+=26;
            var graph=graphs[index];
            float side=graph.inspector==null?0:narrow?(_showInspector?w:0):Mathf.Min(255,w*.4f);
            if (side<w) graph.draw(c,new Rect(0,y,w-side,Mathf.Max(1,h-y)));
            if (side<=0 || Current!=c) return;
            GUILayout.BeginArea(new Rect(w-side,y,side,Mathf.Max(1,h-y)));
            try
            {
                using var scroll=new EditorGUILayout.ScrollViewScope(_worldScroll);
                _worldScroll=scroll.scrollPosition;
                graph.inspector(c);
            }
            finally { GUILayout.EndArea(); }
        }

        // 只在成功替换后扩展为整个正文。全高回调失败时先结束这一轮，再用紧凑区和原生正文重新布局。
        internal bool DrawNavigation(EmberRoomCanvas c,ref float top)
        {
            if (!EmberWorkspace.Active) return false;
            var area=new Rect(0,top,position.width,Mathf.Max(1,position.height-top));
            if (!_navigationExpanded) area.height=Mathf.Min(area.height*.4f,120);
            var view=ViewContext(area);
            var items=Items(view,c.Source,EmberWorkspaceBlock.Navigation).ToArray();
            if (items.Length==0)
            {
                _navigationExpanded=false;
                return false;
            }
            bool replaced;
            GUILayout.BeginArea(area);
            try
            {
                using var scroll=new EditorGUILayout.ScrollViewScope(_viewScroll);
                _viewScroll=scroll.scrollPosition;
                replaced=Body(c,view,EmberWorkspaceBlock.Navigation,items);
            }
            finally { GUILayout.EndArea(); }
            if (_navigationExpanded!=replaced)
            {
                _navigationExpanded=replaced;
                Repaint();
                if (!replaced) GUIUtility.ExitGUI();
            }
            if (!replaced) top=area.yMax;
            return replaced;
        }

        internal sealed partial class Renderer
        {
            private int _tab=1;

            internal void DrawTools(EmberRoomCanvas c,EmberLevelWorkbench panel)
            {
                var size=panel.position.size;
                var edit=c.Edit;
                var doc=edit.Snapshot();
                var extensions=c.Extensions;
                float w=size.x,h=Mathf.Max(1,size.y-54);
                EmberWorkbenchGUI.Surface(new Rect(Vector2.zero,size));
                using (new EditorGUI.DisabledScope(edit.Cursor==0))
                    if (EmberWorkbenchGUI.Button(new Rect(4,3,52,22),"撤销")) Perform(c,()=>c.History(false));
                using (new EditorGUI.DisabledScope(edit.Cursor>=edit.HistoryCount))
                    if (EmberWorkbenchGUI.Button(new Rect(60,3,52,22),"重做")) Perform(c,()=>c.History(true));
                string identity=$"{c.DisplayTitle} · {edit.Key.roomId} · v{edit.Version} · {edit.Cursor}/{edit.HistoryCount}";
                EmberWorkbenchGUI.Banner(new Rect(118,3,w-122,22),w<455?identity:identity+"  /  "+Short(edit.Slot),
                    icon:"SettingsIcon",tip:identity+" · "+edit.Slot);
                var top=panel.ExtraToolbar(c,28);
                h=Mathf.Max(1,h-(top-28));
                float split=Mathf.Clamp(w*.4f,230,310);
                if (panel.Palette(c,new Rect(3,top,Mathf.Max(1,w-6),h)))
                {
                    EmberWorkbenchGUI.Banner(new Rect(4,size.y-25,w-8,23),c.Status,c.StatusType);
                    return;
                }
                if (w<555)
                {
                    int tab=EmberWorkbenchGUI.Tabs(new Rect(4,top,w-8,22),_tab,new[]{"工具","属性"});
                    if (tab!=_tab) { _tab=tab; GUIUtility.ExitGUI(); }
                    var area=new Rect(0,top+25,w,Mathf.Max(1,h-25));
                    if (_tab==0) LeftPanel(c,doc,extensions,area,panel);
                    else RightPanel(c,doc,c.Frame(doc),extensions,area,panel);
                }
                else
                {
                    EmberWorkbenchGUI.Surface(new Rect(split,top,w-split,h),true);
                    LeftPanel(c,doc,extensions,new Rect(3,top,split-6,h),panel);
                    RightPanel(c,doc,c.Frame(doc),extensions,new Rect(split+4,top,w-split-8,h),panel);
                }
                EmberWorkbenchGUI.Banner(new Rect(4,size.y-25,w-8,23),c.Status,c.StatusType);
            }
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        internal static Type PanelType(EmberLevelPanelRole role) => role switch
        {
            EmberLevelPanelRole.Legacy => typeof(EmberLevelWorkbench),
            EmberLevelPanelRole.Room => typeof(EmberLevelRoomWindow),
            EmberLevelPanelRole.World => typeof(EmberLevelWorldWindow),
            EmberLevelPanelRole.Tools => typeof(EmberLevelToolsWindow),
            _ => throw new ArgumentOutOfRangeException(nameof(role))
        };

        internal static EmberLevelWorkbench OpenPanel(EmberLevelPanelRole role)
            => OpenPanel(role, true);

        internal static EmberLevelWorkbench OpenPanel(EmberLevelPanelRole role, bool show)
        {
            EmberExtensionProject.Require(EmberExtensionProject.LevelAuthoring);
            var type=PanelType(role);
            var panel=Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>()
                .FirstOrDefault(w=>w.GetType()==type && Workspace.Attached(w))
                ?? (EmberLevelWorkbench)CreateInstance(type);
            if (show)
            {
                panel.Show();
                panel.Focus();
            }
            return panel;
        }

        internal static void OpenGraph(string id)
        {
            var world=OpenPanel(EmberLevelPanelRole.World);
            world._graphId=id;
            world._worldScroll=Vector2.zero;
            world.Repaint();
        }

        internal static void RegisterPanels()
        {
            foreach (var role in new[]{EmberLevelPanelRole.Room,EmberLevelPanelRole.World,EmberLevelPanelRole.Tools})
                EmberConditionalMenu.Register("Ember/场景工具/关卡制作/"+PanelTitle(role),
                    ()=>EmberLevelAccess.Available,()=>OpenPanel(role),priority:61+(int)role);
        }
        #endregion
    }
}

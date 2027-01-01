using System;
using System.Collections.Generic;
using System.Linq;
using Ember.LevelAuthoring.Editor.Editing;
using UnityEditor;
using UnityEngine;
using Block=Ember.LevelAuthoring.Editor.Editing.EmberWorkspaceBlock;

namespace Ember.LevelAuthoring.Editor
{
    public partial class EmberLevelWorkbench
    {
        #region 内部参数
        [NonSerialized] private Vector2 _viewScroll;
        [NonSerialized] private bool _layersOpen=true,_propertiesOpen=true;
        [NonSerialized] private Document _summaryDocument;
        [NonSerialized] private EmberWorkspaceStamp _summaryTarget;
        [NonSerialized] private EmberCanvasFrame _frame;
        [NonSerialized] private string _frameError;
        [NonSerialized] private EmberRoomEntry[] _directory;
        [NonSerialized] private string _directoryError;
        [NonSerialized] private string _inspect;
        [NonSerialized] private bool _viewDrag;
        internal EmberRoomCanvas.LiveView Live => (_renderer??=new Renderer()).live;
        internal sealed partial class Renderer
        {
            internal readonly EmberRoomCanvas.LiveView live=new();
        }
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private bool PointerInput(EmberRoomCanvas canvas,Rect area,Event e)
        {
            if (!EmberWorkspace.Active || !e.isMouse || !area.Contains(e.mousePosition) ||
                focusedWindow!=this || !EditorApplication.isFocused || GUIUtility.hotControl!=0) return false;
            var context=Workspace.Context(this,area,area,EmberRoomCanvas.Projection(area,canvas.Scope),true);
            foreach (var (entry,item) in Items(context,canvas.Source,Block.Pointer))
            {
                if (!string.IsNullOrEmpty(item.DisabledReason)) continue;
                if (!DrawItem(context,entry,Block.Pointer,item) && e.type!=EventType.Used) continue;
                if (e.type!=EventType.Used) e.Use();
                Repaint();
                return true;
            }
            return false;
        }

        internal void ViewInput(Rect area,Vector2 size)
        {
            var e=Event.current;
            if (e.rawType==EventType.MouseUp || e.type is EventType.Ignore or EventType.MouseLeaveWindow)
                _viewDrag=false;
            if (!area.Contains(e.mousePosition) || GUIUtility.hotControl!=0) return;
            if (e.type==EventType.ScrollWheel) Live.Zoom(e.mousePosition,e.delta.y);
            else if (e.type==EventType.MouseDown && e.button==2)
            {
                _viewDrag=true;
                if (e.clickCount==2) Live.Fit(size);
            }
            else if (e.type==EventType.MouseDrag && e.button==2 && _viewDrag) Live.Pan(e.delta);
            else return;
            e.Use();
            Repaint();
        }

        private EmberWorkspaceContext ViewContext(Rect area) =>
            Workspace.Context(this,area,area,visible:true);

        private static IEnumerable<(EmberWorkspace.Registration entry,EmberWorkspaceItem item)> Items(
            EmberWorkspaceContext context,IEmberWorkbenchSource source,Block block)
        {
            if (context==null) yield break;
            foreach (var entry in EmberWorkspace.For(source))
            {
                EmberWorkspaceItem item=default;
                if (entry.Invoke<IEmberWorkspacePanel>("Describe."+block,x=>
                    (item=x.Describe(context,block)).Visible))
                    yield return (entry,item);
            }
        }

        // 分组按首个登记的顺序排列，组内沿用注册顺序。替换正文只取第一个成功者。
        private bool Body(EmberRoomCanvas canvas,EmberWorkspaceContext context,Block block,
            IEnumerable<(EmberWorkspace.Registration entry,EmberWorkspaceItem item)> items=null)
        {
            bool replaced=false;
            foreach (var group in (items??Items(context,canvas.Source,block)).GroupBy(x=>x.item.Group))
            {
                bool heading=false;
                foreach (var (entry,item) in group)
                {
                    if (item.Replace && replaced) continue;
                    if (!heading && !string.IsNullOrEmpty(group.Key)) EmberWorkbenchGUI.Group(group.Key);
                    heading=true;
                    if (!string.IsNullOrEmpty(item.Label) || item.Icon)
                        GUILayout.Label(new GUIContent(item.Label,item.Icon,item.Tip),EditorStyles.boldLabel);
                    if (!string.IsNullOrEmpty(item.DisabledReason))
                        GUILayout.Label(item.DisabledReason,EditorStyles.wordWrappedMiniLabel);
                    if (DrawItem(context,entry,block,item) && item.Replace) replaced=true;
                }
            }
            return replaced;
        }

        private bool DrawItem(EmberWorkspaceContext context,EmberWorkspace.Registration entry,Block block,EmberWorkspaceItem item)
        {
            bool enabled=string.IsNullOrEmpty(item.DisabledReason) && GUI.enabled;
            var color=GUI.color;
            var matrix=GUI.matrix;
            var width=EditorGUIUtility.labelWidth;
            var indent=EditorGUI.indentLevel;
            using var disabled=new EditorGUI.DisabledScope(!enabled);
            try { return Workspace.DrawExtension(this,context,entry,block,enabled); }
            finally
            {
                GUI.color=color;
                GUI.matrix=matrix;
                EditorGUIUtility.labelWidth=width;
                EditorGUI.indentLevel=indent;
            }
        }

        private float ExtraToolbar(EmberRoomCanvas canvas,float y)
        {
            if (!EmberWorkspace.Active) return y;
            var area=new Rect(4,y,Mathf.Max(1,position.width-8),24);
            var context=ViewContext(area);
            var items=Items(context,canvas.Source,Block.Toolbar).ToArray();
            if (items.Length==0) return y;
            GUILayout.BeginArea(area);
            try
            {
                using var row=new EditorGUILayout.HorizontalScope(EditorStyles.toolbar);
                foreach (var group in items.GroupBy(x=>x.item.Group))
                {
                    if (!string.IsNullOrEmpty(group.Key)) GUILayout.Label(group.Key,EditorStyles.miniBoldLabel);
                    foreach (var (entry,item) in group)
                    {
                        var reason=item.DisabledReason;
                        if (!string.IsNullOrEmpty(item.Label) || item.Icon || !string.IsNullOrEmpty(reason))
                            GUILayout.Label(new GUIContent(item.Label,item.Icon,string.IsNullOrEmpty(reason)?item.Tip:reason),
                                EditorStyles.miniLabel);
                        DrawItem(context,entry,Block.Toolbar,item);
                    }
                }
            }
            finally { GUILayout.EndArea(); }
            return y+26;
        }

        private void ReadSummary(EmberRoomCanvas c,EmberWorkspaceContext view)
        {
            if (_summaryDocument==view.Document && (view.Stamp.SameTarget(_summaryTarget) ||
                _summaryTarget?.Request==view.Stamp.Request && _summaryTarget?.GameBinding==view.Stamp.GameBinding)) return;
            _summaryDocument=view.Document;
            _summaryTarget=view.Stamp;
            _viewScroll=Vector2.zero;
            _inspect=null;
            _frameError=_directoryError=null;
            try { _frame=c.Frame(view.Document.CloneSnapshot()); }
            catch (Exception e) { _frame=new EmberCanvasFrame(); _frameError=e.Message; }
            if (Role!=EmberLevelPanelRole.World) return;
            try { _directory=c.Source.Rooms?.Where(r=>r?.key?.adapterId==view.Stamp.Source).ToArray(); }
            catch (Exception e) { _directory=null; _directoryError=e.Message; }
        }

        private static void TextLine(string text) => GUILayout.Label(text,EditorStyles.wordWrappedLabel);

        private void Navigation(EmberRoomCanvas c,EmberWorkspaceContext view)
        {
            if (Body(c,view,Block.Navigation)) return;
            var s=view.Stamp;
            TextLine($"当前  {view.Identity.levelId} / {s.Room} · 放置 {s.Placement} · 槽 {s.Slot}");
            if (view.PlayerFeet is { } feet) TextLine($"玩家脚底  {feet:F2}");
            TextLine("来源未提供可用的只读拼接图，以下为房间目录与当前房出口。");
            if (_directoryError!=null) TextLine("目录不可用 · "+_directoryError);
            foreach (var room in _directory??Array.Empty<EmberRoomEntry>())
            {
                bool here=Codec.Equal(room.key,view.Identity);
                string label=$"{room.label}  {room.key.roomId} / {room.key.placementId} · {room.slot}";
                GUILayout.Label((here?"▶  ":"    ")+label,here?EditorStyles.boldLabel:EditorStyles.label);
            }
            EmberWorkbenchGUI.Group("出口与连接");
            if (_frameError!=null) TextLine("读取失败 · "+_frameError);
            else if (_frame.ports.Length==0) TextLine("当前房间未登记出口");
            foreach (var port in _frame.ports)
                TextLine($"{port.label}  {port.start:F2} → {port.target}  {port.error}");
        }

        // 同一来源短暂注销或绘制失败时保留项目面板的位置，避免切换控件树。
        [NonSerialized] private IEmberWorkbenchSource _paletteSource;
        internal bool UsesProjectTools(EmberRoomCanvas c) =>
            _paletteSource!=null && ReferenceEquals(_paletteSource,c.Source);

        internal bool Palette(EmberRoomCanvas c,Rect area)
        {
            if (Role!=EmberLevelPanelRole.Tools || c.Source==null) return false;
            if (!UsesProjectTools(c))
            {
                _paletteSource=null;
                if (!EmberWorkspace.Active) return false;
            }
            var context=ViewContext(area);
            string reason="项目工具暂不可用，请检查面板注册或重新绑定";
            if (context!=null && DrawPalette(c,area,context,ref reason)) return true;
            if (!UsesProjectTools(c)) return false;
            EmberWorkbenchGUI.Banner(new Rect(area.x,area.y,area.width,24),reason,MessageType.Warning,tip:reason);
            return true;
        }

        private bool DrawPalette(EmberRoomCanvas c,Rect area,EmberWorkspaceContext context,ref string reason)
        {
            foreach (var entry in EmberWorkspace.For(c.Source))
            {
                if (entry.PaletteFailed)
                {
                    _paletteSource=c.Source;
                    reason=entry.Id+" · "+entry.LastFailure.Reason;
                    continue;
                }
                int before=entry.InvocationFailures;
                EmberWorkspaceItem item=default;
                if (!entry.Invoke<IEmberWorkspacePalette>("Describe.ToolsBody",x=>
                    (item=x.Describe(context,Block.ToolsBody)).Visible && item.Replace))
                {
                    if (entry.InvocationFailures!=before)
                    {
                        entry.PaletteFailed=true;
                        _paletteSource=c.Source;
                        Workspace.ReleaseCommands(entry);
                        Repaint();
                        reason=entry.Id+" · "+entry.LastFailure.Reason;
                    }
                    continue;
                }
                _paletteSource=c.Source;
                if (!string.IsNullOrEmpty(item.DisabledReason))
                {
                    reason=item.DisabledReason;
                    continue;
                }
                using var disabled=new EditorGUI.DisabledScope(c.DraggingCommand ||
                    (c.HasPendingTransaction && !Workspace.ExtensionOwnsPreview(c)));
                GUI.BeginClip(area,-area.position,Vector2.zero,false);
                try { if (DrawItem(context,entry,Block.ToolsBody,item)) return true; }
                finally { GUI.EndClip(); }
                if (entry.InvocationFailures!=before)
                {
                    Repaint();
                    reason=entry.Id+" · "+entry.LastFailure.Reason;
                }
            }
            return false;
        }

        private void Inspect(EmberRoomCanvas c,EmberWorkspaceContext view)
        {
            var doc=view.Document;
            var scope=view.Selection;
            Body(c,view,Block.Tool);
            _layersOpen=EditorGUILayout.Foldout(_layersOpen,"图层与锁定",true);
            if (_layersOpen && !Body(c,view,Block.Layers))
                foreach (var layer in doc.layers.OrderByDescending(x=>x.order))
                {
                    string visible=Ember.LevelAuthoring.Editor.Editing.Selection.Visible(layer.id,scope)?"显示":"隐藏";
                    string locked=scope.layers.Contains(layer.id) || !string.IsNullOrEmpty(layer.readOnlyReason)?"锁定":"未锁";
                    TextLine($"{layer.id}  ·  {visible}  ·  {locked}  {layer.readOnlyReason}");
                }
            _propertiesOpen=EditorGUILayout.Foldout(_propertiesOpen,"属性 · 仅查看",true);
            if (!_propertiesOpen || Body(c,view,Block.Properties)) return;
            if (scope.selection.Length>0) TextLine("选区  "+string.Join(" · ",scope.selection));
            var part=doc.parts.FirstOrDefault(x=>x.id==(_inspect??scope.selection.FirstOrDefault()));
            if (part!=null)
            {
                TextLine($"{part.id} · {part.kind} · {part.layerId}\n位置 {part.anchor:F2} · 尺寸 {part.size:F2}");
                if (GUILayout.Button("查看房间")) _inspect="";
            }
            else TextLine($"房间 {view.Stamp.Room} · {doc.size:F2}");
            foreach (var field in part?.fields??doc.properties) TextLine(field.id+"   "+field.value);
            foreach (var issue in _frame.issues)
                if (GUILayout.Button($"定位 · {issue.message}  {issue.point:F2}")) _inspect=issue.member;
            if (_frameError!=null) TextLine(_frameError);
            foreach (var obj in doc.parts)
                if (GUILayout.Button(obj.id+"  ·  "+obj.kind)) _inspect=obj.id;
        }

        internal Vector2 ViewScroll => _viewScroll;
        internal void ViewPanel(EmberRoomCanvas c)
        {
            float top=ExtraToolbar(c,29);
            var area=new Rect(3,top,Mathf.Max(1,position.width-6),Mathf.Max(1,position.height-top));
            var view=ViewContext(area);
            if (view==null) return;
            ReadSummary(c,view);
            var s=view.Stamp;
            string sync=view.DraftVersion==s.ConfirmedVersion && view.Phase!=EmberMakingPhase.Publishing?"已同步":"待复核";
            EmberWorkbenchGUI.Banner(new Rect(4,2,position.width-8,24),
                $"{c.DisplayTitle} · {s.Room} · v{view.DraftVersion} / 确认 {s.ConfirmedVersion} · {sync}",tip:view.Status);
            if (Palette(c,area)) return;
            GUILayout.BeginArea(area);
            try
            {
                using var scroll=new EditorGUILayout.ScrollViewScope(_viewScroll);
                _viewScroll=scroll.scrollPosition;
                TextLine($"{view.Phase}  ·  {view.Status}");
                if (Role==EmberLevelPanelRole.World) Navigation(c,view);
                else Inspect(c,view);
            }
            finally { GUILayout.EndArea(); }
        }
        #endregion
    }
}

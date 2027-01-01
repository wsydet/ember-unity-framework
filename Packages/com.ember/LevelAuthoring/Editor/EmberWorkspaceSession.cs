using System;
using System.Collections.Generic;
using System.Linq;
using Ember.LevelAuthoring.Editor.Editing;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor
{
    internal sealed partial class EmberWorkbenchSession
    {
        #region 内部参数
        private readonly Dictionary<EditorWindow,EmberWorkspaceContext> _contexts=new();
        private EmberRoomCanvas _observed;
        private Document _document;
        private long _version;
        private EmberWorkspace.Registration _owner;
        private Plan _preview;
        internal bool ExtensionOwnsPreview(EmberRoomCanvas c) =>
            _owner!=null && _preview!=null && _preview==c.Preview;
        private long _previewBinding;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static void Send(EmberRoomCanvas canvas,EmberWorkspaceContext context,EmberWorkspaceEvent change,
            EmberWorkspaceAction? action=null,EmberWorkspaceResult result=default,bool revoked=false)
        {
            if (canvas?.Source==null) return;
            foreach (var entry in EmberWorkspace.For(canvas.Source))
                entry.Notify(context,change,action,result,revoked);
        }

        private void Unbind(EditorWindow window,EmberWorkspaceEvent change=EmberWorkspaceEvent.Unbound)
        {
            if (!_contexts.Remove(window,out var previous)) return;
            if (_drag!=null && (_drag.Tools==window || _drag.Panel==window)) EndDrag(EmberDropPhase.Cancel,"窗口已解绑");
            if (_previewBinding==previous.Stamp.Binding) ReleaseCommands(_owner);
            Send(_observed,previous,change,revoked:_scope!=null && !HasAccess);
        }

        private void UnbindAll(EmberWorkspaceEvent change=EmberWorkspaceEvent.Unbound)
        {
            foreach (var panel in _contexts.Keys.ToArray()) Unbind(panel,change);
            _observed=null;
            _document=null;
        }

        private void ObservePanels()
        {
            if (PanelsHidden || !EmberWorkspace.Active && _observed==null) return;
            using var batch=Core.Editor.EmberExtensionProject.BeginCheckBatch();
            try
            {
                var c=Room;
                if (_observed?.Source!=null && !_observed.Alive) EmberWorkspace.CheckSources();
                if (c?.Source==null || !HasAccess || !c.Alive ||
                    EmberLevelEditSession.Playing && c.Making==null || EmberWorkspace.For(c.Source).Length==0)
                {
                    UnbindAll();
                    return;
                }
                if (_observed!=c) UnbindAll();
                var game=c.Making?.View;
                foreach (var window in _contexts.Keys.ToArray())
                    if (!window || !Attached(window) && (game?.Bound!=true || game.Window!=window))
                        Unbind(window);
                foreach (var panel in _windows.Keys.OfType<EmberLevelWorkbench>().ToArray())
                    if (Attached(panel)) Context(panel);
                if (game?.Bound==true) Context(game.Window);
                if (_drag!=null) ObserveDrag(EditorApplication.isFocused,EditorWindow.focusedWindow);
                if (_owner!=null && (!_owner.Active || _preview!=c.Preview ||
                    !_contexts.Values.Any(x=>x.Focused && x.Stamp.Binding==_previewBinding)))
                    ReleaseCommands(_owner);
            }
            catch (Exception) { UnbindAll(); }
        }

        private static void ChangesSince(EmberRoomCanvas c,EmberWorkspaceContext prior,EmberWorkspaceContext now)
        {
            if (prior.Phase!=now.Phase) Send(c,now,EmberWorkspaceEvent.Phase);
            if (!prior.Selection.selection.SequenceEqual(now.Selection.selection))
                Send(c,now,EmberWorkspaceEvent.Selection);
            if (prior.Stamp.ConfirmedVersion!=now.Stamp.ConfirmedVersion)
                Send(c,now,EmberWorkspaceEvent.Version);
            if (prior.White!=now.White || prior.Selection.solo!=now.Selection.solo ||
                prior.Selection.active!=now.Selection.active || prior.Selection.mode!=now.Selection.mode ||
                !prior.Selection.hidden.SequenceEqual(now.Selection.hidden) ||
                !prior.Selection.dimmed.SequenceEqual(now.Selection.dimmed) ||
                !prior.Selection.layers.SequenceEqual(now.Selection.layers) ||
                !prior.Selection.selectedLayers.SequenceEqual(now.Selection.selectedLayers)) Send(c,now,EmberWorkspaceEvent.Display);
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        internal void RefreshPanels() => Repaint();

        internal void Signal(EmberRoomCanvas c,EmberWorkspaceEvent change,string stage,string error=null,
            EmberWorkspaceAction? action=null)
        {
            if (!EmberWorkspace.Active || c==null || c!=Room) return;
            if (c.Making?.Phase!=EmberMakingPhase.Returning) ObservePanels();
            foreach (var context in _contexts.Values.ToArray())
                Send(c,context,change,action,new EmberWorkspaceResult(stage,error));
        }

        // 无扩展时由 P02 按需调用。缓存只在房间或确认版本变化时重建。
        internal EmberWorkspaceContext Context(EditorWindow window,Rect? area=null,Rect? clip=null,
            Matrix4x4? projection=null,bool? visible=null)
        {
            var c=Room;
            var making=c?.Making;
            bool game=making?.View?.Bound==true && making.View.Window==window;
            if (!window || c?.Source==null || !HasAccess || !c.Alive ||
                !game && (!Attached(window) || window is not EmberLevelWorkbench) ||
                EmberLevelEditSession.Playing && (making==null || making!=EmberLevelTrialSession.Making))
                return null;
            if (_observed!=c) UnbindAll();
            using var host=new EmberLevelEditSession.HostScope(c.Session);
            var edit=c.Session;
            long version=making?.ConfirmedVersion??edit.Version;
            if (_document==null || _version!=version || making!=null && _document!=making.ConfirmedDocument)
            {
                _document=making?.ConfirmedDocument??edit.Snapshot();
                _version=version;
            }
            _observed=c;
            _contexts.TryGetValue(window,out var prior);
            bool rebound=prior!=null && (prior.Stamp.Request!=making?.RequestId ||
                prior.Stamp.GameBinding!=(making?.GameBinding??0));
            if (rebound) Unbind(window);
            var key=prior?.Identity??edit.Key;
            var bounds=area??new Rect(Vector2.zero,window.position.size);
            var context=new EmberWorkspaceContext
            {
                Identity=key, Selection=edit.CurrentScope, SelectionBox=c.SelectionBox, Document=_document, Phase=making?.Phase,
                White=c.White, Start=c.StartPoint, Status=c.Status, DraftVersion=edit.Version,
                Cursor=edit.Cursor, HistoryCount=edit.HistoryCount,
                Role=game?EmberWorkspaceRole.Game:(EmberWorkspaceRole)((EmberLevelWorkbench)window).Role,
                Visible=visible??(window.rootVisualElement.panel!=null && window.rootVisualElement.visible),
                Focused=EditorApplication.isFocused && EditorWindow.focusedWindow==window,
                Area=bounds, Clip=clip??bounds, LocalToScreen=projection??Matrix4x4.identity,
                PixelsPerPoint=EditorGUIUtility.pixelsPerPoint, GameBound=making?.GameBound==true,
                PlayerFeet=making?.PlayerAvailable==true?making.PlayerFeet:null,
                Stamp=new EmberWorkspaceStamp
                {
                    Binding=prior==null || rebound?EmberWorkspace.NextBinding():prior.Stamp.Binding,
                    Source=key.adapterId, Room=key.roomId, Placement=key.placementId, Slot=edit.Slot,
                    Request=making?.RequestId, GameBinding=making?.GameBinding??0,
                    ConfirmedVersion=version, Frame=Time.frameCount
                }
            };
            _contexts[window]=context;
            foreach (var entry in EmberWorkspace.For(c.Source))
            {
                if (entry.Bound(context.Stamp.Binding)) continue;
                entry.Notify(context,rebound?EmberWorkspaceEvent.Rebound:EmberWorkspaceEvent.Bound);
                entry.Notify(context,EmberWorkspaceEvent.Room);
            }
            if (prior!=null && !rebound) ChangesSince(c,prior,context);
            return context;
        }

        internal void ReleaseCommands(EmberWorkspace.Registration entry)
        {
            if (_drag!=null && _drag.Entry==entry) EndDrag(EmberDropPhase.Cancel,"素材扩展已解绑");
            if (entry==null || _owner!=entry) return;
            var plan=_preview;
            var c=_observed;
            _owner=null;
            _preview=null;
            void Cancel()
            {
                if (c==null || c.Preview!=plan || c.Session.Closed) return;
                using var host=new EmberLevelEditSession.HostScope(c.Session);
                c.Cancel();
            }
            if (!EmberLevelEditSession.DeferWhileBusy(Cancel)) Cancel();
        }
        #endregion
    }
}

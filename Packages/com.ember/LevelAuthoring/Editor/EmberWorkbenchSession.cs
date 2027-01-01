using System;
using System.Collections.Generic;
using System.Linq;
using Ember.Core.Editor;
using Ember.LevelAuthoring.Editor.Editing;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor
{
    /// <summary>每个编辑器域共用一份房间状态。窗口只订阅显示，制作由独立主机驱动。</summary>
    internal sealed partial class EmberWorkbenchSession
    {
        #region 内部参数
        internal static readonly EmberWorkbenchSession Shared=new();
        private Dictionary<EditorWindow,Binding> _windows=new();
        private readonly Dictionary<string,EmberRoomCanvas> _rooms=new();
        private EmberWorkbenchSample _sample;
        private EmberRoomCanvas _room;
        private string _template,_scope;
        private bool _restoring,_detachedInPlay;
        private bool _rotationPending,_closing;
        internal EmberRoomCanvas Room => _rotationPending || _closing?null:_room;
        internal EmberLevelWorkbench Window => _windows.Keys.OfType<EmberLevelWorkbench>()
            .Where(Attached).OrderByDescending(w=>w.Role==EmberLevelPanelRole.Room)
            .FirstOrDefault(w=>w.Role is EmberLevelPanelRole.Room or EmberLevelPanelRole.Legacy);
        private bool HasPanel => _windows.Values.Any(b=>b.Active);
        private bool HasAccess => EmberLevelAccess.Available &&
            _template==(EmberFsmBlueprintAccess.CurrentTemplateId??"") &&
            EmberExtensionProject.AllowsScope(EmberExtensionProject.LevelAuthoring,_scope);
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private EmberWorkbenchSession()
        {
            SetWorkspaceWhite=(canvas,white)=>canvas.SetWhite(white);
            AssemblyReloadEvents.beforeAssemblyReload+=BeforeReload;
            EditorApplication.quitting+=Close;
            EditorApplication.playModeStateChanged+=OnPlayChanged;
            ReadReload();
        }

        internal bool CurrentEdit(EmberLevelEditSession edit) =>
            Room?.Session==edit && edit.HasHost && HasAccess &&
            (EmberLevelEditSession.Playing || _restoring || HasPanel);

        private void Repaint()
        {
            foreach (var window in _windows.Keys)
                if (window && (!PanelsHidden || window is not EmberLevelWorkbench panel || panel.Role==EmberLevelPanelRole.Legacy)) window.Repaint();
        }

        internal void Tick()
        {
            if (_scope==null || PanelsHidden) return;
            if (EmberLevelTrialSession.Active) return; // 制作期间由 Trial.Tick 复核，禁止在这里释放隔离。
            using var batch=EmberExtensionProject.BeginCheckBatch();
            if (!HasAccess || _rooms.Values.Any(c=>!c.Alive))
            {
                foreach (var window in _windows.Keys.OfType<EmberLevelWorkbench>())
                    if (window) window.BlockRoom("身份或适配器已失效。磁盘草稿保留。");
                Close();
            }
            else if (_detachedInPlay && !EmberLevelEditSession.Playing)
            {
                _detachedInPlay=false;
                Rotate();
            }
            else if (HasPanel && !EmberLevelEditSession.Playing && (EmberWorkspace.Active || Room?.NeedsDisplay==true)) Room?.RefreshDisplay();
        }

        private void Capture()
        {
            if (_scope!=null) return;
            _template=EmberFsmBlueprintAccess.CurrentTemplateId??"";
            _scope=EmberExtensionProject.CaptureScope(EmberExtensionProject.LevelAuthoring);
            EditorApplication.update+=Tick;
            EditorApplication.update+=ObservePanels;
            Undo.undoRedoPerformed+=Repaint;
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        /// <summary>面板延迟操作捕获本次绑定，再读取 Current。失效的绑定不能解绑后来者。</summary>
        internal sealed class Binding : IDisposable
        {
            private readonly EditorWindow _panel;
            private readonly Func<bool> _access;
            internal Binding(EditorWindow panel,Func<bool> access) { _panel=panel; _access=access; }
            internal bool Active => _panel && Shared._windows.TryGetValue(_panel,out var live) &&
                live==this && _access();
            internal EmberRoomCanvas Current
            {
                get
                {
                    var c=Shared.Room;
                    return Active && c!=null && !EmberLevelEditSession.Playing && Shared.CurrentEdit(c.Session) &&
                        c.Alive?c:null;
                }
            }
            public void Dispose()
            {
                if (Shared._windows.TryGetValue(_panel,out var live) && live==this) Shared.Detach(_panel);
            }
        }

        internal void Attach(EmberLevelWorkbench window)
        {
            if (window.HasAccess) window.Binding=Attach(window,()=>window.HasAccess);
        }

        internal Binding Attach(EditorWindow window,Func<bool> access)
        {
            if (window is EmberLevelWorkbench) ClearDisablingPanels();
            if (!window || !access()) throw new InvalidOperationException("面板身份或授权已失效");
            if (_scope!=null) Tick();
            if (_windows.ContainsKey(window)) Detach(window);
            var binding=new Binding(window,access);
            _windows[window]=binding;
            if (Room!=null && !EmberLevelEditSession.Playing && _room.Alive)
                _room.RefreshDisplay();
            return binding;
        }

        internal bool Attached(EditorWindow window) => window && _windows.TryGetValue(window,out var b) && b.Active;

        internal void CheckRevocation()
        {
            if (_scope==null || HasAccess) return;
            if (!EmberLevelTrialSession.Active) Close();
            else if (EmberLevelTrialSession.Making is { } making)
                EmberLevelTrialSession.Stop(making.RequestId);
        }

        internal void Detach(EditorWindow window)
        {
            if (!_windows.Remove(window) || _rooms.Count==0) return;
            Unbind(window,EmberWorkspaceEvent.Destroyed);
            if (window is EmberLevelWorkbench panel) _room?.Making?.ReleasePanel(panel);
            if (EmberLevelEditSession.Playing) { _detachedInPlay=true; return; }
            Rotate();
        }

        private void Rotate()
        {
            // Changed 在提交锁内同步执行。此时立即撤销访问，解锁后再迁移已提交的草稿。
            if (_closing) return;
            _rotationPending=true;
            UnbindAll();
            if (EmberLevelEditSession.DeferWhileBusy(Rotate)) return;
            // 不把旧窗口手中的画布、命令或未确认票据交给新窗口。
            try
            {
                foreach (string id in _rooms.Keys.ToArray())
                {
                    var prior=_rooms[id];
                    var next=prior.Rebind();
                    _rooms[id]=next;
                    if (prior==_room) _room=next;
                }
                _rotationPending=false;
                if (_room!=null && HasPanel) _room.RefreshDisplay();
                Repaint();
            }
            catch (Exception error)
            {
                Close();
                foreach (var other in _windows.Keys.OfType<EmberLevelWorkbench>())
                    if (other) other.BlockRoom(error.Message);
            }
        }

        internal void Close()
        {
            ForgetReload();
            _closing=true;
            if (EmberLevelEditSession.DeferWhileBusy(Close)) return;
            UnbindAll(EmberWorkspaceEvent.Destroyed);
            EditorApplication.update-=Tick;
            EditorApplication.update-=ObservePanels;
            Undo.undoRedoPerformed-=Repaint;
            foreach (var item in _rooms.Values)
            {
                try { item.Close(); }
                catch (Exception error)
                {
                    foreach (var window in _windows.Keys.OfType<EmberLevelWorkbench>())
                        if (window) window.BlockRoom(error.Message);
                }
            }
            _rooms.Clear();
            _room=null;
            _scope=_template=null;
            _detachedInPlay=false;
            _closing=_rotationPending=false;
            _sample?.Dispose();
            _sample=null;
            Repaint();
        }

        internal void ShowRoom(RoomKey key,string slot,string page)
        {
            ForgetReload();
            Capture();
            if (_rotationPending || _closing || !HasAccess || EditorApplication.isPlayingOrWillChangePlaymode || EmberLevelTrialSession.Active)
                throw new InvalidOperationException("当前不能进入房间制作");
            if (EmberLevelAdapters.Get(key.adapterId) is not IEmberLevelEditProvider provider)
                throw new InvalidOperationException("当前房间适配器不可用");
            string id=EmberLevelDraftStore.DraftPath(key,slot);
            if (!_rooms.TryGetValue(id,out var target))
            {
                if (RequiresDraftReview(id))
                {
                    CheckReboundSlot(provider,key,slot);
                    string stamp=ApplyTransaction.Stamp(id);
                    if (!ConfirmDraft(key,slot) || stamp!=ApplyTransaction.Stamp(id) || !HasAccess ||
                            !ReferenceEquals(provider,EmberLevelAdapters.Get(key.adapterId)))
                        throw new InvalidOperationException("未确认当前草稿或原文已变化，已保留原件。");
                    CheckReboundSlot(provider,key,slot);
                }
                var edit=EmberLevelEditSession.Open(key,slot);
                if (Codec.Equal(edit.CurrentScope,new Scope())) edit.SetScope(new Scope {linked=true});
                target=CreateCanvas(edit,provider);
                _rooms.Add(id,target);
            }
            if (!target.Alive) throw new InvalidOperationException("房间提供者已更换");
            var requested=string.IsNullOrEmpty(page)?null:
                target.Extensions.Single(x=>x.id==page && EmberLevelWorkbench.IsPage(x));
            bool routeGraph=requested?.panel==EmberPanel.Graph && !_restoring &&
                Window?.Role==EmberLevelPanelRole.Room;
            PublishRoom(target,page,requested,routeGraph,_room?.White??target.White);
        }

        // 只在 ShowRoom 首次接管未载入的磁盘稿时调用。域重载另行核对原房间快照。
        internal bool RequiresDraftReview(string path) =>
            !_restoring && !_rooms.ContainsKey(path) && System.IO.File.Exists(path) && NeedsReview;

        private static bool ConfirmDraft(RoomKey key,string slot) =>
            EditorUtility.DisplayDialog("核对重绑前的本地草稿",
                $"房间 {key.roomId} / 槽 {slot} 已有本地草稿。确认沿用其内容和历史？取消将保留原件。",
                "确认沿用","取消");

        private EmberRoomCanvas CreateCanvas(EmberLevelEditSession edit,IEmberLevelEditProvider provider)
        {
            var canvas=new EmberRoomCanvas(edit,provider,()=>CurrentEdit(edit),Repaint,ShowRoom);
            canvas.Workspace=this;
            canvas.Lookup=entry=>_rooms.TryGetValue(EmberLevelDraftStore.DraftPath(entry.key,entry.slot),out var other)
                ?other.Thumbnail():null;
            return canvas;
        }

        private void PublishRoom(EmberRoomCanvas target,string page,EmberWorkbenchExtension requested,bool routeGraph,bool white)
        {
            foreach (var window in _windows.Keys.OfType<EmberLevelWorkbench>()) window.PrepareRoom();
            if (_room!=target) _room?.PanelState.environment?.Pause();
            _room?.Suspend();
            _room?.Session.InvalidatePlans();
            UnbindAll();
            _room=target;
            _room.Page=routeGraph?"":page??"";
            if (!routeGraph && requested?.inspector!=null) { _room.Right=true; _room.RightScroll=Vector2.zero; }
            _room.RestoreDisplay(white);
            _room.Prune();
            ObservePanels();
            if (routeGraph) EmberLevelWorkbench.OpenGraph(page);
            Repaint();
        }

        internal void OpenExample()
        {
            Capture();
            if (!HasAccess || EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("示例不可用");
            if (_sample==null)
            {
                var sample=new EmberWorkbenchSample();
                if (EmberLevelAdapters.GetForCleanup(sample.Id)!=null) throw new InvalidOperationException("示例 ID 已占用");
                _sample=sample;
                EmberLevelAdapters.Register(sample,"",()=>_sample==sample);
            }
            var entry=_sample.Rooms.First();
            ShowRoom(entry.key,entry.slot,"");
        }

        #endregion
    }
}

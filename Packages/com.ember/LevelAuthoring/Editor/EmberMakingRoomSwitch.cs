using System;
using System.Linq;
using Ember.LevelAuthoring.Editor.Editing;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    /// <summary>
    /// 可选的同宿主、同槽暂停切房。项目提供落点，保持原隔离存储和暂停租约。
    /// EnterRoom 同步切换实际房间并清空轨迹。返回的回滚操作只在复核失败时调用。
    /// EnterRoom 自身抛错时项目须已恢复原房。
    /// </summary>
    public interface IEmberMakingRoomSwitch
    {
        Vector2 Entry(string requestId,RoomKey target,string slot,Document document);
        Action EnterRoom(string requestId,RoomKey target,string slot,Document document,EmberMakingStart start);
    }

    public sealed partial class EmberMakingSession
    {
        #region 内部方法
        internal static void VerifyRoomSwitch(Func<Action> enter,Action verify,Action restore,Action abort=null)
        {
            Action rollback=null;
            try
            {
                rollback=enter();
                if (rollback==null)
                {
                    abort?.Invoke();
                    throw new InvalidOperationException("切房未提供回滚操作");
                }
                verify();
            }
            catch
            {
                try
                {
                    try { rollback?.Invoke(); }
                    finally { restore(); }
                }
                catch { abort?.Invoke(); throw; }
                throw;
            }
        }

        internal static bool SameHost(RoomKey from,string currentSlot,RoomKey target,string slot) =>
            target!=null && from!=null && from.adapterId==target.adapterId && from.levelId==target.levelId &&
            !string.IsNullOrWhiteSpace(slot) && currentSlot==slot && !Codec.Equal(from,target);

        internal void SwitchRoom(RoomKey target,string slot) => SwitchRoom(target,slot,null);

        private void SwitchRoom(RoomKey target,string slot,EmberDoorRequest door)
        {
            using var host=Host();
            bool Authorized() => door==null ? PanelWrite : DoorBound(door);
            bool paused=door==null ? Editable() : _busy && _edit.HasHost && Paused();
            Require(!IsAttached && Independent && paused && Authorized() && !Canvas.IsInteracting &&
                _world is IEmberMakingRoomSwitch && SameHost(_key,_edit.Slot,target,slot),
                "请暂停并选择同一关卡、同槽的其他房间");
            var route=(IEmberMakingRoomSwitch)_world;
            bool previousBusy=_busy;
            _busy=true;
            try
            {
                Check();
                ResolveSlot(_source,target,slot);
                var workspace=Canvas.Workspace;
                var state=_transfer?_transfer.rooms.Single(x=>Codec.Equal(x.key,target) && x.slot==slot):null;
                var next=workspace.MakingTarget(this,_source,target,slot,state);
                var edit=next.Session;
                Require(Codec.Equal(edit.Key,target) && edit.Slot==slot,"目标制作房间登记已变化");
                using var targetHost=new EmberLevelEditSession.HostScope(edit);
                string stamp=edit.MakingStamp();
                string source=edit.MakingSource();
                var doc=edit.ResumeDocument();
                door?.Verify((IEmberMakingDoorWorld)route,false);
                var feet=route.Entry(RequestId,edit.Key,slot,doc.CloneSnapshot());
                var start=Codec.Copy(_source.ResolveStart(edit.Key,slot,doc.CloneSnapshot(),feet));
                Require(start!=null && float.IsFinite(feet.x) && float.IsFinite(feet.y) &&
                    !string.IsNullOrWhiteSpace(start.abilities) && !string.IsNullOrWhiteSpace(start.baseline) &&
                    (start.facing==1 || start.facing==-1),"目标落点无效");
                ValidatePoint(doc,edit,start);
                Require(_signature==EmberTrialSceneAccess.Capture(_request,_graph==null?"":_graph(Level),
                    (r,p)=>_source.Authorize(r,p,edit.Key,slot,Codec.Copy(start),_store),this),
                    "目标房间未授权或场景已变化");
                using (Host())
                {
                    Check();
                    door?.Verify((IEmberMakingDoorWorld)route,false);
                    Require(Authorized() && Paused() && Canvas==workspace.Room,"切房前暂停或工作台已失效");
                    _world.ClearInput();
                    Canvas.Suspend();
                }
                VerifyRoomSwitch(
                    ()=>route.EnterRoom(RequestId,edit.Key,slot,doc.CloneSnapshot(),Codec.Copy(start)),
                    ()=>
                    {
                        _world.Verify(doc.CloneSnapshot());
                        ResolveSlot(_source,target,slot);
                        door?.Verify((IEmberMakingDoorWorld)route,true);
                        Require(Authorized() && Owns(_request) && HoldsPause(_world,_pause) && next.Alive &&
                            _world.Camera && _world.Camera.isActiveAndEnabled && workspace.Room==Canvas &&
                            _world.Current(RequestId,edit.Key) && ReferenceEquals(_world.Store,_store) &&
                            _store.IsIsolated && _store.Identity==_storage && _store.RequestId==RequestId &&
                            stamp==edit.MakingStamp() && source==edit.MakingSource() &&
                            _signature==EmberTrialSceneAccess.Capture(_request,_graph==null?"":_graph(Level),
                                (r,p)=>_source.Authorize(r,p,edit.Key,slot,Codec.Copy(start),_store),this),
                            "切房期间目标、授权或暂停已变化");
                        Require(Authorized() && HoldsPause(_world,_pause),"切房复核期间绑定或暂停已变化");
                    },
                    ()=>
                    {
                        using var previous=Host();
                        Check();
                        _world.Verify(_current.CloneSnapshot());
                        Require(Paused(),"切房回滚后暂停已失效");
                    },
                    ()=>Phase=EmberMakingPhase.Faulted);

                // 已确认实际世界后才交出原房租约。任何后续接管失败都停止制作。
                Phase=EmberMakingPhase.Faulted;
                using (Host())
                {
                    ReleasePanel(_panel);
                    _edit.AttachTrial(null,null);
                    _edit.SetScope(_original);
                    Canvas.Making=null;
                    Canvas.Left=_left;
                    Canvas.Right=_right;
                    Canvas.RestoreTool(_mode);
                    Canvas.EndDisplay(_originalWhite);
                    workspace.ActivateMakingTarget(next);
                }
                if (_transfer)
                {
                    _transfer.rooms=_transfer.rooms.OrderBy(x=>x==state).ToArray();
                    state.Apply(next);
                }
                _edit=edit;
                _key=edit.Key;
                _stamp=stamp;
                _sourceStamp=source;
                _current=doc;
                _start=start;
                Canvas=next;
                _original=edit.CurrentScope;
                _originalWhite=next.White;
                _left=next.Left;
                _right=next.Right;
                _mode=next.Mode;
                _page=next.Page;
                next.Left=next.Right=false;
                next.Making=this;
                next.StartPoint=start.feet;
                FailedChange=null;
                GameBinding=EmberWorkspace.NextBinding();
                ConfirmedVersion=edit.Version;
                edit.AttachTrial(Editable,new Replica {owner=this});
                Check();
                Require(Paused(),"切房后暂停已失效");
                next.Status="已切房 · 暂停编辑";
                next.Repaint();
                Phase=EmberMakingPhase.Editing;
            }
            catch
            {
                if (!Paused()) Phase=EmberMakingPhase.Faulted;
                throw;
            }
            finally { _busy=previousBusy; }
        }
        #endregion
    }
}

namespace Ember.LevelAuthoring.Editor
{
    internal sealed partial class EmberWorkbenchSession
    {
        internal EmberRoomCanvas MakingTarget(EmberMakingSession owner,IEmberMakingSource source,
            RoomKey key,string slot,EmberMakingTransfer.Room state)
        {
            string path=EmberLevelDraftStore.DraftPath(key,slot);
            if (!_rooms.TryGetValue(path,out var target) && state!=null)
            {
                var edit=EmberLevelEditSession.Resume(key,slot,owner);
                try
                {
                    if (edit.MakingStamp()!=state.stamp) throw new InvalidOperationException("目标草稿已变化");
                    target=new EmberRoomCanvas(edit,source,()=>CurrentEdit(edit),Repaint,ShowRoom) {Workspace=this};
                    _rooms.Add(path,target);
                }
                catch { edit.Close(); throw; }
            }
            if (!HasAccess || target==null || target==Room || !target.Alive || target.IsInteracting ||
                target.Making!=null || !ReferenceEquals(target.Source,source) || target.TrialGraph!=null ||
                !string.IsNullOrEmpty(target.Page) || !string.IsNullOrEmpty(state?.page))
                throw new InvalidOperationException("请先在编辑模式打开目标房间并结束预览");
            return target;
        }

        internal void ActivateMakingTarget(EmberRoomCanvas target)
        {
            UnbindAll();
            _room=target;
        }
    }
}

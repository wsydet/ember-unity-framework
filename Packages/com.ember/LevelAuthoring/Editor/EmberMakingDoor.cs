using System;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    /// <summary>仅在离开所有触发区后返回 Outside。悬空、方向无效或位置不确定时返回 Hold。</summary>
    public enum EmberDoorContact { Hold, Outside, Enter }

    /// <summary>当前世界同步报告的单次有向连接。房间身份在构造时冻结。</summary>
    public sealed class EmberDoorRequest
    {
        #region 内部参数
        private readonly RoomKey _source,_target;
        public RoomKey Source => _source==null?null:Codec.Copy(_source);
        public RoomKey Target => _target==null?null:Codec.Copy(_target);
        public string RequestId { get; }
        public string Slot { get; }
        public string EntryId { get; }
        public long ConfirmedVersion { get; }
        public long GameBinding { get; }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public EmberDoorRequest(string requestId,RoomKey source,string slot,long confirmedVersion,
            long gameBinding,RoomKey target,string entryId)
        {
            RequestId=requestId;
            _source=source==null?null:Codec.Copy(source);
            Slot=slot;
            ConfirmedVersion=confirmedVersion;
            GameBinding=gameBinding;
            _target=target==null?null:Codec.Copy(target);
            EntryId=entryId;
        }

        internal bool Matches(string requestId,RoomKey source,string slot,long version,long binding) =>
            !string.IsNullOrWhiteSpace(RequestId) && RequestId==requestId && GameBinding==binding && binding>0 &&
            ConfirmedVersion==version && !string.IsNullOrWhiteSpace(EntryId) &&
            EmberMakingSession.SameHost(source,slot,_target,Slot) && _source!=null && Codec.Equal(_source,source) &&
            source.hostGuid==_target.hostGuid && source.definitionGuid==_target.definitionGuid;

        internal void Verify(IEmberMakingDoorWorld world,bool entered)
        {
            if (!world.ValidateDoor(this,entered))
                throw new InvalidOperationException("过门方向、入口或路线已变化");
        }
        #endregion
    }

    /// <summary>可选的制作过门。由绑定世界提供有向路线和实际落点，不授予面板写权限。</summary>
    public interface IEmberMakingDoorWorld : IEmberMakingRoomSwitch
    {
        /// <summary>只读采样。重复 Enter 会忽略，勿在此分配需释放的资源或修改世界。</summary>
        EmberDoorContact ReadDoor(long gameBinding,out EmberDoorRequest request);
        /// <summary>独占暂停下复核有向路线、配置及角色位置。进入后仍须保留回滚所需资源。</summary>
        bool ValidateDoor(EmberDoorRequest request,bool entered);
        /// <summary>决议后、恢复前释放临时资源，不可抛错。中断和撤权由世界 Dispose 兜底。</summary>
        void FinishDoor(bool committed,string error);
    }

    internal sealed class EmberDoorGate
    {
        #region 内部参数
        private int _frame=-1;
        private bool _occupied;
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        internal bool Take(IEmberMakingDoorWorld world,int frame,long binding,out EmberDoorRequest request)
        {
            request=null;
            if (_frame==frame) return false;
            _frame=frame;
            EmberDoorContact contact;
            try { contact=world.ReadDoor(binding,out request); }
            catch
            {
                if (_occupied) return false;
                _occupied=true;
                throw;
            }
            if (contact==EmberDoorContact.Outside) _occupied=false;
            if (_occupied || contact!=EmberDoorContact.Enter) return false;
            _occupied=true;
            return true;
        }

        // 完成通知只发送一次。继续失败不能被当成可恢复的入口阻挡，也不能再次决议。
        internal static void Complete(IEmberMakingDoorWorld world,string failure,Action resume)
        {
            world.FinishDoor(failure==null,failure);
            resume();
        }
        #endregion
    }

    public sealed partial class EmberMakingSession
    {
        #region 内部参数
        private readonly EmberDoorGate _doorGate=new();
        private bool DoorGame => !_disposed && !_pendingFrame && !_staged && !_dispatching && _panel==null &&
            _view?.Bound==true && _view.Focused &&
            EditorApplication.isPlaying && EditorApplication.isPlayingOrWillChangePlaymode &&
            !EditorApplication.isPaused && !EditorApplication.isCompiling && !EditorApplication.isUpdating &&
            Canvas.Workspace?.Room==Canvas && Canvas.Making==this && !Canvas.IsInteracting &&
            _edit.Version==ConfirmedVersion && ReferenceEquals(EmberLevelTrialSession.Making,this);
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private bool DoorBound(EmberDoorRequest request) => DoorGame && Phase==EmberMakingPhase.Editing &&
            request.Matches(RequestId,_key,_edit.Slot,ConfirmedVersion,GameBinding);

        private void PollDoor()
        {
            // 世界帧去重。制作暂停、编辑器暂停与过渡期间均不消费开口。
            if (!Independent || _world is not IEmberMakingDoorWorld world || _busy || _pause!=null ||
                Phase!=EmberMakingPhase.Running || Time.timeScale<=0 || !DoorGame || _world.Busy) return;

            _busy=true;
            try
            {
                string failure=null;
                bool frozen=false;
                bool freezing=false;
                try
                {
                    if (!_doorGate.Take(world,Time.frameCount,GameBinding,out var request)) return;
                    Require(request!=null && request.Matches(RequestId,_key,_edit.Slot,ConfirmedVersion,GameBinding),
                        "过门请求、来源、版本或目标无效");
                    Check();
                    ValidatePoint(_current);
                    Require(DoorGame && !_world.Busy && _pause==null,"过门前世界或绑定已变化");
                    freezing=true;
                    Freeze();
                    freezing=false;
                    frozen=true;
                    SwitchRoom(request.Target,request.Slot,request);
                }
                catch (Exception error)
                {
                    if (_disposed || freezing || Phase==EmberMakingPhase.Faulted || !frozen && _pause!=null) throw;
                    failure=error.Message;
                }

                // 切房成功后 Tick 的外层 Host 仍指向旧房。恢复和通知使用当前房间的租约。
                using var current=Host();
                EmberDoorGate.Complete(world,failure,()=>
                {
                    _world.Verify(_current.CloneSnapshot());
                    Check();
                    if (!frozen) return;
                    Require(DoorGame && Paused(),"过门后失去 Game 或暂停，停止制作");
                    Thaw(false);
                });
                if (failure!=null) Canvas.Notice("未能过门，已留在当前房间。"+failure,MessageType.Warning);
                Canvas.Workspace.Signal(Canvas,failure==null?EmberWorkspaceEvent.Room:EmberWorkspaceEvent.Failed,
                    "Door",failure,EmberWorkspaceAction.Jump);
                Canvas.Repaint();
            }
            catch (Exception error)
            {
                if (!_disposed)
                {
                    Phase=EmberMakingPhase.Faulted;
                    Canvas.Status="过门中断，停止制作并恢复现场。"+error.Message;
                }
                throw;
            }
            finally { _busy=false; }
        }
        #endregion
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Ember.Core.Editor;
using Ember.LevelAuthoring.Editor.Editing;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    /// <summary>借用已运行房间。Current 须核对实际游戏代次，Dispose 仅释放编辑接线。</summary>
    public interface IEmberAttachedGameWorld : IEmberMakingWorld
    {
        object RoomInstance { get; }
        object Player { get; }
        Vector2 PlayerFeet { get; }
    }

    internal sealed class EmberGameAttachment : IDisposable
    {
        #region 内部参数
        internal readonly IEmberAttachedGameWorld World;
        internal readonly IEmberMakingStore Store;
        private readonly object _room,_player;
        private bool _disposed;
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        internal EmberGameAttachment(IEmberAttachedGameWorld world,IEmberMakingWorld active)
        {
            if (world==null || ReferenceEquals(world,active))
                throw new ArgumentException("请提供新游戏编辑接线",nameof(world));
            World=world;
            try
            {
                var store=world.Store;
                if (store==null || ReferenceEquals(store,active?.Store))
                    throw new InvalidOperationException("请提供独立编辑存储");
                Store=store;
                _room=world.RoomInstance;
                _player=world.Player;
            }
            catch { Dispose(); throw; }
        }

        internal bool Current()
        {
            if (_disposed) return false;
            var feet=World.PlayerFeet;
            return EmberMakingSession.SameInstance(_room,World.RoomInstance) &&
                EmberMakingSession.SameInstance(_player,World.Player) &&
                float.IsFinite(feet.x) && float.IsFinite(feet.y);
        }

        internal void Verify(Document document)
        {
            if (!Current() || World.Busy) throw new InvalidOperationException("请等待游戏房间和玩家就绪");
            World.Verify(document.CloneSnapshot());
            if (!Current() || World.Busy) throw new InvalidOperationException("核验期间游戏已变化");
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed=true;
            try { World.Dispose(); }
            finally { Store?.Dispose(); }
        }
        #endregion
    }

    public sealed partial class EmberMakingSession
    {
        #region 内部参数
        private readonly EmberGameAttachment _game;
        public bool IsAttached => _game!=null;
        public Vector2 PlayerFeet => IsAttached?_game.World.PlayerFeet:_start.feet;
        internal bool GameBound => IsAttached ? !_disposed && Live() : _view?.Bound==true;
        internal bool Changing => _busy || _disposed || _dispatching;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        internal static bool SameInstance(object original,object current) =>
            original!=null && ReferenceEquals(original,current) && (original is not UnityEngine.Object obj || obj);

        internal EmberMakingSession(RoomKey key,EmberGameAttachment game)
        {
            EmberExtensionProject.Require(EmberExtensionProject.LevelTrial);
            _trialScope=EmberExtensionProject.CaptureScope(EmberExtensionProject.LevelTrial);
            _scope=EmberExtensionProject.CaptureScope(EmberExtensionProject.LevelAuthoring);
            _key=key.Clone();
            _source=EmberLevelAdapters.Get(key.adapterId) as IEmberIndependentMakingSource ??
                throw new InvalidOperationException("当前适配器未登记独立制作能力");
            _game=game;
            _world=game.World;
            var store=game.Store;
            _store=store;
            _storage=store.Identity;
            _request=new EmberLevelTrialRequest {requestId=store.RequestId,adapterId=key.adapterId,levelId=key.levelId};
            Independent=true;
            _entered=_leaving=true;
            Require(Live() && !string.IsNullOrWhiteSpace(_storage),"实际游戏房间、玩家或编辑隔离无效");
        }

        internal void Attach(string slot)
        {
            ResolveSlot(_source,_key,slot);
            _edit=EmberLevelEditSession.Resume(_key,slot,this);
            using var host=Host();
            _stamp=_edit.MakingStamp();
            _sourceStamp=_edit.MakingSource();
            _current=_edit.ResumeDocument();
            _game.Verify(_current);
            Require(Live(),"游戏在绑定期间已换房");
            var workspace=EmberWorkbenchSession.Shared;
            Canvas=workspace.AttachRoom(_edit,_source);
            _original=_edit.CurrentScope;
            _edit.SetScope(new Scope {linked=true,pan=PlayerFeet});
            ConfirmedVersion=_edit.Version;
            GameBinding=EmberWorkspace.NextBinding();
            Canvas.Making=this;
            AssemblyReloadEvents.beforeAssemblyReload+=OnReload;
            Check();
            Phase=EmberMakingPhase.Running;
            Canvas.Status="游戏运行中 · 暂停后编辑";
            Canvas.RestoreDisplay(workspace.GameWhite);
            workspace.Signal(Canvas,EmberWorkspaceEvent.Started,"AttachGame");
            Canvas.Repaint();
        }

        internal void ReleaseGame()
        {
            try { Dispose(); }
            finally
            {
                // 先撤销面板绑定和显示租约，回调退出后再释放游戏接线。
                try
                {
                    if (Canvas==null) _edit?.Close();
                    else Canvas.Workspace.DetachRoom(Canvas);
                }
                finally { _game.Dispose(); }
            }
        }
        #endregion
    }
}

namespace Ember.LevelAuthoring.Editor
{
    internal sealed partial class EmberWorkbenchSession
    {
        #region 内部方法
        internal EmberRoomCanvas AttachRoom(EmberLevelEditSession edit,IEmberMakingSource source)
        {
            Capture();
            if (_room!=null || _rotationPending || _closing || !HasAccess)
                throw new InvalidOperationException("原工作区尚未释放或身份已失效");
            foreach (var window in _windows.Keys.OfType<EmberLevelWorkbench>()) if (window) window.PrepareRoom();
            UnbindAll();
            var canvas=CreateCanvas(edit,source);
            _rooms.Add(EmberLevelDraftStore.DraftPath(edit.Key,edit.Slot),canvas);
            return _room=canvas;
        }

        internal void DetachRoom(EmberRoomCanvas canvas)
        {
            try { UnbindAll(); }
            finally
            {
                _rooms.Remove(EmberLevelDraftStore.DraftPath(canvas.Session.Key,canvas.Session.Slot));
                if (_room==canvas) _room=null;
                canvas.Close();
                Repaint();
            }
        }
        #endregion
    }

    public static partial class EmberLevelTrialSession
    {
        #region 内部参数
        private static readonly HashSet<string> GameIds=new();
        private static bool _changingGame;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static void DetachGame()
        {
            var owner=Making;
            if (owner?.IsAttached!=true || owner.Phase==EmberMakingPhase.Returning) return;
            if (EmberLevelEditSession.DeferWhileBusy(()=>Stop(owner.RequestId))) return;
            try { owner.ReleaseGame(); }
            catch (Exception e) { ReportFailure("释放游戏编辑失败 "+e.Message); }
            finally { Making=null; }
        }

        private static void TickGame()
        {
            var owner=Making;
            try
            {
                if (!EditorApplication.isPlaying || !EditorApplication.isPlayingOrWillChangePlaymode ||
                    !EmberLevelAdapters.IsAvailable(owner.Canvas.Key.adapterId))
                {
                    DetachGame();
                    return;
                }
                owner.Tick();
            }
            catch (Exception e)
            {
                ReportFailure(owner.RequestId,e.Message);
                Stop(owner.RequestId);
            }
        }

        internal static string GameSlot(string slot)
        {
            if (!Guid.TryParseExact(slot,"N",out var id) || id==Guid.Empty)
                throw new ArgumentException("请提供隔离编辑槽 GUID",nameof(slot));
            return "live-"+id.ToString("N");
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        /// <summary>在正常 Play 的房间就绪后绑定或换绑。使用新请求 ID，解绑调用 Stop(session.RequestId)。</summary>
        public static EmberMakingSession AttachGame(RoomKey key,string slot,IEmberAttachedGameWorld world)
        {
            var game=new EmberGameAttachment(world,Making?.World);
            if (_changingGame || _starting || _state!=null || Making?.Changing==true ||
                !EditorApplication.isPlaying || !EditorApplication.isPlayingOrWillChangePlaymode ||
                EditorApplication.isCompiling || EditorApplication.isUpdating || EditorUtility.scriptCompilationFailed)
            {
                game.Dispose();
                throw new InvalidOperationException("请在正常 Play 房间就绪且制作空闲后绑定");
            }
            _changingGame=true;
            try
            {
                var store=game.Store;
                if (string.IsNullOrWhiteSpace(store.RequestId) || GameIds.Contains(store.RequestId))
                    throw new InvalidOperationException("请为每次绑定提供独立编辑接线、隔离存储与新请求 ID");
                var local=GameSlot(slot);
                var owner=new EmberMakingSession(key,game);
                DetachGame();
                if (Making!=null) throw new InvalidOperationException("请等待编辑事务释放旧房间");
                GameIds.Add(owner.RequestId);
                Making=owner;
                try
                {
                    ReportFailure(null);
                    owner.Attach(local);
                    if (Making!=owner) throw new InvalidOperationException("绑定已取消");
                    return owner;
                }
                catch (Exception error)
                {
                    ReportFailure(error.Message);
                    DetachGame();
                    throw;
                }
            }
            catch { game.Dispose(); throw; }
            finally { _changingGame=false; }
        }
        #endregion
    }
}

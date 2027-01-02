using System;
using System.Collections.Generic;
using Ember.Core.Editor;
using Ember.LevelAuthoring.Editor.Editing;
using UnityEditor;

namespace Ember.LevelAuthoring.Editor.Editing
{
    /// <summary>预备稿只含来源与隔离数据，没有世界接线、暂停、面板或写授权。</summary>
    public sealed class EmberPreparedRoom
    {
        #region 内部参数
        private readonly RoomKey _key;
        private readonly Func<string> _revision;
        private readonly string _expected;
        private readonly IEmberIndependentMakingSource _source;
        private readonly EmberLevelEditSession _prototype;
        internal readonly string Stamp,SourceStamp;
        internal readonly Document Document;
        public RoomKey Key => _key.Clone();
        public string Slot => _prototype.Slot;
        public long Version => _prototype.Version;
        public object RoomInstance { get; }
        public long Generation { get; }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        internal EmberPreparedRoom(RoomKey key,string slot,object roomInstance,long generation,Func<string> revision)
        {
            _key=key.Clone();
            RoomInstance=roomInstance;
            Generation=generation;
            _revision=revision;
            string local=EmberLevelTrialSession.GameSlot(slot);
            if (generation<1 || !EmberMakingSession.SameInstance(roomInstance,roomInstance) ||
                revision==null || string.IsNullOrWhiteSpace(_expected=revision()))
                throw new InvalidOperationException("请提供有效房间实例、代次和来源版本");
            _source=EmberLevelAdapters.Get(_key.adapterId) as IEmberIndependentMakingSource ??
                throw new InvalidOperationException("当前适配器未登记独立制作能力");
            using (EmberWorkspaceTiming.Measure("Game.ResolveSlot"))
                EmberMakingSession.ResolveSlot(_source,_key,local);
            _prototype=EmberLevelEditSession.Preload(_key,local);
            Stamp=_prototype.MakingStamp();
            SourceStamp=_prototype.MakingSource();
            using var host=new EmberLevelEditSession.HostScope(_prototype);
            Document=_prototype.ResumeDocument();
            Check();
        }

        internal void CheckSource()
        {
            using var timing=EmberWorkspaceTiming.Measure("Game.Revision");
            if (!EmberMakingSession.SameInstance(RoomInstance,RoomInstance) ||
                _revision()!=_expected || !EmberMakingSession.SameInstance(RoomInstance,RoomInstance) ||
                !ReferenceEquals(_source,EmberLevelAdapters.Get(_key.adapterId)))
                throw new InvalidOperationException("游戏实例、来源或依赖已变化，请重新预备");
        }

        internal void Check()
        {
            CheckSource();
            if (Stamp!=_prototype.MakingStamp()) throw new InvalidOperationException("隔离草稿已变化，请重新预备");
        }

        internal EmberLevelEditSession Open(bool presentation=false) => _prototype.OpenPrepared(presentation);
        internal IEmberIndependentMakingSource Source => _source;
        #endregion
    }

    /// <summary>正常 Play 的编辑会话，游戏仍拥有玩家、房间和显示资源。仅在主线程按游戏事件调用。</summary>
    public sealed class EmberAttachedSession : IDisposable
    {
        #region 内部参数
        private readonly Dictionary<string,EmberPreparedRoom> _rooms=new();
        private readonly Dictionary<string,long> _generations=new();
        private readonly string _authoring,_trial;
        private bool _busy,_closing;
        public string SessionId { get; }
        public bool IsDisposed { get; private set; }
        public EmberPreparedRoom Current { get; internal set; }
        /// <summary>三窗正在展示的房间。挂起期间可与拥有游戏接线的 Current 不同。</summary>
        public EmberPreparedRoom Presented => EmberLevelTrialSession.Game==this
            ? EmberLevelTrialSession.Making?.Presentation??Current : null;
        public bool White => EmberLevelTrialSession.Game==this &&
            (EmberLevelTrialSession.Making?.Canvas?.White??EmberWorkbenchSession.Shared.GameWhite);
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private bool Registered(EmberPreparedRoom room) => room!=null &&
            _rooms.TryGetValue(room.Key.roomId,out var latest) && latest==room;

        // 同代次重备已在 Prepare 核对过实例、完整键和槽。原接线仍按自己的最新确认稿恢复。
        private bool Resident(EmberPreparedRoom room) => room!=null &&
            _rooms.TryGetValue(room.Key.roomId,out var latest) && latest.Generation==room.Generation;

        internal bool Valid => !IsDisposed && !_closing &&
            EmberExtensionProject.AllowsScope(EmberExtensionProject.LevelTrial,_trial) &&
            EmberExtensionProject.AllowsScope(EmberExtensionProject.LevelAuthoring,_authoring);

        private void Enter()
        {
            if (_busy || !Valid || EmberLevelTrialSession.Making?.Changing==true ||
                EmberLevelEditSession.InTransaction)
                throw new InvalidOperationException("游戏编辑会话已失效或正在切换");
            _busy=true;
        }

        private void Leave()
        {
            _busy=false;
            if (_closing) Dispose();
        }

        private bool Track(EmberMakingSession owner,long generation,bool resume)
        {
            if (_busy || !Valid || owner==null || owner.Changing || EmberLevelTrialSession.Game!=this ||
                owner!=EmberLevelTrialSession.Making || generation!=owner.PlayerGeneration ||
                resume && (owner.Presentation!=null || !Resident(Current))) return false;
            Enter();
            try { return owner.TrackPlayer(resume); }
            finally { Leave(); }
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        internal EmberAttachedSession(string sessionId)
        {
            SessionId=sessionId;
            _authoring=EmberExtensionProject.CaptureScope(EmberExtensionProject.LevelAuthoring);
            _trial=EmberExtensionProject.CaptureScope(EmberExtensionProject.LevelTrial);
        }

        /// <summary>slot 为 N 格式 GUID。revision 须同步反映来源、依赖、目录授权和项目覆盖版本。</summary>
        public EmberPreparedRoom Prepare(RoomKey key,string slot,object roomInstance,long generation,Func<string> revision)
        {
            using var timing=EmberWorkspaceTiming.Measure("Game.Prepare",SessionId,key?.roomId);
            Enter();
            try
            {
                string id=key.roomId;
                if (_generations.TryGetValue(id,out long previous) && (generation<previous ||
                    generation==previous && (!_rooms.TryGetValue(id,out var prior) ||
                        !EmberMakingSession.SameInstance(prior.RoomInstance,roomInstance) ||
                        !Codec.Equal(prior.Key,key) || prior.Slot!=EmberLevelTrialSession.GameSlot(slot))))
                    throw new InvalidOperationException("房间代次已卸载、落后或身份不符");
                var room=EmberLevelEditSession.Serial(()=>new EmberPreparedRoom(key,slot,roomInstance,generation,revision));
                if (!Valid) throw new InvalidOperationException("预备期间游戏会话已变化");
                _generations[id]=generation;
                return _rooms[id]=room;
            }
            finally { Leave(); }
        }

        /// <summary>仅在游戏已切至该实例时调用。每次提供全新编辑接线、独立存储及请求 ID。</summary>
        public EmberMakingSession Activate(EmberPreparedRoom room,IEmberAttachedGameWorld world)
        {
            using var timing=EmberWorkspaceTiming.Measure("Game.Activate",SessionId,room?.Key.roomId);
            var game=new EmberGameAttachment(world,EmberLevelTrialSession.Making?.World);
            try
            {
                Enter();
                try
                {
                    if (!Registered(room) || !EmberMakingSession.SameInstance(room.RoomInstance,world.RoomInstance))
                        throw new InvalidOperationException("预备目标已过期或房间实例不一致");
                    room.Check();
                    return EmberLevelTrialSession.ActivateGame(this,room,game);
                }
                finally { Leave(); }
            }
            catch { game.Dispose(); throw; }
        }

        /// <summary>同步通知。异步回调须在订阅时冻结 PlayerGeneration 并调用带代次重载。</summary>
        public bool Suspend(EmberMakingSession owner) => Suspend(owner,owner?.PlayerGeneration??0);
        public bool Resume(EmberMakingSession owner) => Resume(owner,owner?.PlayerGeneration??0);
        public bool Suspend(EmberMakingSession owner,long generation) => Track(owner,generation,false);
        public bool Resume(EmberMakingSession owner,long generation) => Track(owner,generation,true);

        /// <summary>仅在挂起后按实际展示事件调用。切换成功后重新捕获 PlayerGeneration。
        /// 过时通知返回 false，来源或草稿变化抛出异常。跨房接管仍须 Activate。</summary>
        public bool PresentSuspended(EmberMakingSession owner,long generation,EmberPreparedRoom target)
        {
            if (_busy || !Valid || EmberLevelTrialSession.Game!=this || owner==null ||
                owner!=EmberLevelTrialSession.Making || generation!=owner.PlayerGeneration ||
                !owner.CanPresent || !Registered(target)) return false;
            using var timing=EmberWorkspaceTiming.Measure("Game.Present",SessionId,target.Key.roomId);
            Enter();
            try
            {
                target.Check();
                if (!Valid || !owner.CanPresent || !Registered(target)) return false;
                if (Presented!=target) owner.Present(target==Current?null:target);
                return Valid && owner==EmberLevelTrialSession.Making;
            }
            finally { Leave(); }
        }

        /// <summary>同实例同代次重备后，仅最新登记凭证可卸载该实例。</summary>
        public bool Release(EmberPreparedRoom room)
        {
            if (IsDisposed || room==null) return false;
            bool unload=Registered(room);
            if (!unload && (Resident(room) || Current!=room && Presented!=room)) return false;
            Enter();
            try
            {
                if (unload) _rooms.Remove(room.Key.roomId);
                bool Removed(EmberPreparedRoom candidate) => candidate==room || unload &&
                    candidate?.Generation==room.Generation && candidate.Key.roomId==room.Key.roomId;
                if (Removed(Current))
                    EmberLevelTrialSession.ReleaseRoom(this);
                else if (Removed(Presented))
                {
                    var owner=EmberLevelTrialSession.Making;
                    try
                    {
                        if (!Resident(Current) || !owner.CanPresent) EmberLevelTrialSession.ReleaseRoom(this);
                        else
                        {
                            owner.CheckAttached(_rooms[Current.Key.roomId]);
                            if (Valid && owner.CanPresent) owner.Present(null);
                            else EmberLevelTrialSession.ReleaseRoom(this);
                        }
                    }
                    catch { EmberLevelTrialSession.ReleaseRoom(this); throw; }
                }
                return true;
            }
            finally { Leave(); }
        }

        public void Dispose()
        {
            if (IsDisposed) return;
            _closing=true;
            if (_busy || EmberLevelEditSession.DeferWhileBusy(Dispose)) return;
            IsDisposed=true;
            _rooms.Clear();
            _generations.Clear();
            EmberLevelTrialSession.EndGame(this);
        }
        #endregion
    }
}

namespace Ember.LevelAuthoring.Editor
{
    public static partial class EmberLevelTrialSession
    {
        #region 内部参数
        internal static EmberAttachedSession Game { get; private set; }
        internal static bool NormalPlay => EditorApplication.isPlaying && EditorApplication.isPlayingOrWillChangePlaymode &&
            !EditorApplication.isCompiling && !EditorApplication.isUpdating && !EditorUtility.scriptCompilationFailed;
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public static EmberAttachedSession BeginGame(string sessionId)
        {
            if (!NormalPlay || _changingGame || _starting || Active || string.IsNullOrWhiteSpace(sessionId))
                throw new InvalidOperationException("请在空闲的正常 Play 中提供游戏会话标识");
            EmberExtensionProject.Require(EmberExtensionProject.LevelTrial);
            var session=new EmberAttachedSession(sessionId);
            if (!session.Valid) throw new InvalidOperationException("游戏制作扩展未启用");
            Game=session;
            AssemblyReloadEvents.beforeAssemblyReload+=session.Dispose;
            return session;
        }

        internal static void ReleaseRoom(EmberAttachedSession session)
        {
            if (Game!=session) return;
            DetachGame();
            session.Current=null;
        }

        internal static void EndGame(EmberAttachedSession session)
        {
            if (Game!=session) return;
            AssemblyReloadEvents.beforeAssemblyReload-=session.Dispose;
            try { ReleaseRoom(session); }
            finally { Game=null; }
        }

        internal static EmberMakingSession ActivateGame(EmberAttachedSession session,EmberPreparedRoom room,EmberGameAttachment game)
        {
            if (Game!=session || !NormalPlay || string.IsNullOrWhiteSpace(game.Store.RequestId) ||
                !GameIds.Add(game.Store.RequestId))
                throw new InvalidOperationException("请检查正常 Play 会话和新请求 ID");
            var owner=new EmberMakingSession(room.Key,game);
            using (EmberWorkspaceTiming.Measure("Game.Verify",owner.RequestId)) game.Verify(room.Document);
            room.Check();
            if (!session.Valid || !NormalPlay) throw new InvalidOperationException("核验期间会话失效");
            using (EmberWorkspaceTiming.Measure("Game.Release",owner.RequestId)) ReleaseRoom(session);
            using var window=EmberWorkspaceTiming.Measure("Game.Window",owner.RequestId);
            if (Making!=null || !session.Valid) throw new InvalidOperationException("旧画布未释放或操作已取消");
            session.Current=room;
            Making=owner;
            try
            {
                ReportFailure(null);
                owner.Attach(room.Slot,room);
                if (!session.Valid) throw new InvalidOperationException("挂接期间会话已取消");
                return owner;
            }
            catch { ReleaseRoom(session); throw; }
        }
        #endregion
    }
}

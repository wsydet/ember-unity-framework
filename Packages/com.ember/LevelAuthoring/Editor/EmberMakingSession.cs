using System;
using System.Linq;
using Ember.Core.Editor;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    [Serializable]
    public sealed class EmberMakingStart
    {
        public string support, abilities, baseline;
        public Vector2 feet;
        public int facing;
    }

    /// <summary>项目独立生成和持有实际存储，启动前即完成绑定。不得回退到正式存储。</summary>
    public interface IEmberMakingStore : IDisposable
    {
        string RequestId { get; }
        string Identity { get; }
        bool IsIsolated { get; }
    }

    public interface IEmberMakingSource : IEmberWorkbenchSource,IEmberTrialSceneSource
    {
        EmberMakingStart ResolveStart(RoomKey key,string slot,Document document,Vector2 feet);
        IEmberMakingStore PrepareIsolation(EmberLevelTrialRequest request,RoomKey key,string slot);
        bool Authorize(EmberLevelTrialRequest request,EmberTrialScenePlan plan,RoomKey key,string slot,
            EmberMakingStart start,IEmberMakingStore store);
        void BeginMaking(EmberLevelTrialRequest request);
        // 只在进入 Play 后由本轮调用一次。项目可先等待实际房间激活。
        bool Ready(string requestId);
        IEmberMakingWorld Acquire(EmberLevelTrialRequest request,RoomKey key,Document document,
            EmberMakingStart start,EmberCanvasDisplay display);
        void EndMaking(string requestId);
    }

    /// <summary>暂停覆盖玩家输入、计时、跟随和模拟。Verify 检查实际世界、成员和碰撞，失败抛错。</summary>
    public interface IEmberMakingWorld : ITrialReplica,IDisposable
    {
        IEmberMakingStore Store { get; }
        Camera Camera { get; }
        bool Current(string requestId,RoomKey key);
        bool Busy { get; }
        IDisposable Pause();
        bool OwnsPause(IDisposable lease);
        bool Supports(Part member);
        void Validate(Document after,Impact impact,EmberMakingStart start);
        void Verify(Document document);
        void Reset(Document current,EmberMakingStart start);
        void Display(Scope scope,bool white);
        void Run(Event input);
        void ClearInput();
    }

    internal interface IEmberMakingCommit { void Committed(); }

    public enum EmberMakingPhase { Preparing,Running,Editing,Publishing,Retrying,Faulted,Returning }

    /// <summary>只由工作台创建。一次 Play、一份来源、一个槽。旧请求及暂停前的命令不会取得新授权。</summary>
    public sealed partial class EmberMakingSession
    {
        #region 内部参数
        private sealed class Replica : ITrialReplica,IEmberMakingCommit
        {
            internal EmberMakingSession owner;
            public void Stage(Document after,Impact impact) => owner.Stage(after,impact);
            public void Publish() => owner.Publish();
            public void Rollback() => owner.Rollback();
            public void Committed() => owner.Committed();
        }

        private EmberLevelEditSession _edit;
        private IEmberMakingSource _source;
        private EmberMakingStart _start;
        private RoomKey _key;
        private string _sourceStamp;
        private readonly string _scope, _trialScope;
        private Scope _original;
        private string _page;
        private EmberCanvasMode _mode;
        private readonly Func<EmberLevelDescriptor,string> _graph;
        private bool _left,_right;
        private EmberLevelTrialRequest _request;
        private string _signature,_stamp,_storage;
        private IEmberMakingStore _store;
        private IEmberMakingWorld _world;
        private EmberMakingView _view;
        private EditorWindow _gameTarget;
        private IDisposable _pause;
        private Document _current,_candidate;
        private EmberLevelEditSession.Checkpoint _backup;
        private bool _pendingFrame,_originalWhite;
        internal EmberLevelEditSession.HostScope Host() => new(_edit);
        private bool _leaving,_entered,_begun,_busy,_staged,_disposed,_focusOnBind;
        private readonly EnterPlayModeOptions _options=EditorSettings.enterPlayModeOptions;
        private int _frame;
        private double _deadline,_nextCheck;
        private Vector3 _position;
        private float _size;
        internal EmberLevelDescriptor Level { get; }
        internal EmberRoomCanvas Canvas { get; private set; }
        internal IEmberMakingWorld World => _world;
        internal EmberMakingView View => _view;
        public EmberMakingStart Start => IsAttached?new EmberMakingStart {feet=PlayerFeet}:Codec.Copy(_start);
        public EmberMakingPhase Phase { get; private set; }
        public string RequestId => _request?.requestId;
        public Document FailedChange { get; private set; }
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        internal EmberMakingSession(EmberRoomCanvas canvas,Vector2 feet,bool independent=false)
        {
            EmberExtensionProject.Require(EmberExtensionProject.LevelTrial,true);
            _trialScope=EmberExtensionProject.CaptureScope(EmberExtensionProject.LevelTrial);
            _scope=EmberExtensionProject.CaptureScope(EmberExtensionProject.LevelAuthoring);
            Canvas=canvas;
            _originalWhite=canvas.White;
            _edit=canvas.Edit;
            _key=_edit.Key;
            _source=canvas.Source as IEmberMakingSource ?? throw new InvalidOperationException("未登记制作，使用完整重开");
            Independent=independent;
            Require(!Independent || _source is IEmberIndependentMakingSource,"适配器未声明输入隔离，请使用 Game 内制作");
            Require(canvas.Workbench && !canvas.PickStart && !canvas.IsInteracting && canvas.Page=="","请先结束预览并返回房间");
            Require(!Independent || canvas.Workbench.Role==EmberLevelPanelRole.Room,"请先打开房间编辑画布");
            ResolveSlot(_source,_key,_edit.Slot);
            if (!_source.Discover().Any()) throw new InvalidOperationException("请选择当前模式的制作宿主");
            Level=_source.Discover().Single(l=>l.id==_key.levelId && l.adapterId==_key.adapterId);
            _current=_edit.Snapshot();
            _stamp=_edit.MakingStamp();
            _sourceStamp=_edit.MakingSource();
            _start=Codec.Copy(_source.ResolveStart(_edit.Key,_edit.Slot,_current.CloneSnapshot(),feet));
            Require(_start!=null && float.IsFinite(feet.x) && float.IsFinite(feet.y) &&
                float.IsFinite(_start.feet.x) && float.IsFinite(_start.feet.y) &&
                !string.IsNullOrWhiteSpace(_start.support) && !string.IsNullOrWhiteSpace(_start.abilities) &&
                !string.IsNullOrWhiteSpace(_start.baseline) && (_start.facing==1 || _start.facing==-1),"试跳点不完整");
            ValidatePoint(_current);
            _original=canvas.Scope;
            _left=canvas.Left;
            _right=canvas.Right;
            _page=canvas.Page;
            _mode=canvas.Mode;
            _graph=canvas.TrialGraph;

        }

        private static void Require(bool value,string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }

        private void ValidatePoint(Document doc) => ValidatePoint(doc,_edit,_start);

        private void ValidatePoint(Document doc,EmberLevelEditSession edit,EmberMakingStart start)
        {
            Require(doc.parts.Any(x=>x.id==start.support) && doc.size.x>start.feet.x && doc.size.y>start.feet.y &&
                start.feet.x>=0 && start.feet.y>=0 && _source.Frame(edit.Key,doc.CloneSnapshot()).issues.Length==0 &&
                Codec.Equal(start,_source.ResolveStart(edit.Key,edit.Slot,doc.CloneSnapshot(),start.feet)),
                "试跳支撑、净空、能力或房间已变化，请重新选择");
        }

        internal bool Owns(EmberLevelTrialRequest request) =>
            !_disposed && ReferenceEquals(EmberLevelTrialSession.Making,this) && _request!=null &&
            ReferenceEquals(EmberLevelAdapters.Get(_key.adapterId),_source) &&
            (IsAttached ? EditorApplication.isPlaying && (request==null || request==_request) :
                Codec.Equal(_request,request) && Codec.Equal(_request,EmberLevelTrialSession.Request)) &&
            (!EditorApplication.isPlaying || _entered && _leaving);

        private void Check(bool disk=true,bool periodic=false,bool prepared=false)
        {
            using var timing=EmberWorkspaceTiming.Measure("Making.Check",RequestId,periodic?"periodic":"immediate");
            using (EmberWorkspaceTiming.Measure("Making.Access"))
            Require(Owns(_request) && EditorSettings.enterPlayModeOptionsEnabled==_enabled && EditorSettings.enterPlayModeOptions==_options &&
                !EditorApplication.isCompiling && !EditorApplication.isUpdating &&
                !EditorUtility.scriptCompilationFailed && Canvas.Alive && Canvas.Edit==_edit &&
                _store?.RequestId==RequestId && _store.IsIsolated && _storage==_store.Identity &&
                !string.IsNullOrWhiteSpace(_storage) &&
                EmberExtensionProject.AllowsScope(EmberExtensionProject.LevelAuthoring,_scope) &&
                EmberExtensionProject.AllowsScope(EmberExtensionProject.LevelTrial,_trialScope),"制作授权、编辑器或存储已失效");
            Require(!disk || _stamp==_edit.MakingStamp(),"本次草稿版本已变化");
            _prepared?.CheckSource();
            if (!prepared)
            {
                using (EmberWorkspaceTiming.Measure("ResolveSlot")) ResolveSlot(_source,_key,_edit.Slot);
                Require(_sourceStamp==_edit.MakingSource(),"房间目录或来源变化");
            }
            if (IsAttached)
            {
                Require(Canvas.Workspace.Room==Canvas && Live(),"当前游戏房间、玩家或工作区已变化");
                return;
            }
            EmberLevelDescriptor level;
            using (EmberWorkspaceTiming.Measure("Provider.Discover"))
                level=_source.Discover().Single(l=>l.id==_key.levelId && l.adapterId==_key.adapterId);
            using (EmberWorkspaceTiming.Measure("Provider.Validate"))
            Require(level.configuration && level.configuration==Level.configuration && !EditorUtility.IsDirty(level.configuration) &&
                !_source.Validate(level,Codec.Copy(_request)).Any(d=>d.Severity==EmberLevelSeverity.Error),"启动配置不再可用");
            string graph;
            using (EmberWorkspaceTiming.Measure("Provider.Graph")) graph=_graph==null?"":_graph(level);
            var signature=EmberTrialSceneAccess.Capture(_request,graph,
                (r,p)=>_source.Authorize(r,p,_edit.Key,_edit.Slot,Start,_store),this);
            _signature??=signature;
            Require(_signature==signature && _store.IsIsolated && _store.Identity==_storage && Owns(_request),
                "场景、依赖或权限变化");
            if (_world!=null) Require(Live(),"实际房间或运行副本已失效");
        }

        private bool Isolated => ReferenceEquals(_store,_world.Store) && _store.IsIsolated &&
            _store.Identity==_storage && _store.RequestId==RequestId;
        private bool Live() => _world!=null && (!Following || EmberLevelTrialSession.Game?.Current==_prepared) &&
            (!IsAttached || _game.Current()) &&
            _world.Camera && _world.Camera.isActiveAndEnabled && Isolated && _world.Current(RequestId,_key.Clone());
        private bool Editable() => _edit.HasHost && Phase==EmberMakingPhase.Editing && !_busy &&
            !EditorApplication.isPaused && !_pendingFrame && _edit.Version==ConfirmedVersion && Paused();

        internal void Prepare(EmberLevelTrialRequest request)
        {
            using var host=Host();
            _request=request;
            Require(_request.position==_start.feet && _request.levelId==_key.levelId && _request.adapterId==_key.adapterId &&
                _request.mode==EmberLevelStartMode.Position,"请求与房间不匹配");
            Canvas.Suspend();
            _store=_source.PrepareIsolation(Codec.Copy(request),_edit.Key,_edit.Slot);
            _storage=_store?.Identity;
            Check();
            ValidatePoint(_current);
            AssemblyReloadEvents.beforeAssemblyReload+=OnReload;
        }

        private void OnReload()
        {
            if (_transfer && _transfer.armed && !_transfer.claimed && _leaving && !_entered &&
                !EditorApplication.isCompiling && EditorApplication.isPlayingOrWillChangePlaymode)
            {
                _transfer.departed=true;
                return;
            }
            EmberLevelTrialSession.Stop(RequestId);
        }

        internal void EnterPlay()
        {
            using var host=Host();
            Check();
            _begun=true;
            _source.BeginMaking(Codec.Copy(_request));
            Check();
            _deadline=EditorApplication.timeSinceStartup+(Reload?60:20);
            if (Reload) FreezeTransfer();
            EditorApplication.isPlaying=true;
        }

        internal void LeavingEditor()
        {
            if (!_leaving && Phase==EmberMakingPhase.Preparing) { _leaving=true; if (_transfer) _transfer.armed=true; }
            else Phase=EmberMakingPhase.Faulted;
        }

        internal void Entered()
        {
            if (!_entered && _leaving && Phase==EmberMakingPhase.Preparing) _entered=true;
            else Phase=EmberMakingPhase.Faulted;
        }

        internal void Tick()
        {
            using var timing=EmberWorkspaceTiming.Measure("Making.Tick",RequestId);
            using var host=Host();
            if (_disposed) return;
            Require(!_busy,"制作事务未正常结束");
            if (Phase==EmberMakingPhase.Faulted) throw new InvalidOperationException(Canvas.Status);
            double now=EditorApplication.timeSinceStartup; // 加载期限用编辑器真实时间，独立于游戏暂停。
            if (Phase==EmberMakingPhase.Preparing)
            {
                Require(now<_deadline && EditorApplication.isPlayingOrWillChangePlaymode,"制作启动已取消或超时");
                if (!_entered || !_source.Ready(RequestId)) return;
                Require(Canvas.Workspace?.Room==Canvas,"制作房间已失效");
                Check();
                if (!IsAttached) ValidatePoint(_current);
                _world=_source.Acquire(Codec.Copy(_request),_edit.Key,_current.CloneSnapshot(),Start,Canvas.Display);
                Require(Live(),"未获得当前房间");
                _world.Verify(_current.CloneSnapshot());
                Check();
                ConfirmedVersion=_edit.Version;
                Canvas.Making=this;
                if (Independent) _world.ClearInput();
                _originalWhite=Canvas.White;
                Canvas.StartPoint=_start.feet;
                Canvas.Status=Independent?"暂停后可在房间画布拖动平台 · 重试回到试跳点":"点击编辑暂停试玩 · 重试回到试跳点";
                Canvas.Left=Canvas.Right=false;
                BindGame(true);
                Phase=EmberMakingPhase.Running;
                Canvas.RefreshDisplay(true);
                Canvas.Workspace.Signal(Canvas,EmberWorkspaceEvent.Started,"Acquire");
                Canvas.Repaint();
                return;
            }
            if (Following && !Live() && !_pendingFrame)
            {
                Require(Isolated && Canvas.Alive && Canvas.Workspace.Room==Canvas && Owns(_request),
                    "游戏编辑隔离或工作区已失效");
                if (!_game.Suspended) Require(TrackPlayer(false),"无法撤销玩家编辑授权");
                return;
            }
            Require(Live(),"制作世界或隔离已丢失");
            if (_pendingFrame && !EditorApplication.isPaused && Time.frameCount!=_frame)
            {
                Check();
                Require(Paused() && _edit.Version==ConfirmedVersion+1,"发布期间丢失暂停或候选版本不连续");
                _world.Verify(_candidate.CloneSnapshot());
                Require(Live() && _world.OwnsPause(_pause) && !_world.Busy,"发布复核后世界变化");
                _current=_candidate;
                ConfirmedVersion=_edit.Version;
                _candidate=null;
                _backup=null;
                _pendingFrame=_staged=false;
                Phase=EmberMakingPhase.Editing;
                Canvas.RefreshDisplay(true);
                Canvas.Prune();
                Canvas.Workspace.Signal(Canvas,EmberWorkspaceEvent.Confirmed,"Verify");
                Canvas.Repaint();
            }
            if (now>=_nextCheck)
            {
                _nextCheck=now+.5;
                Check(periodic:true);
            }
            if (Phase==EmberMakingPhase.Editing)
            {
                Require(_world.OwnsPause(_pause),"已失去暂停");
                if (_panel!=null && (!FocusedPanel || _world.Busy || EditorApplication.isPaused)) ReleasePanel(_panel);
                if (!_world.Busy && !EditorApplication.isPaused) Canvas.ValidateTemporary();
            }
            if (!IsAttached) BindGame(false);
            Canvas.RefreshDisplay();
            _view?.Tick();
            if (!IsAttached) PollDoor();
        }

        internal void SelectGame(EditorWindow target)
        {
            Require(!IsAttached && !_disposed && this==EmberLevelTrialSession.Making && _view==null && target &&
                EmberMakingView.Games().Any(w=>ReferenceEquals(w,target)),"原生 Game 或制作会话已变化");
            _gameTarget=target; // 下次 Tick 在主机上下文中复核授权后挂接。
            _focusOnBind=Phase==EmberMakingPhase.Running;
        }

        // 失去原目标时只允许原实例恢复或用户显式改选。身份、世界和暂停仍由 Tick 持续复核。
        private void BindGame(bool initial)
        {
            if (_view?.Bound==true) return;
            if (_view!=null)
            {
                _view.Dispose();
                ReleasePanel(_panel);
                _view=null;
                GameBinding=EmberWorkspace.NextBinding();
                Canvas.DetachInput();
                _world.ClearInput();
            }
            var game=EmberMakingView.ResolveGame(EmberMakingView.Games(),_gameTarget,EditorWindow.focusedWindow);
            if (game)
            {
                if (!initial) Check();
                _gameTarget=game;
                _view=new EmberMakingView(this,game,initial || _focusOnBind);
                GameBinding=EmberWorkspace.NextBinding();
                _focusOnBind=false;
            }
        }

        private void Stage(Document after,Impact impact)
        {
            Require(Editable() && PanelWrite,"请聚焦当前面板并等待世界空闲和暂停");
            _busy=true;
            _candidate=after.CloneSnapshot();
            Check();
            EmberRoomGeometry.RequireSameGeometry(_current,after);
            Require(Codec.Equal(_current.properties,after.properties) && Codec.Equal(_current.layers,after.layers) &&
                impact.applyBlocks.Length==0 && impact.affectedRooms.All(k=>Codec.Equal(k,_key)),
                "制作中不可修改房间、连接、图层定义或跨房内容");
            foreach (var p in _current.parts.Concat(after.parts).Where(p=>impact.members.Contains(p.id)))
                Require(_world.Supports(Codec.Copy(p)),"未登记运行时变更 "+p.id);
            new EmberObjectContext(_source,_key,_edit.Slot).Check(_current,after,impact,true);
            if (!IsAttached) ValidatePoint(after);
            _world.Validate(after.CloneSnapshot(),Codec.Copy(impact),Start);
            Require(Paused() && PanelWrite,"制作资格已失效");
            _backup=_edit.CaptureMaking();
            _staged=true;
            _world.Stage(after,impact);
            Require(Paused() && PanelWrite,"制作暂停失效");
        }

        private void Publish()
        {
            Check(false);
            Require(Paused() && PanelWrite,"发布前世界或焦点变化");
            _world.Publish();
            _world.Verify(_candidate.CloneSnapshot());
            Check(false);
            Require(Paused() && PanelWrite && !EditorApplication.isPaused,"发布后暂停或焦点丢失");
            _frame=Time.frameCount;
            Phase=EmberMakingPhase.Publishing;
        }

        private void Committed()
        {
            if (!_staged) return;
            _pendingFrame=true;
            _busy=false;
            _stamp=_edit.MakingStamp();
            Canvas.Workspace?.Signal(Canvas,EmberWorkspaceEvent.Publishing,"Publish");
        }

        private void Rollback()
        {
            FailedChange=_candidate;
            try
            {
                if (_staged)
                {
                    _world.Rollback();
                    _world.Verify(_current.CloneSnapshot());
                }
                Phase=EmberMakingPhase.Editing;
                Canvas.RefreshDisplay(true);
            }
            catch (Exception error)
            {
                Phase=EmberMakingPhase.Faulted;
                Canvas.Status="恢复副本失败 "+error.Message;
                throw;
            }
            finally
            {
                _busy=_staged=false;
                _candidate=null;
                Canvas.Workspace?.Signal(Canvas,EmberWorkspaceEvent.Failed,"Publish",
                    Phase==EmberMakingPhase.Faulted?Canvas.Status:"增量变更失败，保留已确认版本");
            }
        }

        private void Freeze()
        {
            _view?.ResetPointer();
            _world.ClearInput();
            _pause=_world.Pause();
            Require(Paused(),"未取得独占暂停");
            _position=_world.Camera.transform.position;
            _size=_world.Camera.orthographicSize;
            _edit.AttachTrial(Editable,new Replica {owner=this});
            Phase=EmberMakingPhase.Editing;
        }

        private void Thaw(bool reset)
        {
            Canvas.Blur();
            Canvas.Cancel();
            _edit.AttachTrial(null,null);
            if (!reset && !Independent)
            {
                _world.Camera.transform.position=_position;
                _world.Camera.orthographicSize=_size;
            }
            _world.ClearInput();
            Require(Paused(),"恢复前暂停已失效");
            _pause.Dispose();
            _pause=null;
            Canvas.Status=reset?"已回到试跳点":"已继续";
            Phase=EmberMakingPhase.Running;
            Canvas.RefreshDisplay(true);
            _view?.FocusPlayer();
            Canvas.Repaint();
        }

        private void Transition(bool retry)
        {
            using var host=Host();
            Require(!_busy && !_disposed && _game?.Suspended!=true && !EditorApplication.isPaused && !_pendingFrame &&
                _edit.Version==ConfirmedVersion && (Phase==EmberMakingPhase.Running || Editable()) &&
                !_world.Busy && !Canvas.IsInteracting && (!Independent || GameBound),
                "请先选择 Game，结束手势并等待世界空闲");
            Require(!retry || !IsAttached,"由游戏负责重生与读档");
            bool transitioning=false;
            string failure=null;
            var action=retry?EmberWorkspaceAction.Retry:Phase==EmberMakingPhase.Running?
                EmberWorkspaceAction.Pause:EmberWorkspaceAction.Continue;
            _busy=true;
            try
            {
                Check();
                if (!IsAttached) ValidatePoint(_current);
                bool running=Phase==EmberMakingPhase.Running;
                transitioning=true;
                if (running) Freeze();
                Require(Paused(),"暂停已失效");
                if (running && !retry)
                {
                    var scope=_edit.CurrentScope;
                    if (!Independent || !Canvas.Extensions.Any(x=>x.id==scope.tool && x.pointer!=null)) scope.tool="";
                    _edit.SetScope(scope);
                    if (!Independent && _view!=null) _view.Fit=true;
                    Canvas.Status="可调整对象 · 点击继续恢复试玩";
                    Canvas.Repaint();
                    return;
                }
                if (retry)
                {
                    Phase=EmberMakingPhase.Retrying;
                    Canvas.Cancel();
                    Require(Paused(),"复位前暂停已失效");
                    ResetPaused(_world,_pause,_current.CloneSnapshot(),Start);
                }
                _world.Verify(_current.CloneSnapshot());
                Check();
                Require(_world.OwnsPause(_pause) && !_world.Busy,"暂停或复位已失效");
                ReleasePanel(_panel);
                Thaw(retry);
            }
            catch (Exception error)
            {
                failure=error.Message;
                if (transitioning && (Phase!=EmberMakingPhase.Running || _pause!=null))
                {
                    Phase=EmberMakingPhase.Faulted;
                    Canvas.Status="暂停或复位中断，停止制作并恢复原现场。"+error.Message;
                }
                else Canvas.Status="未取得制作权限。"+error.Message;
                Canvas.Workspace?.Signal(Canvas,EmberWorkspaceEvent.Failed,"Transition",error.Message);
                throw;
            }
            finally
            {
                _busy=false;
                Canvas.Workspace?.Signal(Canvas,EmberWorkspaceEvent.Command,"Transition",
                    failure,action);
            }
        }

        internal void Dispose()
        {
            if (_disposed) return;
            using var host=Host();
            _disposed=true;
            Phase=EmberMakingPhase.Returning;
            if (_pendingFrame) Canvas?.Workspace?.Signal(Canvas,EmberWorkspaceEvent.Failed,"Verify","复核中断，回滚候选稿");
            Canvas?.Workspace?.Signal(Canvas,EmberWorkspaceEvent.Stopped,"Dispose");
            AssemblyReloadEvents.beforeAssemblyReload-=OnReload;
            void Safe(Action release)
            {
                try { release(); }
                catch (Exception e) { EmberLevelTrialSession.ReportFailure(RequestId,EmberLevelTrialSession.LastError+" 制作清理 "+e.Message); }
            }
            // Stop、撤权、换房、域重载和后验异常全部经过此处，先反向恢复，再交还暂停与世界。
            if (_pendingFrame)
            {
                _pendingFrame=false;
                FailedChange=_candidate;
                Safe(()=>_edit.RestoreMaking(_backup));
                Safe(()=>_world.Rollback());
                Safe(()=>_world.Verify(_current.CloneSnapshot()));
            }
            if (_transfer) Safe(()=>_transfer.Return(Canvas,_edit));
            if (Canvas==null)
            {
                if (_begun) Safe(()=>_source.EndMaking(RequestId));
                if (!IsAttached) Safe(()=>_store?.Dispose());
                return;
            }
            if (IsAttached && Canvas.Making==this) Safe(()=>Canvas.Workspace.RecordGameDraft(Canvas));
            Safe(()=>_edit.AttachTrial(null,null));
            Safe(()=>_view?.Dispose());
            Safe(Canvas.Suspend);
            if (Canvas.Making==this) Safe(()=>_world.Display(new Scope(),false));
            Safe(()=>_world?.ClearInput());
            Safe(()=>_pause?.Dispose());
            if (!IsAttached) Safe(()=>_world?.Dispose());
            if (_begun) Safe(()=>_source.EndMaking(RequestId));
            if (!IsAttached) Safe(()=>_store?.Dispose());
            Canvas.Making=null;
            Canvas.Page=_page;
            Canvas.RestoreTool(_mode);
            Canvas.Left=_left;
            Canvas.Right=_right;
            Safe(()=>_edit.SetScope(_original));
            Safe(()=>Canvas.EndDisplay(_transfer?_transfer.Current.white:_originalWhite));
            if (!EmberLevelEditSession.Playing) Safe(()=>Canvas.RefreshDisplay(true));
            Canvas.Status="已返回 · v"+_edit.Version+" · 请审阅应用差异";
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public void ToggleEdit() => Transition(false);
        public void Retry() => Transition(true);
        #endregion
    }
}

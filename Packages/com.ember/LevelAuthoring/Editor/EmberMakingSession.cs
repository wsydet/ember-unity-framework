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
        private readonly EmberMakingStart _start;
        private readonly RoomKey _key;
        private readonly string _sourceStamp, _scope, _trialScope;
        private readonly Scope _original;
        private readonly string _page;
        private readonly EmberCanvasMode _mode;
        private readonly Func<EmberLevelDescriptor,string> _graph;
        private readonly bool _left,_right;
        private EmberLevelTrialRequest _request;
        private string _signature,_stamp,_storage;
        private IEmberMakingStore _store;
        private IEmberMakingWorld _world;
        private EmberMakingView _view;
        private IDisposable _pause;
        private Document _current,_candidate;
        private EmberLevelEditSession.Checkpoint _backup;
        private bool _pendingFrame;
        internal EmberLevelEditSession.HostScope Host() => new(_edit);
        private bool _leaving,_entered,_begun,_busy,_staged,_disposed;
        private readonly EnterPlayModeOptions _options=EditorSettings.enterPlayModeOptions;
        private int _frame;
        private double _deadline,_nextCheck;
        private Vector3 _position;
        private float _size;
        internal EmberLevelDescriptor Level { get; }
        internal EmberRoomCanvas Canvas { get; private set; }
        internal IEmberMakingWorld World => _world;
        internal EmberMakingView View => _view;
        public EmberMakingStart Start => Codec.Copy(_start);
        public EmberMakingPhase Phase { get; private set; }
        public string RequestId => _request?.requestId;
        public Document FailedChange { get; private set; }
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        internal EmberMakingSession(EmberRoomCanvas canvas,Vector2 feet)
        {
            EmberExtensionProject.Require(EmberExtensionProject.LevelTrial,true);
            _trialScope=EmberExtensionProject.CaptureScope(EmberExtensionProject.LevelTrial);
            _scope=EmberExtensionProject.CaptureScope(EmberExtensionProject.LevelAuthoring);
            Canvas=canvas;
            _edit=canvas.Edit;
            _key=_edit.Key;
            _source=canvas.Source as IEmberMakingSource ?? throw new InvalidOperationException("未登记制作，使用完整重开");
            Require(canvas.Workbench && !canvas.PickStart && !canvas.IsInteracting && canvas.Page=="","请先结束预览并返回房间");
            ResolveSlot(_source,_key,_edit.Slot);
            if (!_source.Discover().Any()) throw new InvalidOperationException("请选择当前模式的制作宿主");
            Level=_source.Discover().Single(l=>l.id==_key.levelId && l.adapterId==_key.adapterId);
            _current=_edit.Snapshot();
            _stamp=_edit.MakingStamp();
            _sourceStamp=_edit.MakingSource();
            _start=Codec.Copy(_source.ResolveStart(_edit.Key,_edit.Slot,_current.Copy(),feet));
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

        private void ValidatePoint(Document doc)
        {
            Require(doc.parts.Any(x=>x.id==_start.support) && doc.size.x>_start.feet.x && doc.size.y>_start.feet.y &&
                _start.feet.x>=0 && _start.feet.y>=0 && _source.Frame(_edit.Key,doc.Copy()).issues.Length==0 &&
                Codec.Equal(_start,_source.ResolveStart(_edit.Key,_edit.Slot,doc.Copy(),_start.feet)),
                "试跳支撑、净空、能力或房间已变化，请重新选择");
        }

        internal bool Owns(EmberLevelTrialRequest request) =>
            !_disposed && ReferenceEquals(EmberLevelTrialSession.Making,this) && _request!=null &&
            ReferenceEquals(EmberLevelAdapters.Get(_key.adapterId),_source) &&
            Codec.Equal(_request,request) && Codec.Equal(_request,EmberLevelTrialSession.Request) &&
            (!EditorApplication.isPlaying || _entered && _leaving);

        private void Check(bool disk=true)
        {
            Require(Owns(_request) && EditorSettings.enterPlayModeOptionsEnabled==_enabled && EditorSettings.enterPlayModeOptions==_options &&
                !EditorApplication.isCompiling && !EditorApplication.isUpdating &&
                !EditorUtility.scriptCompilationFailed && Canvas.Alive && Canvas.Edit==_edit &&
                _store?.RequestId==RequestId && _store.IsIsolated && _storage==_store.Identity &&
                !string.IsNullOrWhiteSpace(_storage) &&
                EmberExtensionProject.AllowsScope(EmberExtensionProject.LevelAuthoring,_scope) &&
                EmberExtensionProject.AllowsScope(EmberExtensionProject.LevelTrial,_trialScope),"制作授权、编辑器或存储已失效");
            Require(!disk || _stamp==_edit.MakingStamp(),"本次草稿版本已变化");
            ResolveSlot(_source,_key,_edit.Slot);
            Require(_sourceStamp==_edit.MakingSource(),
                "房间目录或来源变化");
            var level=_source.Discover().Single(l=>l.id==_key.levelId && l.adapterId==_key.adapterId);
            Require(level.configuration && level.configuration==Level.configuration && !EditorUtility.IsDirty(level.configuration) &&
                !_source.Validate(level,Codec.Copy(_request)).Any(d=>d.Severity==EmberLevelSeverity.Error),"启动配置不再可用");
            var signature=EmberTrialSceneAccess.Capture(_request,_graph==null?"":_graph(level),
                (r,p)=>_source.Authorize(r,p,_edit.Key,_edit.Slot,Start,_store),this);
            _signature??=signature;
            Require(_signature==signature && _store.IsIsolated && _store.Identity==_storage && Owns(_request),
                "场景、依赖或权限变化");
            if (_world!=null) Require(Live(),"实际房间或运行副本已失效");
        }

        private bool Live() => _world!=null && _world.Camera && _world.Camera.isActiveAndEnabled &&
            ReferenceEquals(_store,_world.Store) && _store.IsIsolated && _store.Identity==_storage &&
            _world.Current(RequestId,_edit.Key);
        private bool Editable() => _edit.HasHost && Phase==EmberMakingPhase.Editing && !_busy && _pause!=null &&
            _world.OwnsPause(_pause) && !_world.Busy && Live() && Owns(_request);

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
            using var host=Host();
            if (_disposed) return;
            Require(!_busy,"制作事务未正常结束");
            if (Phase==EmberMakingPhase.Faulted) throw new InvalidOperationException(Canvas.Status);
            double now=EditorApplication.timeSinceStartup; // 加载期限用编辑器真实时间，独立于游戏暂停。
            if (Phase==EmberMakingPhase.Preparing)
            {
                Require(now<_deadline && EditorApplication.isPlayingOrWillChangePlaymode,"制作启动已取消或超时");
                if (!_entered || !_source.Ready(RequestId)) return;
                Require(Canvas.Workbench,"需要实际工作台");
                Check();
                ValidatePoint(_current);
                _world=_source.Acquire(Codec.Copy(_request),_edit.Key,_current.Copy(),Start,Canvas.Display);
                Require(Live(),"未获得当前房间");
                _world.Verify(_current.Copy());
                Check();
                Canvas.Making=this;
                DrawRunning();
                Canvas.StartPoint=_start.feet;
                Canvas.Status="点击编辑暂停试玩 · 重试回到试跳点";
                Canvas.Left=Canvas.Right=false;
                _view=new EmberMakingView(this);
                Phase=EmberMakingPhase.Running;
                return;
            }
            Require(Live(),"制作世界或隔离已丢失");
            if (_pendingFrame && Time.frameCount!=_frame)
            {
                Check();
                Require(_world.OwnsPause(_pause) && !_world.Busy,"发布期间丢失暂停或世界忙碌");
                _world.Verify(_candidate.Copy());
                Require(Live() && _world.OwnsPause(_pause) && !_world.Busy,"发布复核后世界变化");
                _current=_candidate;
                _candidate=null;
                _backup=null;
                _pendingFrame=_staged=false;
                Phase=EmberMakingPhase.Editing;
                Canvas.Prune();
            }
            if (now>=_nextCheck)
            {
                _nextCheck=now+.5;
                Check();
            }
            if (Phase==EmberMakingPhase.Editing)
            {
                Require(_world.OwnsPause(_pause),"已失去暂停");
                if (!_world.Busy) Canvas.ValidateTemporary();
            }
            _view.Tick();
        }

        private void Stage(Document after,Impact impact)
        {
            Require(Editable(),"请等待世界空闲并暂停");
            _busy=true;
            _candidate=after.Copy();
            Check();
            EmberRoomGeometry.RequireSameGeometry(_current,after);
            Require(Codec.Equal(_current.properties,after.properties) && Codec.Equal(_current.layers,after.layers) &&
                impact.applyBlocks.Length==0 && impact.affectedRooms.All(k=>Codec.Equal(k,_key)),
                "制作中不可修改房间、连接、图层定义或跨房内容");
            foreach (var p in _current.parts.Concat(after.parts).Where(p=>impact.members.Contains(p.id)))
                Require(_world.Supports(Codec.Copy(p)),"未登记运行时变更 "+p.id);
            new EmberObjectContext(_source,_key,_edit.Slot).Check(_current,after,impact,true);
            ValidatePoint(after);
            _world.Validate(after.Copy(),Codec.Copy(impact),Start);
            _backup=_edit.CaptureMaking();
            _staged=true;
            _world.Stage(after,impact);
            Require(_world.OwnsPause(_pause) && !_world.Busy && Live() && Owns(_request),"制作暂停失效");
        }

        private void Publish()
        {
            Check(false);
            Require(_world.OwnsPause(_pause) && !_world.Busy,"发布前世界忙碌");
            _world.Publish();
            _world.Verify(_candidate.Copy());
            Check(false);
            Require(_world.OwnsPause(_pause) && !_world.Busy,"发布后暂停丢失");
            _frame=Time.frameCount;
            Phase=EmberMakingPhase.Publishing;
        }

        private void Committed()
        {
            if (!_staged) return;
            _pendingFrame=true;
            _busy=false;
            _stamp=_edit.MakingStamp();
        }

        private void Rollback()
        {
            FailedChange=_candidate;
            try
            {
                if (_staged)
                {
                    _world.Rollback();
                    _world.Verify(_current.Copy());
                }
                Phase=EmberMakingPhase.Editing;
            }
            catch (Exception error)
            {
                Phase=EmberMakingPhase.Faulted;
                Canvas.Status="恢复副本失败 "+error.Message;
                throw;
            }
            finally { _busy=_staged=false; _candidate=null; }
        }

        private void Freeze()
        {
            _pause=_world.Pause();
            Require(_pause!=null && _world.OwnsPause(_pause),"未取得独占暂停");
            _world.ClearInput();
            _position=_world.Camera.transform.position;
            _size=_world.Camera.orthographicSize;
            _edit.AttachTrial(Editable,new Replica {owner=this});
            Phase=EmberMakingPhase.Editing;
        }

        private void DrawRunning()
        {
            Canvas.Display.SetWhite(Canvas.White);
            _world.Display(new Scope(),Canvas.White);
        }

        private void Thaw(bool reset)
        {
            Canvas.Blur();
            Canvas.Cancel();
            _edit.AttachTrial(null,null);
            DrawRunning();
            if (!reset)
            {
                _world.Camera.transform.position=_position;
                _world.Camera.orthographicSize=_size;
            }
            _world.ClearInput();
            _pause.Dispose();
            _pause=null;
            Canvas.Status=reset?"已回到试跳点":"已继续";
            Phase=EmberMakingPhase.Running;
        }

        private void Transition(bool retry)
        {
            Require(!_busy && !_disposed && (Phase==EmberMakingPhase.Running || Editable()) &&
                !_world.Busy && !Canvas.IsInteracting,"请先结束手势并等待世界空闲");
            using var host=Host();
            bool transitioning=false;
            _busy=true;
            try
            {
                Check();
                ValidatePoint(_current);
                bool running=Phase==EmberMakingPhase.Running;
                transitioning=true;
                if (running) Freeze();
                if (running && !retry)
                {
                    var scope=_edit.CurrentScope;
                    scope.tool="";
                    _edit.SetScope(scope);
                    Canvas.Display.SetWhite(Canvas.White);
                    _view.Fit=true;
                    Canvas.Status="可调整对象 · 点击继续恢复试玩";
                    return;
                }
                if (retry)
                {
                    Phase=EmberMakingPhase.Retrying;
                    Canvas.Cancel();
                    _world.Reset(_current.Copy(),Start);
                }
                _world.Verify(_current.Copy());
                Check();
                Require(_world.OwnsPause(_pause) && !_world.Busy,"暂停或复位已失效");
                Thaw(retry);
            }
            catch (Exception error)
            {
                if (transitioning)
                {
                    Phase=EmberMakingPhase.Faulted;
                    Canvas.Status="暂停或复位中断，停止制作并恢复原现场。"+error.Message;
                }
                throw;
            }
            finally { _busy=false; }
        }

        internal void Dispose()
        {
            if (_disposed) return;
            using var host=Host();
            _disposed=true;
            Phase=EmberMakingPhase.Returning;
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
                Safe(()=>_world.Verify(_current.Copy()));
            }
            if (_transfer) Safe(()=>_transfer.Return(Canvas,_edit));
            if (Canvas==null)
            {
                if (_begun) Safe(()=>_source.EndMaking(RequestId));
                Safe(()=>_store?.Dispose());
                return;
            }
            Safe(()=>_edit.AttachTrial(null,null));
            Safe(()=>_view?.Dispose());
            Safe(Canvas.Suspend);
            Safe(()=>_world?.ClearInput());
            Safe(()=>_pause?.Dispose());
            Safe(()=>_world?.Dispose());
            if (_begun) Safe(()=>_source.EndMaking(RequestId));
            Safe(()=>_store?.Dispose());
            Canvas.Making=null;
            Canvas.Page=_page;
            Canvas.RestoreTool(_mode);
            Canvas.Left=_left;
            Canvas.Right=_right;
            Safe(()=>_edit.SetScope(_original));
            Safe(()=>Canvas.Display.SetWhite(Canvas.White));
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

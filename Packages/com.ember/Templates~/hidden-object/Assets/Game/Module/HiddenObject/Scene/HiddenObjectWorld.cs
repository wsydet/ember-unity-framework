using System;
using Cysharp.Threading.Tasks;
using Ember.Basic;
using Ember.Camera;
using Ember.Core;
using Game.Input;
using Game.SceneFlow;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Game.HiddenObject
{




    public sealed partial class HiddenObjectWorld : MonoBehaviour
    {
        #region 内部参数
        private HiddenObjectWorldItem[] _items;
        private CinemachineCamera _camera;
        private EmberCameraRegistration _registration;
        private Camera _output;
        private IDisposable _allow;
        private IDisposable _deny;
        private GameInputChannel _channel;
        private bool _started;
        private bool _released;
        private bool _presentationReady;
        private int _presentationFrame = -1;
        private double _sample;
        private int _width, _height;
        private int _highlight = -1;
        private float _hintElapsed;
        private Vector2 _hintFrom, _hintTo;
        private bool _hintMoving;
        private HiddenObjectInputSurface _inputSurface;
        private static readonly Unity.Profiling.ProfilerMarker HIT=new("HiddenObject.Effects.Hit");
        private static readonly Unity.Profiling.ProfilerMarker EFFECTS_WORLD=new("HiddenObject.Effects.World");
        private double _effectSample,_terminalSample,_hintSuppressUntil;
        private Vector2 _effectCenter;
        private bool _effectSuspended,_terminal,_terminalFinished;
        private int _capture=-1,_lastFeedback=-1;
        private long _gestureSerial;
        private UniTaskCompletionSource _terminalSignal=new();
        public bool IsReleased => _released;
        public UniTask WhenTerminalFeedbackFinished => _terminalSignal.Task;
        public int CapturedInstance => _capture;
        public long GestureSerial => _gestureSerial;
        public int ActiveEffectDrivers => _items==null?0:System.Linq.Enumerable.Count(_items,i=>i.Presentation!=null&&!i.Presentation.Player.Sleeping);
        private Rect _originalRect;
        private Rect _viewport;
        private Vector2 _cameraOffset;
        private Color _originalBackground;
        private CameraClearFlags _originalClear;
        private readonly Collider2D[] _hits = new Collider2D[512];
        private readonly HiddenObjectPointer _pointer = new();
        public static HiddenObjectWorld Current { get; private set; }
        public HiddenObjectSession Session { get; private set; }
        public HiddenObjectEntryPresentation EntryPresentation {get;private set;}
        public double InstantiateMilliseconds { get; private set; }
        public float Center => _pointer.Center;
        public Vector2 CenterWorld=>_pointer.CenterWorld;
        public Vector2 VelocityWorld=>_pointer.VelocityWorld;
        public HiddenObjectScrollFrame ActualScrollFrame {get;private set;}
        public Vector2 VisibleWorldSize=>ActualScrollFrame.VisibleWorldSize;
        public Rect CenterBounds=>ActualScrollFrame.CenterBounds;
        public HiddenObjectViewportSpec ActualViewportSpec {get;private set;}
        public HiddenObjectContinuityReport ActualContinuity {get;private set;}
        public string EntryId { get; private set; }
        public int FirstPlayableFrame { get; private set; } = -1;
        public double RemainingAtStart { get; private set; }
        public double ActiveAtStart { get; private set; }
        public bool CanInput => _started && !_released && WindowInputReady && HiddenObjectModule.Instance.IsCurrent(Session) && Session.CanInteract && _channel!=null && _channel.IsAvailable;
        public event Action Dragged;
        public event Action HintUsed;
        #endregion
        // --------------------------------------------------------
        #region 生命周期
        private void Update()
        {
            if(!_started||_released)return;
            PollWindow();
            if(TryBeginPlay()){ResetEffectSample();return;}
            SampleClock();
            if(_terminal){AdvanceTerminal();return;}
            if(!CanInput||!_presentationReady){CancelGesture();SuspendEffects();return;}
            ResumeEffects();float dt=Time.unscaledDeltaTime;bool hint=_hintMoving;
            if(_hintMoving)
            {
                _hintElapsed+=dt;float t=Mathf.Clamp01(_hintElapsed/(Session.Plan.LayoutMode==HiddenObjectLayoutMode.AdaptiveLegacy?.8f:.35f));t=1-Mathf.Pow(1-t,3);_pointer.SetCenter(Vector2.Lerp(_hintFrom,_hintTo,t));
                _hintSuppressUntil=Time.realtimeSinceStartupAsDouble+.12;if(_hintElapsed>=(Session.Plan.LayoutMode==HiddenObjectLayoutMode.AdaptiveLegacy?.8f:.35f))_hintMoving=false;
            }
            else _pointer.Tick(dt,Session.Plan.Damping);
            ApplyCamera();AdvanceEffects(hint);
        }
        private void OnApplicationFocus(bool focus) { if (!focus) LoseFocus(); else if (_started) Session?.SetPause(HiddenObjectPause.Focus, false); }
        private void OnApplicationPause(bool paused) { if (paused) LoseFocus(); else if (_started) Session?.SetPause(HiddenObjectPause.Focus, false); }
        private void OnDisable(){if(_started&&!_released)Release();}
        private void OnDestroy() => Release();
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private void LoseFocus()
        {
            if (!_started || _released) return;
            if(Session.Outcome!=HiddenObjectOutcome.Running){FinishTerminalFeedback();return;}
            SampleClock(); CancelGesture();SuspendEffects(); Session.SetPause(HiddenObjectPause.Focus | HiddenObjectPause.ResumeConfirmation, true);
            EmberDebug.LogState("Game.HiddenObject", "focus lost level=" + Session.Plan.LevelId + " remainingSeconds=" + Session.RemainingSeconds.ToString("F2"));
        }
        private void Availability(GameInputChannel channel) { if (!channel.IsAvailable){CancelGesture();if(Session.Outcome==HiddenObjectOutcome.Running)SuspendEffects();} }
        private bool TryBeginPlay()
        {
            if (Session.HasStarted || !WindowInputReady || !_presentationReady || Time.frameCount <= _presentationFrame ||
                _inputSurface == null || !_inputSurface.IsReadyForPlay() || !_channel.IsAvailable ||
                Session.PauseReasons != HiddenObjectPause.None || GameLauncher.Instance.Fsm.IsTransitioning ||
                !GameLauncher.Instance.Fsm.Is<GameplayState>()) return false;
            foreach (var device in InputSystem.devices)
            {
                if (device is Mouse mouse && (mouse.leftButton.isPressed || mouse.rightButton.isPressed || mouse.middleButton.isPressed)) return false;
                if (device is Pen pen && pen.tip.isPressed) return false;
                if (device is Touchscreen touch)
                    foreach (var contact in touch.touches) if (contact.press.isPressed) return false;
            }
            _sample = Time.realtimeSinceStartupAsDouble;
            if((ActualCameraCenter()-_pointer.CenterWorld).sqrMagnitude>1e-8f)return false;
            if (!Session.BeginPlay()) return false;
            FirstPlayableFrame = Time.frameCount; RemainingAtStart = Session.RemainingSeconds; ActiveAtStart = Session.ActiveElapsedSeconds;
            EmberDebug.LogState("Game.HiddenObject", "playable request=" + EntryId + " frame=" + FirstPlayableFrame +
                " remainingSeconds=" + RemainingAtStart.ToString("R") + " activeSeconds=" + ActiveAtStart.ToString("R"));
            return true;
        }
        private void Changed()
        {
            for(int i=0;i<_items.Length;i++)if(!Session.IsAlive(i)&&_items[i].Presentation.Player.Alive)_items[i].Presentation.Hide();
            if(_highlight>=0&&!Session.IsAlive(_highlight)){_items[_highlight].SetHighlight(false);_highlight=-1;}
            if(Session.Outcome is HiddenObjectOutcome.Won or HiddenObjectOutcome.Lost)BeginTerminalFeedback();
            bool paused = Session.PauseReasons != HiddenObjectPause.None || Session.Outcome != HiddenObjectOutcome.Running;
            if (paused && _deny == null) _deny = GameInputModule.Instance.Service.Request(this, 200, new GameInputRule("gameplay", GameInputPermission.Deny));
            else if (!paused) { _deny?.Dispose(); _deny = null; }
            if (paused){CancelGesture();if(!_terminal)SuspendEffects();}
        }
        private void Collected(HiddenObjectCollection result)
        {
            if (!result.Accepted) return;
            _lastFeedback=result.InstanceId;
            if(result.Misclick)_items[result.InstanceId].Presentation.Wrong();else _items[result.InstanceId].Presentation.Correct();
            _capture=-1;
            EmberDebug.LogEvent("Game.HiddenObject", "collect level=" + Session.Plan.LevelId + " generation=" + Session.Generation + " instance=" + result.InstanceId
                + " item=" + Session.Plan.Items[Session.Plan.Spawns[result.InstanceId].ItemIndex].Id + " misclick=" + result.Misclick
                + " advanced=" + result.AdvancedTasks + " completed=" + result.CompletedTasks + " reward=" + result.Reward);
        }
        private void ConfigureViewport()=>RefreshWindow(true);
        private void ApplyCamera() => _camera.transform.position = new Vector3(_pointer.CenterWorld.x + _cameraOffset.x, _pointer.CenterWorld.y + _cameraOffset.y, -10);
        public int HitOverflowCount { get; private set; }
        private int Hit(Vector2 screen)
        {
            using var marker=HIT.Auto();
            if (!_viewport.Contains(screen)) return -1;
            var point = _output.ScreenToWorldPoint(new Vector3(screen.x, screen.y, 10));
            var filter = new ContactFilter2D { useLayerMask = true, layerMask = 1 << gameObject.layer, useTriggers = true };
            int count = Physics2D.OverlapPoint(point, filter, _hits);
            bool full = count == _hits.Length;
            if (full) HitOverflowCount++;
            int visible = -1, assist = -1;
            // A full buffer can omit the winner. Reclassify every owned item in that case.
            for (int i = 0; i < (full ? _items.Length : count); i++)
            {
                var item = full ? _items[i] : _hits[i].GetComponent<HiddenObjectWorldItem>();
                if (item == null || !item.isActiveAndEnabled || item.gameObject.layer != gameObject.layer ||
                    item.Collider == null || !item.Collider.enabled || (!full && item.Collider != _hits[i]) ||
                    item.Visual == null || !item.Visual.enabled || !item.Visual.gameObject.activeInHierarchy ||
                    item.Presentation == null || item.Presentation.Player.Hidden || !item.Presentation.Player.Alive) continue;
                int id = item.InstanceId;
                if (id < 0 || id >= _items.Length || !ReferenceEquals(_items[id], item) || !Session.IsAlive(id)) continue;
                switch (item.Classify(point))
                {
                    case HiddenObjectHitKind.Visible: visible = Mathf.Max(visible, id); break;
                    case HiddenObjectHitKind.Assist: assist = Mathf.Max(assist, id); break;
                }
            }
            return visible >= 0 ? visible : assist;
        }
        private Vector2 ActualCameraCenter()=>_output==null?_pointer.CenterWorld:(Vector2)_output.transform.position-_cameraOffset;
        private void ResetEffectSample(){_effectSample=Time.realtimeSinceStartupAsDouble;_effectCenter=ActualCameraCenter();}
        private void SuspendEffects()
        {if(_effectSuspended||_items==null)return;_effectSuspended=true;foreach(var item in _items)item.Presentation?.Suspend();ResetEffectSample();}
        private void ResumeEffects()
        {if(!_effectSuspended)return;_effectSuspended=false;foreach(var item in _items)item.Presentation?.Resume();ResetEffectSample();}
        private void AdvanceEffects(bool hint)
        {
            using var marker=EFFECTS_WORLD.Auto();
            double now=Time.realtimeSinceStartupAsDouble;float dt=(float)Math.Max(0,now-_effectSample);var center=ActualCameraCenter();var displacement=center-_effectCenter;_effectSample=now;_effectCenter=center;
            if(_items==null||!Session.HasStarted||_effectSuspended||_terminal)return;
            var velocity=dt>1e-5f&&!hint&&now>=_hintSuppressUntil?displacement/dt:Vector2.zero;
                var normalized=Session.Plan.LayoutMode==HiddenObjectLayoutMode.AdaptiveLegacy?Vector2.ClampMagnitude(velocity/40,1):ActualScrollFrame.NormalizeEffectVelocity(velocity);
            foreach(var item in _items)item.Presentation.Step(Mathf.Min(dt,.05f),velocity,normalized);
        }
        private void BeginTerminalFeedback()
        {
            if(_terminal)return;_terminal=true;_terminalSample=Time.realtimeSinceStartupAsDouble;_effectSample=_terminalSample;CancelCapture();
            bool feedback=false;for(int i=0;i<_items.Length;i++)
            {
                var p=_items[i].Presentation;bool keep=i==_lastFeedback&&p.Player.Phase is HiddenObjectEffectPhase.CorrectTail or HiddenObjectEffectPhase.Wrong;
                p.Terminal(keep);feedback|=keep&&!p.Player.Sleeping;
            }
            if(!feedback)FinishTerminalFeedback();
        }
        private void AdvanceTerminal()
        {
            if(_terminalFinished)return;double now=Time.realtimeSinceStartupAsDouble;float dt=Mathf.Min(.05f,(float)Math.Max(0,now-_effectSample));_effectSample=now;bool feedback=false;
            foreach(var item in _items){var p=item.Presentation;p.Step(dt,0);feedback|=p.Player.Phase is HiddenObjectEffectPhase.CorrectTail or HiddenObjectEffectPhase.Wrong;}
            if(!feedback||now-_terminalSample>=.25)FinishTerminalFeedback();
        }
        public void FinishTerminalFeedback()
        {
            if(_terminalFinished)return;_terminalFinished=true;
            if(_items!=null)foreach(var item in _items)item.Presentation?.FinishTerminal();_terminalSignal.TrySetResult();
        }
        private Vector2 Logical(Vector2 position) => position * (720f / Mathf.Max(1, Screen.safeArea.height));
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public void Prepare(HiddenObjectSession session, HiddenObjectWorldItem[] items, CinemachineCamera camera, EmberCameraRegistration registration, double milliseconds, string entryId = "",IHiddenObjectViewportClipAdapter clipAdapter=null,HiddenObjectEntryPresentation presentation=null)
        {
            if (session.HasStarted) throw new InvalidOperationException("正式世界必须接收尚未开始的准备会话");
            Session = session; _items = items; _camera = camera; _registration = registration;
            EntryPresentation=presentation??new HiddenObjectEntryPresentation();
            EntryId = entryId;
            _output = GameLauncher.Instance.MainCamera; InstantiateMilliseconds = milliseconds;
            gameObject.layer = items[0].gameObject.layer;
            _originalRect = _output.rect; _originalBackground = _output.backgroundColor; _originalClear = _output.clearFlags;
            for(int i=0;i<items.Length;i++)items[i].BindPresentation(session.Plan,session.Generation);
            CreateViewportClip(clipAdapter);
            Canvas.willRenderCanvases+=AfterCanvasLayout;
            ResetEffectSample();
        }
        public void StartSession()
        {
            if (_started || _released) throw new InvalidOperationException("世界候选不能重复启动");
            HiddenObjectModule.Instance.Attach(Session);
            Current = this; _channel = GameInputModule.Instance.Service.GetChannel("gameplay");
            _channel.AvailabilityChanged += Availability;
            _allow = GameInputModule.Instance.Service.Request(this, 10, new GameInputRule("gameplay", GameInputPermission.Allow));
            _registration.RegisterCamera(); EmberCameraManager.Instance.Switch(_registration.CameraKey);
            _output.backgroundColor = new Color(.075f, .12f, .19f); _output.clearFlags = CameraClearFlags.SolidColor;
            ConfigureViewport(); _started = true; _sample = Time.realtimeSinceStartupAsDouble;
            Session.Changed += Changed; Session.Collected += Collected; gameObject.SetActive(true); Physics2D.SyncTransforms(); Changed();
            EmberDebug.LogInit("Game.HiddenObject", "session started level=" + Session.Plan.LevelId + " seed=" + Session.Plan.Seed + " instances=" + _items.Length
                + " planMs=" + Session.Plan.GenerationMilliseconds.ToString("F3") + " instantiateMs=" + InstantiateMilliseconds.ToString("F3") + " density=" + Session.Plan.Density.ToString("F3"));
        }
        public void SampleClock()
        {
            if(!_started||_released)return;double now=Time.realtimeSinceStartupAsDouble,dt=now-_sample;_sample=now;
            // Pointer/Hint callbacks can arrive before Update observes a changed camera or route.
            if(!WindowInputReady||_inputSurface==null||!_inputSurface.IsReadyForPlay())
            {Session.SetPause(HiddenObjectPause.Viewport,true);return;}
            Session.Tick(dt);
        }
        public void SetInputSurface(HiddenObjectInputSurface surface)
        {if(surface==null)throw new ArgumentNullException(nameof(surface));_pageWindowLease?.Dispose();_pageWindowLease=BindPlayableWindow(new HiddenObjectRectWindowProvider((RectTransform)surface.transform,"Framework.InputSurface.ScreenRect.v2"),surface);}
        public void BindPageInputSurface(HiddenObjectInputSurface surface)
        {
            if(surface==null)throw new ArgumentNullException(nameof(surface));
            _pageWindowLease?.Dispose();_pageWindowLease=null;
            try
            {
                var presentation=EntryPresentation??new HiddenObjectEntryPresentation();var values=presentation.WindowSettings;
                if(presentation.WindowFactory is IHiddenObjectPageWindowFactory pageFactory)_pageWindowLease=pageFactory.Bind(this,surface);
                else if(presentation.WindowFactory!=null)_pageWindowLease=BindPlayableWindow(presentation.WindowFactory.CreateProvider(),surface);
                else if(values.Source==HiddenObjectWindowSource.InputSurfaceRect)_pageWindowLease=BindPlayableWindow(new HiddenObjectRectWindowProvider((RectTransform)surface.transform,"Framework.InputSurface.ScreenRect.v2"),surface);
                else if(values.Source==HiddenObjectWindowSource.SafeAreaInsets)_pageWindowLease=BindPlayableWindow(values.CreateInsetsProvider(),surface);
                else throw new InvalidOperationException("ViewportWindowInvalid: ExternalProvider入口缺少窗口工厂");
                if(_pageWindowLease==null)throw new InvalidOperationException("ViewportWindowInvalid: 页面工厂未返回lease");
            }
            catch(Exception error){RejectWindow(error.Message);}
        }
        public void SetPresentationReady(bool ready)
        {
            bool changed=ready!=_presentationReady;
            if (ready && changed) _presentationFrame = Time.frameCount;
            _presentationReady = ready;
            if(ready){if(changed)RefreshWindow(true);}
            else {if(changed){CancelWindowValidation();Session?.SetPause(HiddenObjectPause.Viewport,true);_awaitWindowNeutral=true;_viewportClip?.SetWindow(_viewport,false);}CancelGesture();if(_terminal)FinishTerminalFeedback();else SuspendEffects();}
        }
        public void PointerDown(int id,Vector2 position)
        {
            SampleClock();if(!CanInput||!_presentationReady||!_viewport.Contains(position)||!_inputSurface.ReceivesPoint(position)){CancelGesture();return;}ResumeEffects();AdvanceEffects(_hintMoving);_hintMoving=false;
            if(!_pointer.IsDown){_pointer.SetCenter(ActualCameraCenter());ApplyCamera();}
            int hit=Hit(position);bool started=_pointer.Down(id,Logical(position),hit,Time.realtimeSinceStartupAsDouble);
            if(!started){if(_pointer.Blocked)CancelCapture();return;}
            _gestureSerial++;if(hit<0)return;
            var pin=_output.ScreenToWorldPoint(new Vector3(position.x,position.y,10));
            if(_items[hit].Presentation.TryPress(pin,_gestureSerial))_capture=hit;
            else CancelGesture();
        }
        public void PointerMove(int id,Vector2 position)
        {
            SampleClock();if(!CanInput||!_presentationReady||!_viewport.Contains(position)||!_inputSurface.ReceivesPoint(position)){CancelGesture();return;}
            var before=_pointer.CenterWorld;
            _pointer.Move(id,Logical(position),Time.realtimeSinceStartupAsDouble,ActualViewportSpec.VisibleWorldHeight/(_viewport.height*720f/Mathf.Max(1,Screen.safeArea.height)),Session.Plan.Sensitivity);
            if(_pointer.IsDragging||_pointer.Blocked||!_viewport.Contains(position))CancelCapture();
            ApplyCamera();AdvanceEffects(false);if((before-_pointer.CenterWorld).sqrMagnitude>.0009f)Dragged?.Invoke();
        }
        public void PointerUp(int id,Vector2 position)
        {
            SampleClock();if(!CanInput||!_presentationReady||!_viewport.Contains(position)||!_inputSurface.ReceivesPoint(position)){CancelGesture();return;}AdvanceEffects(false);
            int hit=_pointer.Up(id,Logical(position),Hit(position));
            if(hit>=0&&hit==_capture&&Session.IsAlive(hit))
            {
                _items[hit].Presentation.ReleaseForCollection();var result=Session.TryCollect(Session.Generation,hit);
                if(!result.Accepted)CancelCapture();
            }
            else CancelCapture();
        }
        private void CancelCapture(){int id=_capture;_capture=-1;if(id>=0&&_items!=null)_items[id].Presentation?.Cancel();}
        public void CancelGesture(){CancelCapture();_pointer.Cancel();_hintMoving=false;}
        public void Hint()
        {
            SampleClock(); if (!CanInput || !Session.TryHint(Session.Generation,ActualScrollFrame,ActualCameraCenter(),out int target,out var targetCenter)) return;
            CancelCapture();_pointer.Cancel();if(_highlight>=0)_items[_highlight].SetHighlight(false); _highlight = target; _hintMoving = true; _hintElapsed = 0; _hintFrom = ActualCameraCenter();
            _hintTo = targetCenter;
            _items[target].SetHighlight(true);_hintSuppressUntil=Time.realtimeSinceStartupAsDouble+.5;HintUsed?.Invoke();
        }
        public void AddTime() { SampleClock(); if (CanInput) Session.TryAddTime(Session.Generation); }
        public void Clear() { SampleClock(); if (CanInput) Session.TryClear(Session.Generation); }
        public void ConfirmResume()
        { if (!_started || _released) return; CancelGesture(); _sample = Time.realtimeSinceStartupAsDouble; Session.SetPause(HiddenObjectPause.Focus | HiddenObjectPause.ResumeConfirmation, false); }
        public void Release()
        {
            if (_released) return; _released = true; _started = false; CancelGesture();FinishTerminalFeedback();
            if(_items!=null)foreach(var item in _items)if(item!=null){item.SetHighlight(false);item.Presentation?.Dispose();}
            Canvas.willRenderCanvases-=AfterCanvasLayout;ReleaseViewportClip();
            if (_channel != null) _channel.AvailabilityChanged -= Availability;
            _deny?.Dispose(); _allow?.Dispose(); _deny = _allow = null;
            if (Session != null) { Session.Changed -= Changed; Session.Collected -= Collected; HiddenObjectModule.Instance.Detach(Session); Session.Dispose(); }
            if (_registration != null) _registration.UnregisterCamera();
            if (ReferenceEquals(Current, this)) { Current = null; if (_output != null) { _output.rect = _originalRect; _output.backgroundColor = _originalBackground; _output.clearFlags = _originalClear; } }
            Dragged = HintUsed = null;
        }
        #endregion
    }

    /// <summary>正式Play Prefab上的透明输入面，鼠标/触摸由唯一EventSystem统一路由。</summary>

}


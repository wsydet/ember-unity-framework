using System;
using System.Linq;
using System.Reflection;
using Ember.Core.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ember.LevelAuthoring.Editor.Editing
{
    /// <summary>仅在授权制作期间挂到已打开的 Game 视图。所有尺寸为 GUI 点。</summary>
    internal sealed class EmberMakingView : IDisposable
    {
        #region 内部参数
        private readonly EmberMakingSession _session;
        private readonly IMGUIContainer _overlay;
        private readonly EditorWindow _previous;
        private readonly PropertyInfo _target,_content;
        private bool _focused,_disposed;
        private readonly PlayerPointer _pointer=new();
        private readonly EmberLevelWorkbench.Renderer _renderer=new();
        private readonly VisualElement _root;
        internal bool Bound => !_disposed && Window && Window.rootVisualElement==_root && _keys.parent==_root &&
            (_session.Independent || _overlay.parent==_root);
        private int _textControl;
        private readonly EmberDisplayKey _displayKey=new();
        private readonly VisualElement _keys=new() {focusable=true,pickingMode=PickingMode.Ignore};
        internal readonly EditorWindow Window;
        internal float Width => Window.rootVisualElement.contentRect.width;
        internal float Height => Window.rootVisualElement.contentRect.height;
        internal bool Focused => EditorWindow.focusedWindow==Window && (!_session.Independent || EditorApplication.isFocused);
        internal bool Fit;
        private EmberRoomCanvas Canvas => _session.Canvas;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private void ForwardKey(EventBase key,KeyCode code,EventType type,EventModifiers modifiers)
        {
            if (Bound && _session.View==this && _session==EmberLevelTrialSession.Making &&
                Canvas.DisplayInput(_displayKey,code,type,modifiers,Focused,_textControl!=0))
            {
                key.StopImmediatePropagation();
                return;
            }
            var input=new Event {type=type,keyCode=code,modifiers=modifiers};
            Forward(key,input);
        }

        private void Forward(EventBase source,Event input,IMouseEvent mouse=null)
        {
            if (!Bound || _session!=EmberLevelTrialSession.Making) return;
            if (!AcceptsPlayer(Focused,_session.Phase,EditorGUIUtility.editingTextField,
                    !string.IsNullOrEmpty(UnityEngine.Input.compositionString),GUIUtility.hotControl,
                    _session.Independent?input.modifiers:EventModifiers.None) ||
                !_session.CanPlay(this))
            {
                ClearPlayer();
                return;
            }
            _focused=true;
            if (mouse!=null)
            {
                if (!_pointer.Dispatch(_session.World,input,mouse.pressedButtons)) return;
            }
            else _session.World.Run(input);
            if (input.type==EventType.Used) source.StopImmediatePropagation();
        }

        private void ForwardMouse(EventBase source)
        {
            if (source is IMouseEvent mouse) Forward(source,PlayerMouse(mouse),mouse);
        }

        private void CancelPointer(EventBase source)
        {
            if (!Bound || _session!=EmberLevelTrialSession.Making) return;
            if (source is MouseLeaveEvent or PointerLeaveEvent && source.target!=_root) return;
            _pointer.Cancel(_session.World);
        }

        private void ClearPlayer()
        {
            if (!_focused && !_pointer.Held) return;
            _focused=false;
            _pointer.Reset();
            _session.World.ClearInput();
        }

        private void AppFocus(bool focused)
        {
            if (focused || _disposed || _session!=EmberLevelTrialSession.Making) return;
            _displayKey.Reset();
            using var host=_session.Host();
            ClearPlayer();
            if (_session.Independent) _session.BlurPanels();
            else Canvas.DetachInput();
        }

        private void ReleaseKey(KeyUpEvent key)
            => ForwardKey(key,key.keyCode,EventType.KeyUp,key.modifiers);

        private void HandleKey(KeyDownEvent key)
        {
            ForwardKey(key,key.keyCode,EventType.KeyDown,key.modifiers);
            if (!_session.Independent && Bound && Focused && _session==EmberLevelTrialSession.Making &&
                !EditorGUIUtility.editingTextField && string.IsNullOrEmpty(UnityEngine.Input.compositionString) &&
                key.keyCode==KeyCode.Escape && _session.Phase==EmberMakingPhase.Editing && Canvas.IsInteracting)
            {
                using var host=_session.Host();
                Canvas.Cancel();
                key.StopImmediatePropagation();
            }
        }

        private void GUIOverlay()
        {
            if (!Bound || _session!=EmberLevelTrialSession.Making) return;
            using var host=_session.Host();
            using var batch=EmberExtensionProject.BeginCheckBatch();
            try
            {
                var e=Event.current;
                if (_session.Phase==EmberMakingPhase.Editing && !_session.World.Busy)
                {
                    EditorGUI.DrawRect(new Rect(0,0,Width,29),new Color(.08f,.1f,.11f));
                    // GameView 把焦点交还播放器时可能清空 IMGUI 的输入框 ID。
                    if (e.type==EventType.MouseDown || !Focused) _textControl=0;
                    if (_textControl!=0 && GUIUtility.keyboardControl==0)
                    {
                        GUIUtility.keyboardControl=_textControl;
                        EditorGUIUtility.editingTextField=true;
                    }
                    _renderer.DrawWorkbench(Canvas);
                    _textControl=EditorGUIUtility.editingTextField?GUIUtility.keyboardControl:0;
                    return;
                }
                EditorGUI.DrawRect(new Rect(0,0,Width,28),new Color(.08f,.1f,.11f));
                if (_session.Phase==EmberMakingPhase.Running && !_session.World.Busy)
                {
                    if (GUI.Button(new Rect(6,3,68,22),"编辑")) { _session.ToggleEdit(); GUIUtility.ExitGUI(); }
                    if (GUI.Button(new Rect(78,3,68,22),"重试")) { _session.Retry(); GUIUtility.ExitGUI(); }
                    if (!e.isKey && Focused && !EditorGUIUtility.editingTextField && GUIUtility.hotControl==0 &&
                        string.IsNullOrEmpty(UnityEngine.Input.compositionString)) _session.World.Run(e);
                }
                if (GUI.Button(new Rect(150,3,68,22),"结束")) { EmberLevelTrialSession.Stop(); GUIUtility.ExitGUI(); }
                GUI.Label(new Rect(224,3,Width-229,21),_session.Title+" · "+Canvas.Status,EditorStyles.helpBox);
            }
            catch (ExitGUIException) { throw; }
            catch (Exception e)
            {
                Canvas.Status=e.Message;
                if (Event.current.type is EventType.Layout or EventType.Repaint)
                {
                    EmberLevelTrialSession.ReportFailure(_session.RequestId,e.ToString());
                    EditorApplication.delayCall+=()=>EmberLevelTrialSession.Stop(_session.RequestId);
                    GUIUtility.ExitGUI();
                }
            }
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        // 只转交本视图内开始的按下序列。失去捕获时取消，不合成可能触发玩家动作的 MouseUp。
        internal sealed class PlayerPointer
        {
            private int _held;
            internal bool Held => _held!=0;
            internal void Reset() => _held=0;

            internal void Cancel(IEmberMakingWorld world)
            {
                if (!Held) return;
                Reset();
                world.ClearInput();
            }

            internal bool Dispatch(IEmberMakingWorld world,Event input,int pressed)
            {
                int bit=input.button is >=0 and <31 ? 1<<input.button : 0;
                switch (input.type)
                {
                    case EventType.MouseDown:
                        if (bit==0 || (_held&bit)!=0 || (_held&pressed)!=_held) Cancel(world);
                        if (bit==0 || (pressed&~bit)!=_held) return false;
                        _held|=bit;
                        break;
                    case EventType.MouseUp:
                        if ((_held&bit)==0) { Cancel(world); return false; }
                        _held&=~bit;
                        break;
                    case EventType.MouseMove:
                    case EventType.MouseDrag:
                        if (_held!=pressed || input.type==EventType.MouseDrag && !Held)
                        {
                            Cancel(world);
                            return false;
                        }
                        break;
                    case EventType.ScrollWheel: break;
                    default: return false;
                }
                world.Run(input);
                return true;
            }
        }

        internal void ResetPointer() => _pointer.Reset();

        // 部分 UI Toolkit 事件没有底层 IMGUI 事件，仍保留原生窗口坐标与按键状态。
        internal static Event PlayerMouse(IMouseEvent mouse)
        {
            if (mouse is EventBase {imguiEvent:{ } input} && (input.isMouse || input.type==EventType.ScrollWheel))
                return new Event(input);
            var type=mouse switch
            {
                MouseDownEvent => EventType.MouseDown,
                MouseUpEvent => EventType.MouseUp,
                WheelEvent => EventType.ScrollWheel,
                _ => mouse.pressedButtons==0?EventType.MouseMove:EventType.MouseDrag
            };
            return new Event {type=type,button=mouse.button,clickCount=mouse.clickCount,modifiers=mouse.modifiers,
                mousePosition=mouse.mousePosition,delta=mouse is WheelEvent wheel?(Vector2)wheel.delta:mouse.mouseDelta};
        }

        internal static bool AcceptsPlayer(bool focused,EmberMakingPhase phase,bool text,bool composing,
            int hot,EventModifiers modifiers) => focused && phase==EmberMakingPhase.Running && !text && !composing &&
            hot==0 && (modifiers&(EventModifiers.Command|EventModifiers.Control|EventModifiers.Alt))==0;

        internal void FocusPlayer()
        {
            if (!Bound) return;
            _textControl=0;
            FocusPlayer(Window,_keys);
        }

        internal static void FocusPlayer(EditorWindow target,VisualElement keys)
        {
            if (!target || keys.parent!=target.rootVisualElement) return;
            target.Focus();
            keys.Focus();
        }

        internal static EditorWindow[] Games()
        {
            var type=typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
            if (type==null) throw new InvalidOperationException("当前版本没有可用的 GameView");
            return Resources.FindObjectsOfTypeAll(type).Cast<EditorWindow>().Where(w=>w).ToArray();
        }

        internal static EditorWindow ResolveGame(EditorWindow[] games,EditorWindow target,EditorWindow focused)
        {
            // Unity 已销毁对象也会与 null 相等。保留原目标，禁止悄悄改绑到剩余的其他 Game。
            if (!ReferenceEquals(target,null)) return games.FirstOrDefault(w=>w && ReferenceEquals(w,target));
            return games.Length==1?games[0]:games.FirstOrDefault(w=>w==focused);
        }
        internal EmberMakingView(EmberMakingSession session,EditorWindow window,bool focus)
        {
            _session=session;
            _previous=EditorWindow.focusedWindow;
            var type=typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
            Window=window;
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
            _target=type.GetProperty("targetInView",flags);
            _content=type.GetProperty("viewInWindow",flags);
            if (!Window || !session.Independent && (_target==null || _content==null))
                throw new InvalidOperationException("请打开可用的 Game 视图");
            _keys.style.position=Position.Absolute;
            _root=Window.rootVisualElement;
            _root.Add(_keys);
            if (session.Independent)
            {
                _root.RegisterCallback<MouseDownEvent>(ForwardMouse,TrickleDown.TrickleDown);
                _root.RegisterCallback<MouseMoveEvent>(ForwardMouse,TrickleDown.TrickleDown);
                _root.RegisterCallback<MouseUpEvent>(ForwardMouse,TrickleDown.TrickleDown);
                _root.RegisterCallback<WheelEvent>(ForwardMouse,TrickleDown.TrickleDown);
                _root.RegisterCallback<MouseLeaveEvent>(CancelPointer);
                _root.RegisterCallback<PointerLeaveEvent>(CancelPointer);
                _root.RegisterCallback<MouseCaptureOutEvent>(CancelPointer,TrickleDown.TrickleDown);
                _root.RegisterCallback<PointerCaptureOutEvent>(CancelPointer,TrickleDown.TrickleDown);
            }
            else
            {
                _overlay=new IMGUIContainer(GUIOverlay) {name="EmberMaking",focusable=true};
                _overlay.style.position=Position.Absolute;
                _overlay.style.left=_overlay.style.top=_overlay.style.right=_overlay.style.bottom=0;
                _root.Add(_overlay);
            }
            EditorApplication.focusChanged+=AppFocus;
            _root.RegisterCallback<KeyDownEvent>(HandleKey,TrickleDown.TrickleDown);
            _root.RegisterCallback<KeyUpEvent>(ReleaseKey,TrickleDown.TrickleDown);
            if (focus) FocusPlayer();
        }

        internal void Tick()
        {
            if (!Bound) return;
            if (!Focused) _displayKey.Reset();
            if (!Bound || !Focused || _session.Phase!=EmberMakingPhase.Editing) _textControl=0;
            if (_pointer.Held && (EditorWindow.mouseOverWindow!=Window || _session.Phase!=EmberMakingPhase.Running))
                _pointer.Cancel(_session.World);
            if (_focused && (!Focused || _session.World.Busy))
            {
                if (!_session.Independent) Canvas.Blur();
                ClearPlayer();
            }
            if (Focused && _session.Phase==EmberMakingPhase.Running &&
                Window.rootVisualElement.focusController.focusedElement!=_keys) _keys.Focus();
            if (!_session.Independent && Focused && _session.Phase==EmberMakingPhase.Editing &&
                Window.rootVisualElement.focusController.focusedElement!=_overlay) _overlay.Focus();
            _focused=Focused && !_session.World.Busy;
            Window.Repaint();
        }

        internal void Align(Rect area)
        {
            var camera=_session.World.Camera;
            var doc=Canvas.Edit.Snapshot();
            if (!camera.orthographic || !camera.rect.Equals(new Rect(0,0,1,1)) ||
                camera.transform.rotation!=Quaternion.identity ||
                doc.localToWorld.MultiplyVector(Vector3.right)!=Vector3.right ||
                doc.localToWorld.MultiplyVector(Vector3.up)!=Vector3.up)
                throw new InvalidOperationException("制作仅支持全屏正交相机和无旋转单位房间轴");
            var target=(Rect)_target.GetValue(Window);
            var view=(Rect)_content.GetValue(Window);
            target.position+=view.position;
            if (target.width<=0 || target.height<=0) return;
            if (Fit)
            {
                Fit=false;
                Canvas.Fit(new Rect(Vector2.zero,doc.size));
            }
            var s=Canvas.Scope;
            var center=s.pan+Vector2.Scale(target.center-area.center,new Vector2(1,-1))/s.zoom;
            var position=doc.localToWorld.MultiplyPoint3x4(center);
            position.z=camera.transform.position.z;
            camera.transform.position=position;
            camera.orthographicSize=target.height/(2*s.zoom);
            if (_session.DisplayTarget>0)
            {
                try { _session.World.Display(s,Canvas.White); }
                catch (Exception error) { Canvas.RestoreDisplay(false); Canvas.Notice(error.Message,MessageType.Error); }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed=true;
            EditorApplication.focusChanged-=AppFocus;
            if (_session.Independent)
            {
                _root.UnregisterCallback<MouseDownEvent>(ForwardMouse,TrickleDown.TrickleDown);
                _root.UnregisterCallback<MouseMoveEvent>(ForwardMouse,TrickleDown.TrickleDown);
                _root.UnregisterCallback<MouseUpEvent>(ForwardMouse,TrickleDown.TrickleDown);
                _root.UnregisterCallback<WheelEvent>(ForwardMouse,TrickleDown.TrickleDown);
                _root.UnregisterCallback<MouseLeaveEvent>(CancelPointer);
                _root.UnregisterCallback<PointerLeaveEvent>(CancelPointer);
                _root.UnregisterCallback<MouseCaptureOutEvent>(CancelPointer,TrickleDown.TrickleDown);
                _root.UnregisterCallback<PointerCaptureOutEvent>(CancelPointer,TrickleDown.TrickleDown);
            }
            _root.UnregisterCallback<KeyDownEvent>(HandleKey,TrickleDown.TrickleDown);
            _root.UnregisterCallback<KeyUpEvent>(ReleaseKey,TrickleDown.TrickleDown);
            _keys.RemoveFromHierarchy();
            _overlay?.RemoveFromHierarchy();
            _overlay?.Dispose();
            if (_previous && Window && Focused) _previous.Focus();
        }
        #endregion
    }
}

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
        private bool _focused;
        private int _textControl;
        private readonly VisualElement _keys=new() {focusable=true,pickingMode=PickingMode.Ignore};
        internal readonly EditorWindow Window;
        internal float Width => Window.rootVisualElement.contentRect.width;
        internal float Height => Window.rootVisualElement.contentRect.height;
        internal bool Focused => EditorWindow.focusedWindow==Window;
        internal bool Fit;
        private EmberRoomCanvas Canvas => _session.Canvas;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private void ForwardKey(EventBase key,KeyCode code,EventType type,EventModifiers modifiers)
        {
            if (!Focused || _session!=EmberLevelTrialSession.Making || _session.Phase!=EmberMakingPhase.Running ||
                _session.World.Busy || EditorGUIUtility.editingTextField || GUIUtility.hotControl!=0 ||
                !string.IsNullOrEmpty(UnityEngine.Input.compositionString)) return;
            var input=new Event {type=type,keyCode=code,modifiers=modifiers};
            _session.World.Run(input);
            if (input.type==EventType.Used) key.StopImmediatePropagation();
        }

        private void ReleaseKey(KeyUpEvent key)
            => ForwardKey(key,key.keyCode,EventType.KeyUp,key.modifiers);

        private void HandleKey(KeyDownEvent key)
        {
            if (!Focused || EditorGUIUtility.editingTextField || _session!=EmberLevelTrialSession.Making ||
                !string.IsNullOrEmpty(UnityEngine.Input.compositionString)) return;
            ForwardKey(key,key.keyCode,EventType.KeyDown,key.modifiers);
            if (key.keyCode==KeyCode.Escape && _session.Phase==EmberMakingPhase.Editing && Canvas.IsInteracting)
            {
                using var host=_session.Host();
                Canvas.Cancel();
                key.StopImmediatePropagation();
            }
        }

        private void GUIOverlay()
        {
            if (!Window || _session!=EmberLevelTrialSession.Making) return;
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
                    Canvas.Workbench.DrawWorkbench(Canvas);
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
        internal EmberMakingView(EmberMakingSession session)
        {
            _session=session;
            _previous=EditorWindow.focusedWindow;
            var type=typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
            Window=Resources.FindObjectsOfTypeAll(type).Cast<EditorWindow>().OrderByDescending(w=>w==_previous).FirstOrDefault();
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
            _target=type.GetProperty("targetInView",flags);
            _content=type.GetProperty("viewInWindow",flags);
            if (!Window || _target==null || _content==null || !Canvas.Workbench)
                throw new InvalidOperationException("请打开可用的 Game 视图和工作台");
            _overlay=new IMGUIContainer(GUIOverlay) {name="EmberMaking",focusable=true};
            _overlay.style.position=Position.Absolute;
            _overlay.style.left=_overlay.style.top=_overlay.style.right=_overlay.style.bottom=0;
            _keys.style.position=Position.Absolute;
            Window.rootVisualElement.Add(_keys);
            Window.rootVisualElement.Add(_overlay);
            Window.rootVisualElement.RegisterCallback<KeyDownEvent>(HandleKey,TrickleDown.TrickleDown);
            Window.rootVisualElement.RegisterCallback<KeyUpEvent>(ReleaseKey,TrickleDown.TrickleDown);
            Window.Focus();
            _keys.Focus();
        }

        internal void Tick()
        {
            if (!Window || _overlay.parent==null) throw new InvalidOperationException("Game 视图已关闭");
            if (!Focused || _session.Phase!=EmberMakingPhase.Editing) _textControl=0;
            if (_focused && !Focused) { Canvas.Blur(); _session.World.ClearInput(); }
            if (Focused && _session.Phase==EmberMakingPhase.Running &&
                Window.rootVisualElement.focusController.focusedElement!=_keys) _keys.Focus();
            if (Focused && _session.Phase==EmberMakingPhase.Editing &&
                Window.rootVisualElement.focusController.focusedElement!=_overlay) _overlay.Focus();
            _focused=Focused;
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
            _session.World.Display(s,Canvas.White);
        }

        public void Dispose()
        {
            if (Window) Window.rootVisualElement.UnregisterCallback<KeyDownEvent>(HandleKey,TrickleDown.TrickleDown);
            if (Window) Window.rootVisualElement.UnregisterCallback<KeyUpEvent>(ReleaseKey,TrickleDown.TrickleDown);
            _keys.RemoveFromHierarchy();
            _overlay.RemoveFromHierarchy();
            _overlay.Dispose();
            if (_previous && Focused) _previous.Focus();
        }
        #endregion
    }
}

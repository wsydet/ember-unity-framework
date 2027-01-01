using System;
using Ember.Core;
using Ember.Core.Editor;
using UnityEditor;
using UnityEngine;

namespace Ember.RuntimeBlueprint
{
    [InitializeOnLoad]
    internal sealed class EmberBlueprintWindow : EditorWindow
    {
        #region 内部参数
        [NonSerialized] private EmberSession _session;
        [NonSerialized] private EmberDiagnosticPanel _panel;
        private static string _playScope;
        [NonSerialized] private EmberCanvas _canvas;
        private readonly EmberSceneModeControls _modes = new();
        [NonSerialized] private string _scope, _error;
        [NonSerialized] private bool _visible, _switching, _enteringPlay;
        [NonSerialized] private double _due;
        #endregion

        // --------------------------------------------------------
        #region 内部方法
        static EmberBlueprintWindow()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredPlayMode) _playScope = Scope();
                if (state == PlayModeStateChange.EnteredEditMode)
                {
                    EmberDiagnostics.Reset(false);
                    _playScope = null;
                }
            };
            EmberConditionalMenu.Register("Ember/运行蓝图", () => Scope() != null, Open, priority: 80);
        }

        private static string Scope()
        {
            if (string.IsNullOrEmpty(EmberFsmBlueprintAccess.CurrentTemplateId) ||
                !EmberExtensionProject.IsEnabled(EmberExtensionProject.Core)) return null;
            return EmberExtensionProject.CaptureScope(EmberExtensionProject.Core);
        }

        private static void Open()
        {
            if (Scope() != null) GetWindow<EmberBlueprintWindow>("运行蓝图").Show();
        }

        private void OnEnable()
        {
            _modes.Attach(Repaint, () => _visible && !_switching && _canvas != null &&
                (!EmberProjectSetup.IsEmbeddedPackage() || EmberDevelopmentAccess.SourceVisible));
            minSize = new Vector2(700, 560);
            wantsMouseMove = wantsMouseEnterLeaveWindow = true;
            EditorApplication.playModeStateChanged += Boundary;
            AssemblyReloadEvents.beforeAssemblyReload += Release;
        }

        private void OnFocus() => _modes.Invalidate();

        private void OnDisable()
        {
            _modes.Detach();
            EditorApplication.playModeStateChanged -= Boundary;
            AssemblyReloadEvents.beforeAssemblyReload -= Release;
            OnBecameInvisible();
        }

        private void Boundary(PlayModeStateChange state)
        {
            _enteringPlay = state == PlayModeStateChange.ExitingEditMode;
            _switching = state is PlayModeStateChange.ExitingPlayMode or PlayModeStateChange.ExitingEditMode;
            Release();
            Repaint();
        }

        private void OnBecameVisible()
        {
            _visible = true;
            _due = 0;
        }

        private void OnBecameInvisible()
        {
            _visible = false;
            Release();
        }

        private void Release()
        {
            _panel?.Dispose();
            _panel = null;
            _session?.Dispose();
            _session = null;
            _canvas = null;
            _scope = _error = null;
            _due = 0;
        }

        private void Fail(Exception ex)
        {
            Release();
            _error = "观察已停止 · " + ex.GetType().Name + "  " + ex.Message;
            Repaint();
        }

        private void RecoverCancelledEntry(bool busy)
        {
            // 入口门禁可能取消 Play，Unity 此时不一定再发 EnteredEditMode。
            // 只解除等待，后续 Refresh 仍按当前身份决定是否重连。
            if (!_enteringPlay || busy) return;
            _enteringPlay = _switching = false;
            Repaint();
        }

        private void Update()
        {
            if (_switching)
                RecoverCancelledEntry(EditorApplication.isPlayingOrWillChangePlaymode ||
                    EditorApplication.isPlaying || EditorApplication.isCompiling || EditorApplication.isUpdating);
            if (!_visible || _switching || _error != null) return;
            // 编辑器时钟独立于游戏暂停和慢放。
            double now = EditorApplication.timeSinceStartup;
            if (now < _due)
            {
                if (_canvas?.Animate(now) == true) Repaint();
                return;
            }
            try
            {
                if (Refresh() | (_canvas?.Animate(now) == true)) Repaint();
                _due = now + (EditorApplication.isPlaying ? .1 : .5);
            }
            catch (Exception ex) { Fail(ex); }
        }

        private bool Refresh()
        {
            return ApplyScope(Scope());
        }

        private bool ApplyScope(string scope)
        {
            if (EditorApplication.isPlaying && scope != _playScope)
            {
                EmberDiagnostics.Reset(false);
                _playScope = scope;
            }
            bool changed = _scope != scope;
            if (changed) Release();
            if (scope == null) return changed;
            _scope = scope;
            _session ??= new EmberSession();
            _canvas ??= new EmberCanvas(Repaint);
            bool redraw = _canvas.Read(_session) || changed;
            if (_panel == null) return redraw;
            _panel.Read(_session.Capture());
            return true;
        }

        private void OnGUI()
        {
            try
            {
                if (!_visible && Event.current.type == EventType.Repaint) OnBecameVisible();
                if (_visible && !_switching && _error == null &&
                    (_canvas == null || Event.current.type is EventType.MouseDown or EventType.KeyDown ||
                     _canvas.Invalid)) Refresh();
                if (_canvas != null)
                {
                    if (_panel != null)
                    {
                        if (_panel.Draw(position.size))
                        {
                            _panel.Dispose();
                            _panel = null;
                        }
                        return;
                    }
                    _canvas.Draw(position.size);
                    if (GUI.Button(new Rect(position.width - 413, 51, 86, 26), "运行诊断"))
                    {
                        _panel = new EmberDiagnosticPanel();
                        _due = 0;
                        Repaint();
                        return;
                    }
                    _modes.DrawQuickSwitch(new Rect(position.width - 320, 51, 212, 26));
                }
                else
                {
                    EditorGUILayout.HelpBox(_error ?? (_switching ? "正在切换运行环境" : "等待有效模板与核心扩展权限"), MessageType.Info);
                    if (_error != null && GUILayout.Button("重新连接")) Release();
                }
            }
            catch (ExitGUIException) { throw; }
            catch (Exception ex) { Fail(ex); }
        }
        #endregion
    }
}

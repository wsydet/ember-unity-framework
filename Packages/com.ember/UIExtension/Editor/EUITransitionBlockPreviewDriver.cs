// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
// Package: com.ember

using DG.Tweening;
using Ember.UI;

using UnityEditor;

using UnityEngine;

namespace Ember.UIExtension.Editor
{
    /// <summary>
    /// 编辑模式下的方块过渡实时预览驱动器。
    /// 预览在 Runtime 组件（EUITransitionBlock）中通过 Odin [Button] 触发，创建 UpdateType.Manual 的 tween；
    /// 本类位于 Editor 程序集，通过 <see cref="EditorApplication.update"/> 逐帧调用
    /// <see cref="DOTween.ManualUpdate(float, float)"/> 并重绘 Scene 视图，实现不进入播放模式的逐帧预览。
    /// </summary>
    [InitializeOnLoad]
    internal static class EUITransitionBlockPreviewDriver
    {
        #region 内部参数

        private static double _lastTime;
        private static GameObject _preview;
        private static EUITransitionBlock _block;
        private static float _elapsed;
        private static float _enter;
        private static float _exit;
        private const float HOLD = .75f;

        #endregion

        // --------------------------------------------------------

        #region 生命周期

        static EUITransitionBlockPreviewDriver()
        {
            EditorApplication.update += Tick;
            AssemblyReloadEvents.beforeAssemblyReload += Stop;
            EditorApplication.quitting += Stop;
            EditorApplication.playModeStateChanged += _ => Stop();
            _lastTime = EditorApplication.timeSinceStartup;
        }

        #endregion

        // --------------------------------------------------------

        #region 内部方法

        private static void Tick()
        {
            double now = EditorApplication.timeSinceStartup;

            // 播放模式由 DOTween 自身 Update 接管，这里只管编辑模式；进出播放模式时重置基准避免巨大 dt。
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                _lastTime = now;
                return;
            }

            float dt = (float)(now - _lastTime);
            _lastTime = now;
            dt = Mathf.Clamp(dt, 0f, 0.1f);

            if (_preview != null)
            {
                try
                {
                    _elapsed += dt;
                    float reveal = _elapsed - _enter - HOLD;
                    if (_block == null || reveal > _exit) Stop();
                    else if (reveal >= 0f) _block.EditorSampleTransition(false, reveal, _exit);
                    else _block.EditorSampleTransition(true, Mathf.Min(_elapsed, _enter), _enter);
                    EditorApplication.QueuePlayerLoopUpdate();
                }
                catch
                {
                    Stop();
                    throw;
                }
            }

            if (DOTween.TotalActiveTweens() <= 0) return;

            DOTween.ManualUpdate(dt, dt);
            SceneView.RepaintAll();
        }

        #endregion

        // --------------------------------------------------------
        #region 外部方法

        internal static void Play(EUITransitionBlock source, EUITransitionDefinition definition)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new System.InvalidOperationException("请在编辑模式下启动方块预览。");
            Stop();
            try
            {
                _preview = new GameObject("转场预览", typeof(RectTransform), typeof(Canvas))
                    { hideFlags = HideFlags.HideAndDontSave };
                var canvas = _preview.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = short.MaxValue;
                var node = new GameObject("效果", typeof(RectTransform), typeof(EUITransitionBlock))
                    { hideFlags = HideFlags.HideAndDontSave };
                var rect = (RectTransform)node.transform;
                rect.SetParent(_preview.transform, false);
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                _block = node.GetComponent<EUITransitionBlock>();
                EditorUtility.CopySerialized(source, _block);
                _block.PrepareTransition(new EUITransitionPlayback());
                _enter = _block.EditorPreviewDuration(true, definition.EnterDuration);
                _exit = _block.EditorPreviewDuration(false, definition.ExitDuration);
                _lastTime = EditorApplication.timeSinceStartup;
                _elapsed = 0f;
                _block.EditorSampleTransition(true, 0f, _enter);
            }
            catch
            {
                Stop();
                throw;
            }
        }

        internal static void Stop()
        {
            if (_preview == null) return;
            try { if (_block != null) _block.EditorPreviewStop(); }
            finally
            {
                Object.DestroyImmediate(_preview);
                _preview = null;
                _block = null;
                EditorApplication.QueuePlayerLoopUpdate();
            }
        }

        #endregion
    }
}

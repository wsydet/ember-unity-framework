// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.IO;
using Ember.Basic;
using UnityEditor;
using UnityEngine;

namespace Ember.Core.Editor
{
    [Serializable]
    internal sealed class EmberTemplateLoadSnapshot
    {
        public string target, stage, atUTC, displayedUTC, path;
        public int completed, total;
        public long elapsedMs, previousStageMs, unloadScanMs, unloadDependenciesMs;
        public long unloadGuidMs, unloadUnityDependenciesMs;
        public string previousStage;
    }

    /// <summary>计数仅表示当前步骤的实际工作量，不估算总耗时。</summary>
    internal sealed class EmberTemplateLoadProgress : IDisposable
    {
        #region 内部参数
        [ThreadStatic] private static EmberTemplateLoadProgress _active;
        private readonly EmberOperationResult _result;
        private readonly string _target, _title;
        private string _lastStage;
        private bool _visible, _warned;
        private double _next;
        private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
        private long _stageStart;
        #endregion

        // --------------------------------------------------------
        #region 内部方法
        private EmberTemplateLoadProgress(string target, EmberOperationResult result, bool restore)
        {
            _target = target;
            _title = restore ? "恢复场景" : result?.action == "unload" ? "卸载模板" : "加载模板";
            _result = result;
            _active = this;
            AssemblyReloadEvents.beforeAssemblyReload += Dispose;
        }

        private void Warn(Exception error)
        {
            if (_warned) return;
            _warned = true;
            EmberDebug.LogWarning(LogTags.CoreEditor, $"模板 [{_target}] 进度反馈异常，继续执行。{error.Message}");
        }

        private void Show(string stage, int completed, int total)
        {
            // 用编辑器实时时钟限流，步骤首尾不跳过。
            double now = EditorApplication.timeSinceStartup;
            if (stage == _lastStage && now < _next && (total == 0 || completed < total)) return;
            long elapsed = _clock.ElapsedMilliseconds;
            string previous = stage == _lastStage ? null : _lastStage;
            long duration = previous == null ? 0 : elapsed - _stageStart;
            if (stage != _lastStage) _stageStart = elapsed;
            _lastStage = stage;
            _next = now + .25;
            var snapshot = new EmberTemplateLoadSnapshot
            {
                target = _target, stage = stage, completed = completed, total = total,
                elapsedMs = elapsed, previousStage = previous, previousStageMs = duration,
                atUTC = DateTime.UtcNow.ToString("o")
            };
            if (_result != null) _result.progress = snapshot;
            if (!Application.isBatchMode && EmberProjectOperationService.TestRoot == null)
            {
                try
                {
                    _visible = true;
                    EditorUtility.DisplayProgressBar($"{_title} · {_target}",
                        total > 0 ? $"{stage}  {completed}/{total}" : stage + " · 请等待…",
                        total > 0 ? (float)completed / total : 0f);
                    snapshot.displayedUTC = DateTime.UtcNow.ToString("o");
                }
                catch (Exception error) { Warn(error); }
            }
            if (_result == null) return;
            try
            {
                // 独立追加进度，事务结果仍由不可变 journal 决定。
                snapshot.path = Path.Combine(_result.projectRoot, ".utmp/ember-project-operations/progress", (_result.operationId ?? _result.previewToken) + ".jsonl");
                EmberTemplateTransaction.ValidatePathLinks(snapshot.path);
                Directory.CreateDirectory(Path.GetDirectoryName(snapshot.path));
                File.AppendAllText(snapshot.path, JsonUtility.ToJson(snapshot) + "\n");
            }
            catch (Exception error) { Warn(error); }
        }
        #endregion

        // --------------------------------------------------------
        #region 外部方法
        internal static EmberTemplateLoadProgress Begin(string target, EmberOperationResult result = null, bool restore = false)
        {
            if (_active != null) throw new InvalidOperationException("已有模板加载进行中。");
            return new EmberTemplateLoadProgress(target, result, restore);
        }

        internal void FinishPreview() => Show("预览完成", 0, 0);

        internal static bool IsActive => _active != null;

        internal static void Report(string stage, int completed = 0, int total = 0)
            => _active?.Show(stage, completed, total);

        internal static void Observe(EmberOperationResult result)
        {
            if (_active?._result != null && _active._result.operationId == result.operationId)
                result.progress = _active._result.progress;
        }

        internal static void Hide()
        {
            if (_active?._visible != true) return;
            try { EditorUtility.ClearProgressBar(); _active._visible = false; }
            catch (Exception error) { _active.Warn(error); }
        }

        public void Dispose()
        {
            if (_active != this) return;
            AssemblyReloadEvents.beforeAssemblyReload -= Dispose;
            Hide();
            _active = null;
        }
        #endregion
    }
}

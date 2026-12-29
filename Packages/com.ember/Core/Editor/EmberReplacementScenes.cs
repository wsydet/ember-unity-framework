// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

namespace Ember.Core.Editor
{
    /// <summary>完整替换只停放可能被覆盖的场景。未受管场景始终保留在原会话中。</summary>
    internal sealed class EmberReplacementScenes
    {
        private readonly Scene[] _original;
        private readonly bool[] _loaded;
        private readonly string[] _paths;
        private readonly int _active;
        private readonly string _global;
        private readonly Func<string, bool> _managed;
        private readonly List<int> _closed = new();
        private Scene _parking;
        internal readonly string Message;

        internal static bool Managed(string path) => !string.IsNullOrEmpty(path) &&
            EmberProjectSetup.BusinessDirectories.Any(dir => path.StartsWith("Assets/" + dir + "/", StringComparison.OrdinalIgnoreCase));

        private static Scene[] OpenScenes() => Enumerable.Range(0, SceneManager.sceneCount)
            .Select(SceneManager.GetSceneAt).ToArray();

        internal EmberReplacementScenes(bool install) : this(install, Managed) { }

        internal static EmberReplacementScenes Fixture(string path)
        {
            if (!EmberProjectSetup.IsEmbeddedPackage() || !path.StartsWith("Assets/EmberParkingTest-", StringComparison.Ordinal))
                throw new InvalidOperationException();
            return new EmberReplacementScenes(false, p => p == path);
        }

        private EmberReplacementScenes(bool install, Func<string, bool> managedPath)
        {
            _managed = managedPath;
            _original = OpenScenes();
            _paths = _original.Select(s => s.path).ToArray();
            _loaded = _original.Select(s => s.isLoaded).ToArray();
            _active = Array.IndexOf(_original, SceneManager.GetActiveScene());
            var managed = _paths.Where(_managed).ToArray();
            if (managed.Length != 0 && _paths.Any(string.IsNullOrEmpty))
                throw new InvalidOperationException("有未命名场景，无法安全停放受管场景。请先保存或关闭未命名场景。");
            Message = managed.Length == 0 ? "" : "\n临时关闭受管场景，提交后重新打开仍存在的路径，回滚时恢复原场景：\n" +
                string.Join("\n", managed);
            if (!install) return;
            _global = EmberBuildSceneRegistry.PreviewGlobalScenes(out var notice);
            var extras = EmberSceneModeService.PreviewDeployment(EditorBuildSettings.globalScenes).RequireValid();
            Message += "\n" + notice + "\n" + extras.Message;
        }

        internal void Verify()
        {
            if (_original.Any(s => !s.IsValid() || s.isDirty) ||
                !_original.SequenceEqual(OpenScenes()) || !_paths.SequenceEqual(_original.Select(s => s.path)) ||
                !_loaded.SequenceEqual(_original.Select(s => s.isLoaded)) ||
                _active != Array.IndexOf(_original, SceneManager.GetActiveScene()))
                throw new IOException("场景已切换或重新加载，请重新预览。");
            VerifySettings();
        }

        private void VerifySettings()
        {
            if (_global != null && _global != EmberBuildSceneRegistry.GlobalSceneFingerprint())
                throw new IOException("Build Settings 内存或磁盘已变化，请重新预览。");
        }

        internal void Park()
        {
            Verify();
            if (!_paths.Any(_managed)) return;
            _parking = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            for (int i = 0; i < _original.Length; i++)
            {
                if (!_managed(_paths[i])) continue;
                var scene = _original[i];
                if (!scene.IsValid() || scene.path != _paths[i] || scene.isDirty ||
                    !EditorSceneManager.CloseScene(scene, true))
                    throw new IOException("不能安全停放场景：" + _paths[i]);
                _closed.Add(i);
            }
            VerifyParked();
            VerifySettings();
        }

        internal void VerifyParked()
        {
            if (OpenScenes().Any(s => _managed(s.path) || s.isDirty) ||
                (_closed.Count != 0 && !_parking.IsValid()) || PrefabStageUtility.GetCurrentPrefabStage() != null)
                throw new IOException("部署期间场景被打开或发生编辑，停止替换。");
        }

        internal void Restore(bool committed)
        {
            if (!_parking.IsValid() && _closed.Count == 0) return;
            var ordered = (Scene[])_original.Clone();
            foreach (int i in _closed)
            {
                var path = _paths[i];
                if (committed && !File.Exists(path)) { ordered[i] = default; continue; }
                if (!File.Exists(path) || SceneManager.GetSceneByPath(path).IsValid())
                    throw new IOException("场景缺失或另有同路径场景打开，保留现场：" + path);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                ordered[i] = EditorSceneManager.OpenScene(path, _loaded[i] ? OpenSceneMode.Additive : OpenSceneMode.AdditiveWithoutLoading);
            }
            var remaining = ordered.Where(s => s.IsValid()).ToArray();
            for (int i = remaining.Length - 2; i >= 0; --i)
                EditorSceneManager.MoveSceneBefore(remaining[i], remaining[i + 1]);
            var active = _active >= 0 ? ordered[_active] : default;
            if (!active.IsValid() || !active.isLoaded) active = remaining.FirstOrDefault(s => s.isLoaded);
            if (!active.IsValid() && committed)
            {
                string bootstrap = EmberBuildSceneRegistry.ResolveBootstrap();
                if (File.Exists(bootstrap)) active = EditorSceneManager.OpenScene(bootstrap, OpenSceneMode.Additive);
            }
            if (active.IsValid() && SceneManager.GetActiveScene() != active)
                SceneManager.SetActiveScene(active);
            if (active.IsValid() && SceneManager.GetActiveScene() != active)
                throw new IOException("无法恢复活动场景：" + active.path);
            if (_parking.IsValid() && (_parking.isDirty || (active.IsValid() && !EditorSceneManager.CloseScene(_parking, true))))
                throw new IOException("临时场景有修改或无法关闭，已保留现场。");
        }
    }
}

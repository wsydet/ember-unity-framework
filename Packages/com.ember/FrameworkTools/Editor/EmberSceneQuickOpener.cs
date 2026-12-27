using System;
using System.Collections.Generic;
using System.Linq;
using Sirenix.Utilities.Editor;
using Ember.Basic;
using Ember.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Ember.Core.Editor
{
    /// <summary>
    /// 快速场景打开器。主场景互斥选择 + 叠加场景多选 + 一键打开。
    /// 菜单 Ember → 快速打开场景 或 Toolbar 按钮。
    /// </summary>
    public class EmberSceneQuickOpener : EditorWindow
    {
        private const string TAG = LogTags.CoreEditor;

        private EmberSceneMapping _mapping;
        private List<StateSceneEntry> _mainStates = new();     // 互斥主场景（非 Init、非 Settings）
        private List<StateSceneEntry> _overlayStates = new();  // 可叠加场景
        private int _mainIndex;
        private readonly List<bool> _overlayToggles = new();
        private Vector2 _scroll;

        [MenuItem("Ember/快速打开场景", false, 1)]
        public static void Open()
        {
            var window = GetWindow<EmberSceneQuickOpener>(true, "快速打开场景");
            window.minSize = new Vector2(380, 320);
            window.maxSize = new Vector2(900, 900);
            window.Show();
        }

        private EmberSceneMode? _pin;
        private EmberSceneModeService.Result _result;
        private string _identity, _stamp, _paintedStamp, _notice, _startup;
        private bool _dirty, _opening, _ambiguous, _reselect;

        private void OnDisable()
        {
            EmberSceneModeService.Changed -= Invalidate;
            EmberSceneMapping.Rescanned -= Invalidate;
            EditorApplication.playModeStateChanged -= OnPlay;
        }

        private void OnFocus() => Invalidate();
        private void OnPlay(PlayModeStateChange state) => Invalidate();
        private void Invalidate()
        {
            _dirty = true;
            Repaint();
        }

        private void OnEnable()
        {
            OnDisable();
            EmberSceneModeService.Changed += Invalidate;
            EmberSceneMapping.Rescanned += Invalidate;
            EditorApplication.playModeStateChanged += OnPlay;
            Invalidate();
        }

        private void RefreshMapping()
        {
            _dirty = false;
            var identity = EmberSceneModeControls.Identity;
            if (_identity != identity)
            {
                _pin = null;
                _reselect = false;
                _mainStates.Clear();
                _overlayStates.Clear();
                _identity = identity;
            }
            _result = EmberSceneModeService.Resolve();
            if (_result.State != SceneModeState.Ready) _pin = null;
            var ids = AssetDatabase.FindAssets("t:EmberSceneMapping").OrderBy(id => id).ToArray();
            _ambiguous = ids.Length > 1;
            var mapping = ids.Length == 1 ? AssetDatabase.LoadAssetAtPath<EmberSceneMapping>(
                AssetDatabase.GUIDToAssetPath(ids[0])) : null;
            UpdateMapping(mapping);
            _stamp = string.Join("\n", _mainStates.Concat(_overlayStates).Select(e =>
            {
                string path = ResolveScenePath(e.sceneField);
                return e.stateName + "|" + path + "|" + (string.IsNullOrEmpty(path) ? "" : AssetDatabase.AssetPathToGUID(path));
            }).Prepend($"{identity}|{_result.State}|{_result.Signature}|{_pin}|{string.Join(",", ids)}|{_startup}|{AssetDatabase.AssetPathToGUID(_startup ?? "")}"));
        }

        private void UpdateMapping(EmberSceneMapping mapping)
        {
            var selectedState = _mainIndex >= 0 && _mainIndex < _mainStates.Count
                ? _mainStates[_mainIndex].stateName : null;
            var selectedOverlays = new HashSet<string>();
            for (int i = 0; i < _overlayStates.Count && i < _overlayToggles.Count; i++)
                if (_overlayToggles[i]) selectedOverlays.Add(_overlayStates[i].stateName);

            _mapping = mapping;
            _mainStates.Clear();
            _overlayStates.Clear();
            _overlayToggles.Clear();
            _startup = mapping && mapping.frameworkScene ? AssetDatabase.GetAssetPath(mapping.frameworkScene) : null;
            var entries = mapping && mapping.entries != null ? mapping.entries : new List<StateSceneEntry>();
            var proof = _result?.State == SceneModeState.Ready ? _result.Proof : null;
            if (proof != null)
            {
                _startup = proof.Entries[0].Path;
                Project(proof, _pin ?? proof.Mode);
            }
            if (_result?.State == SceneModeState.Conflict) entries = new List<StateSceneEntry>();
            foreach (var group in entries.Where(e => !string.IsNullOrEmpty(e?.stateName) && e.stateName != "InitState")
                         .GroupBy(e => e.stateName))
            {
                if (group.Count() != 1) continue;
                var e = group.First();
                if (proof != null && !EmberSceneMapping.IsShortcut(proof, e.stateName, ResolveScenePath(e.sceneField))) continue;
                var item = new StateSceneEntry("Mapping · " + e.stateName, e.sceneField);
                (e.stateName == "SettingsState" ? _overlayStates : _mainStates).Add(item);
            }

            int index = _mainStates.FindIndex(e => e.stateName == selectedState);
            _mainIndex = !_reselect && selectedState == null && _mainStates.Count > 0 ? 0 : index;
            if (selectedState != null && index < 0 || selectedOverlays.Except(_overlayStates.Select(e => e.stateName)).Any())
            {
                _reselect = true;
                _notice = "原选项已失效，请重新选择主场景并核对叠加项。";
                _mainIndex = -1;
            }
            foreach (var entry in _overlayStates)
                _overlayToggles.Add(selectedOverlays.Contains(entry.stateName));
        }

        private void Project(EmberSceneProof proof, EmberSceneMode mode)
        {
            foreach (var row in proof.Entries.Skip(1))
            {
                var parts = row.Key.Split(new[] { '.' }, 3);
                if (parts[0] != mode.ToString() && parts[0] != "Shared" && !proof.IncludesLegacy(mode,row.Key,row.Guid)) continue;
                bool overlay = parts[1] == "Settings" || parts[1] == "Auxiliary";
                string key = parts.Length == 3 ? "Extra · " + parts[2] : parts[1];
                (overlay ? _overlayStates : _mainStates).Add(new StateSceneEntry(key, EmberSceneField.FromAssetPath(row.Path)));
            }
        }

        private void OnGUI()
        {
            EmberSceneModeControls.DrawRuntime();
            if (EditorApplication.isPlaying) return;
            if (Event.current.type == EventType.Layout && !EmberSceneModeControls.Busy &&
                (_dirty || _identity != EmberSceneModeControls.Identity)) RefreshMapping();
            if (_result == null) return;
            if (Event.current.type == EventType.Repaint) _paintedStamp = _stamp;
            using var blocked = new EditorGUI.DisabledScope(EmberSceneModeControls.Busy || _opening);
            GUILayout.Label(EmberSceneModeControls.Status(_result.State) + " · " + _startup, EditorStyles.wordWrappedLabel);
            if (_notice != null) EditorGUILayout.HelpBox(_notice, MessageType.Warning);
            if (_ambiguous) EditorGUILayout.HelpBox("存在多个 Mapping，请先消歧。快捷项已隐藏。", MessageType.Warning);
            if (_result.State == SceneModeState.Ready)
            {
                var proof = _result.Proof;
                var mode = _pin ?? proof.Mode;
                var presentation = mode == EmberSceneMode.Example ? proof.Example : proof.Production;
                GUILayout.Label($"项目共享 · {proof.Mode}   仅此窗口查看 · {mode}");
                int choice = GUILayout.Toolbar(_pin.HasValue ? 1 + (int)_pin.Value : 0, new[] { "跟随当前", "示例", "正式" });
                var next = choice == 0 ? (EmberSceneMode?)null : (EmberSceneMode)(choice - 1);
                if (next != _pin) { _pin = next; Invalidate(); GUIUtility.ExitGUI(); }
                if (presentation == EmberSettingsPresentation.Popup) GUILayout.Label("Popup 弹窗 · Settings 仅手动预览");
            }
            else
            {
                EditorGUILayout.HelpBox(_result.Diagnostic ?? "旧映射 · 请在项目中心核对接入或升级预览", MessageType.Info);
                if (GUILayout.Button("项目中心")) EmberSetupWindow.ShowWindow();
            }
            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            bool refresh = GUILayout.Button("刷新", GUILayout.Width(50));
            using (new EditorGUI.DisabledScope(_mapping == null))
                if (GUILayout.Button("场景映射", GUILayout.Width(80))) Selection.activeObject = _mapping;
            EditorGUILayout.EndHorizontal();
            if (refresh)
            {
                RefreshMapping();
                Repaint();
                GUIUtility.ExitGUI(); // 列表可能改变，下一次 Layout 重新构建控件。
            }

            if (_mapping == null && _result.State != SceneModeState.Ready)
            {
                EditorGUILayout.HelpBox("没有可用的唯一场景映射。", MessageType.Info);
                return;
            }

            SirenixEditorGUI.Title("打开场景组合", "框架场景 + 一个主场景 + 可选叠加场景", TextAlignment.Left, true);
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            // --- 主场景（互斥） ---
            if (_mainStates.Count > 0)
            {
                SirenixEditorGUI.BeginBox("主场景 · 单选");
                var labels = _mainStates.Select(e => e.stateName).ToArray();
                int selected = EditorGUILayout.Popup("选择场景", _mainIndex, labels);
                if (selected != _mainIndex) { _notice = null; _reselect = false; }
                _mainIndex = selected;
                if (selected >= 0) ShowSceneStatus(_mainStates[selected]);
                SirenixEditorGUI.EndBox();
            }

            // --- 叠加场景（多选） ---
            if (_overlayStates.Count > 0)
            {
                GUILayout.Space(4);
                SirenixEditorGUI.BeginBox("叠加场景 · 多选");
                for (int i = 0; i < _overlayStates.Count; i++)
                {
                    _overlayToggles[i] = GUILayout.Toggle(_overlayToggles[i],
                        _overlayStates[i].stateName);
                    ShowSceneStatus(_overlayStates[i]);
                }
                SirenixEditorGUI.EndBox();
            }
            EditorGUILayout.EndScrollView();
            GUILayout.Space(8);
            if (!CanOpen()) EditorGUILayout.HelpBox("请选择有效主场景，并补齐框架及所选叠加场景映射；播放期间不能打开。", MessageType.Info);

            // --- 打开按钮 ---
            using (new EditorGUI.DisabledScope(!CanOpen()))
                if (GUILayout.Button("打开场景", GUILayout.Height(28)))
                    OpenScenes();
        }

        private static void ShowSceneStatus(StateSceneEntry entry)
        {
            var path = ResolveScenePath(entry.sceneField);
            if (!string.IsNullOrEmpty(path))
                GUILayout.Label(path, EditorStyles.wordWrappedMiniLabel);
            else
                EditorGUILayout.LabelField("  (场景未设置、已丢失或名称不唯一 — 请在 SO 中指定)", EditorStyles.miniLabel);
        }

        private bool CanOpen()
        {
            if (EmberSceneModeControls.Busy || string.IsNullOrEmpty(_startup)) return false;
            if (_mainIndex < 0 || _mainIndex >= _mainStates.Count) return false;
            if (string.IsNullOrEmpty(ResolveScenePath(_mainStates[_mainIndex].sceneField))) return false;
            if (_overlayStates.Count != _overlayToggles.Count) return false;
            for (int i = 0; i < _overlayStates.Count; i++)
                if (_overlayToggles[i] && string.IsNullOrEmpty(ResolveScenePath(_overlayStates[i].sceneField)))
                    return false;
            return true;
        }

        private string[] Targets()
        {
            if (!CanOpen()) return Array.Empty<string>();
            return new[] { _startup, ResolveScenePath(_mainStates[_mainIndex].sceneField) }
                .Concat(_overlayStates.Where((e, i) => _overlayToggles[i]).Select(e => ResolveScenePath(e.sceneField)))
                .Distinct().ToArray();
        }

        private void OpenScenes() => OpenChecked(EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo, RefreshMapping);

        private void OpenChecked(Func<bool> confirm, Action refresh)
        {
            if (_opening || !CanOpen()) return;
            if (_paintedStamp != _stamp)
            {
                _notice = "场景组合已更新，请核对后再次打开。";
                return;
            }
            _opening = true;
            var opened = new List<string>();
            string current = null;
            try
            {
                string stamp = _stamp;
                var paths = Targets();
                void Validate()
                {
                    if (EmberSceneModeControls.Busy) throw new InvalidOperationException("编辑器忙");
                    refresh();
                    if (_stamp != stamp || !paths.SequenceEqual(Targets()) ||
                        paths.Any(path => !AssetDatabase.LoadAssetAtPath<SceneAsset>(path)))
                        throw new InvalidOperationException("项目或场景目标已变化，请重新确认");
                }
                Validate();
                if (!confirm()) return;
                Validate();
                foreach (string path in paths)
                {
                    current = path;
                    var scene = EditorSceneManager.OpenScene(path, opened.Count == 0 ? OpenSceneMode.Single : OpenSceneMode.Additive);
                    if (!scene.isLoaded) throw new InvalidOperationException("打开失败");
                    opened.Add(path);
                }
                EmberDebug.LogSuccess(TAG, $"场景已打开: {string.Join(" + ", paths.Select(System.IO.Path.GetFileNameWithoutExtension))}");
                Close();
            }
            catch (Exception ex)
            {
                _notice = $"{ex.Message} {current}  已打开 {string.Join(", ", opened)}";
            }
            finally { _opening = false; }
        }

        private static string ResolveScenePath(EmberSceneField field)
        {
            var assetPath = field.EditorScenePath;
            if (!string.IsNullOrEmpty(assetPath)) return assetPath;
            // 保留代码通过场景名构造引用的用法；重名时要求显式指定资产。
            var sceneName = field.SceneName;
            if (string.IsNullOrEmpty(sceneName)) return null;
            var guids = AssetDatabase.FindAssets($"t:Scene {sceneName}");
            string match = null;
            foreach (var g in guids)
            {
                var p = AssetDatabase.GUIDToAssetPath(g);
                if (System.IO.Path.GetFileNameWithoutExtension(p) != sceneName) continue;
                if (match != null) return null;
                match = p;
            }
            return match;
        }
    }
}

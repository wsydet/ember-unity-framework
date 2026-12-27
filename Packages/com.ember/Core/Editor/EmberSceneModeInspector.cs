using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ember.Core.Editor
{
    [CustomEditor(typeof(EmberSceneModeConfig))]
    internal sealed class EmberSceneModeInspector : UnityEditor.Editor
    {
        private readonly EmberSceneModeControls _controls = new();
        private void OnEnable() => _controls.Attach(Repaint, () => target);
        private void OnDisable() => _controls.Detach();
        public override void OnInspectorGUI() => _controls.Draw(target);
    }

    /// <summary>每个宿主单独持有展示与候选状态。通知只要求重绘。</summary>
    public sealed class EmberSceneModeControls
    {
        private Action _repaint;
        private Func<bool> _allowed;
        private EmberSceneModeService.Result _shown, _painted;
        private bool _dirty, _advanced;
        private static bool _writing;
        private Vector2 _scroll;
        private string _error, _identity, _key, _guid, _path, _signature;
        private SceneAsset _candidate;

        public static bool Busy => _writing || UnityEditor.BuildPipeline.isBuildingPlayer ||
            EmberProjectCommandPolicy.Reason(false) != null;

        public static string Identity => EmberProjectSetup.IsEmbeddedPackage()
            ? EmberProjectSetup.GetEditingTemplate()?.templateId
            : EmberProjectSetup.GetActiveDeployedTemplate()?.templateId;

        public void Attach(Action repaint, Func<bool> allowed)
        {
            Detach();
            _repaint = repaint;
            _allowed = allowed;
            _dirty = true;
            EmberSceneModeService.Changed += Invalidate;
            EditorApplication.playModeStateChanged += OnPlay;
        }

        public void Detach()
        {
            EmberSceneModeService.Changed -= Invalidate;
            EditorApplication.playModeStateChanged -= OnPlay;
            _painted = null;
            _key = null;
            _repaint = null;
            _allowed = null;
        }

        private void OnPlay(PlayModeStateChange state) => Invalidate();

        public void Invalidate()
        {
            _dirty = true;
            _repaint?.Invoke();
        }

        public static string Status(SceneModeState state) => state switch
        {
            SceneModeState.LegacyDefault => "旧默认入口",
            SceneModeState.LegacyExplicit => "旧显式入口",
            SceneModeState.Pending => "旧部署待迁移",
            SceneModeState.Conflict => "场景配置冲突",
            _ => "已接入"
        };

        public static void DrawRuntime()
        {
            if (!EditorApplication.isPlaying) return;
            var session = EmberSceneModeBootstrap.Current;
            var s = session?.IsCurrent == true ? session.Snapshot : null;
            EditorGUILayout.HelpBox(s == null ? "运行模式尚未冻结" :
                $"运行快照 · {s.Mode}  Main {s.Main}  Gameplay {s.Gameplay}  Settings {s.Presentation} {s.Settings}", MessageType.Info);
        }

        internal void OpenAdvanced()
        {
            _advanced = true;
            Invalidate();
        }

        private void RefreshView()
        {
            if (Event.current.type == EventType.Layout && !Busy && (_dirty || _identity != Identity))
            {
                _dirty = false;
                var fresh = EmberSceneModeService.Resolve();
                if (_identity != Identity || _signature != fresh.Signature) _key = null;
                _identity = Identity;
                _shown = fresh;
            }
            if (Event.current.type == EventType.Repaint) _painted = _shown;
        }

        public void DrawQuickSwitch(Rect rect)
        {
            if (_allowed == null) return;
            RefreshView();
            var session = EmberSceneModeBootstrap.Current;
            bool playing = EditorApplication.isPlaying;
            var snapshot = playing && session?.IsCurrent == true ? session.Snapshot : null;
            var ready = _shown?.State == SceneModeState.Ready && _shown.Proof?.Config &&
                !string.IsNullOrEmpty(_shown.Signature);
            EmberSceneMode? selected = playing ? snapshot?.Mode : ready ? _shown.Proof.Mode : null;
            var reason = playing ? (snapshot == null ? "等待运行快照" : "运行中只读") :
                Busy ? "编辑器忙" : !ready ? _shown?.Diagnostic ?? "请在项目中心检查场景配置" :
                !_allowed() ? "当前工程不可编辑" : null;
            var label = playing ? "运行模式" : ready ? "场景模式" : "检查配置";
            GUI.Label(new Rect(rect.x, rect.y, rect.width - 143, rect.height),
                new GUIContent(label, reason ?? "切换项目共享模式并同步全局场景清单"), EditorStyles.centeredGreyMiniLabel);
            void Button(EmberSceneMode mode, string name, float offset, GUIStyle style)
            {
                var area = new Rect(rect.xMax - offset, rect.y, 54, rect.height);
                using var disabled = new EditorGUI.DisabledScope(reason != null);
                if (GUI.Toggle(area, selected == mode, new GUIContent(name, reason ??
                    "切换并保存，自动同步全局场景清单。独立 Profile 不变。"), style) && selected != mode)
                    Apply(null, mode, quick: true);
            }
            Button(EmberSceneMode.Example, "示例", 142, EditorStyles.miniButtonLeft);
            Button(EmberSceneMode.Production, "正式", 88, EditorStyles.miniButtonRight);
            var icon = EditorGUIUtility.IconContent("_Popup");
            if (GUI.Button(new Rect(rect.xMax - 30, rect.y, 30, rect.height),
                new GUIContent(icon.image, "打开项目中心的场景高级配置"), EditorStyles.miniButton))
            {
                EmberSetupWindow.ShowSceneSettings();
                GUIUtility.ExitGUI();
            }
        }

        internal void Draw(UnityEngine.Object inspected = null, bool center = false)
        {
            if (_allowed == null) return;
            RefreshView();
            DrawRuntime();
            if (EditorApplication.isPlaying) return;
            var r = _shown;
            if (r == null) return;
            var p = r.Proof;
            bool valid = !r.Preview && p != null && p.Config && !string.IsNullOrEmpty(r.Signature) &&
                (inspected == null || inspected == p.Config);
            using var scope = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
            GUILayout.Label($"{_identity} · {Status(r.State)} · {EmberBuildSceneRegistry.Describe()}", EditorStyles.wordWrappedMiniLabel);
            if (_error != null) EditorGUILayout.HelpBox(_error, MessageType.Warning);
            if (EmberSceneModeService.UndoWarning != null)
                EditorGUILayout.HelpBox(EmberSceneModeService.UndoWarning, MessageType.Warning);
            if (r.Diagnostic != null) EditorGUILayout.HelpBox(r.Diagnostic, MessageType.Error);
            if (!valid)
            {
                GUILayout.Label(inspected && inspected != p?.Config ? "此资产并非当前项目配置。" :
                    "项目中心 → 选择当前模板核对接入或升级预览。冲突时先恢复原 GUID、配置及启动器。", EditorStyles.wordWrappedLabel);
                if (!center && GUILayout.Button("项目中心")) EmberSetupWindow.ShowWindow();
                return;
            }

            using var disabled = new EditorGUI.DisabledScope(Busy || !_allowed());
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label("项目共享 · " + p.Mode);
                foreach (var mode in new[] { EmberSceneMode.Example, EmberSceneMode.Production })
                using (new EditorGUI.DisabledScope(r.State != SceneModeState.Ready || mode == p.Mode))
                    if (GUILayout.Button(mode == EmberSceneMode.Example ? "示例" : "正式", EditorStyles.toolbarButton))
                        Apply(inspected, mode);
                _advanced = GUILayout.Toggle(_advanced, "高级配置", EditorStyles.toolbarButton);
            }
            GUILayout.Label("修改项目共享配置，不切场景，不同步清单", EditorStyles.miniLabel);
            var presentation = p.Mode == EmberSceneMode.Example ? p.Example : p.Production;
            GUILayout.Label(presentation == EmberSettingsPresentation.Popup ? "Popup · 弹窗，不自动加载 Settings" :
                presentation + " · 叠加", EditorStyles.miniLabel);
            foreach (var row in p.Entries.Skip(1).Take(6).Where(e => e.Key.StartsWith(p.Mode + ".")))
                GUILayout.Label(row.Key + "  " + row.Path, EditorStyles.wordWrappedLabel);
            if (!_advanced) return;

            using var scroll = new EditorGUILayout.ScrollViewScope(_scroll, GUILayout.Height(175));
            _scroll = scroll.scrollPosition;
            GUILayout.Label("Startup（只读） " + p.Entries[0].Path, EditorStyles.wordWrappedLabel);
            foreach (var row in p.Entries.Skip(1))
            {
                GUILayout.Label(row.Key + "  " + row.Path, EditorStyles.wordWrappedLabel);
                var scene = string.IsNullOrEmpty(row.Path) ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(row.Path);
                var next = EditorGUILayout.ObjectField(scene, typeof(SceneAsset), false) as SceneAsset;
                if (_painted == _shown && next && next != scene)
                {
                    _candidate = next;
                    _path = AssetDatabase.GetAssetPath(next);
                    _guid = AssetDatabase.AssetPathToGUID(_path);
                    _key = row.Key;
                    _signature = r.Signature;
                    GUIUtility.ExitGUI();
                }
                if (scene && r.Diagnostic != null && GUILayout.Button("刷新缓存 " + row.Key))
                    Apply(inspected, cache: row.Key);
                if (_key != row.Key) continue;
                GUILayout.Label($"更改共享绑定，影响该项相关运行与构建。{row.Key}  {row.Path} → {_path}", EditorStyles.wordWrappedLabel);
                if (GUILayout.Button("应用换绑")) Apply(inspected);
                if (GUILayout.Button("取消")) { _key = null; GUIUtility.ExitGUI(); }
            }
            GUILayout.Label("独立 Build Profile 请手动维护", EditorStyles.miniLabel);
            using (new EditorGUI.DisabledScope(r.State != SceneModeState.Ready))
                if (GUILayout.Button("预览并同步全局清单")) Apply(inspected, sync: true);
        }

        private void Check(UnityEngine.Object inspected)
        {
            if (Busy || !_allowed()) throw new InvalidOperationException("编辑器忙或窗口身份已变化");
            Ember.UPMManager.Editor.EmberProjectOperationGate.EnsureAvailable();
            var now = EmberSceneModeService.Resolve();
            if (_painted != _shown || _shown.Preview || _identity != Identity || string.IsNullOrEmpty(now.Signature) ||
                now.Signature != _shown.Signature || now.State != _shown.State || now.Proof.Mode != _shown.Proof.Mode ||
                now.Proof.Config != _shown.Proof.Config || inspected && inspected != now.Proof.Config)
                throw new InvalidOperationException("配置已变化，请重新确认");
        }

        private void Apply(UnityEngine.Object inspected, EmberSceneMode? mode = null, string cache = null, bool sync = false, bool quick = false)
        {
            if (Busy) return;
            try
            {
                Check(inspected);
                _error = null;
                string signature = _shown.Signature;
                if (sync)
                {
                    var rows = EmberSceneModeService.PreviewPlan();
                    var context = EmberSceneModeService.Context();
                    if (!EditorUtility.DisplayDialog("场景清单", string.Join("\n", rows.Select(s => (s.enabled ? "+ " : "- ") + s.path)), "同步", "取消")) return;
                    Check(inspected);
                    if (context != EmberSceneModeService.Context()) throw new InvalidOperationException("预览已变化");
                    _writing = true;
                    EmberBuildSceneRegistry.Synchronize(true);
                }
                else
                {
                    _writing = true;
                    if (quick) EmberSceneModeService.TrySwitchAndSync(signature, mode.Value, out _error);
                    else if (mode.HasValue) EmberSceneModeService.TrySetMode(signature, mode.Value, out _error);
                    else if (cache != null) EmberSceneModeService.RefreshCache(signature, cache, out _error);
                    else if (_candidate && _signature == signature && AssetDatabase.GetAssetPath(_candidate) == _path &&
                        AssetDatabase.GUIDToAssetPath(_guid) == _path && _shown.Bind.ContainsKey(_key))
                        EmberSceneModeService.TryRebind(signature, _key, _candidate, out _error);
                    else _error = "候选已变化，请重新拖入";
                }
            }
            catch (Exception ex) { _error = ex.Message; }
            finally { _writing = false; _key = null; Invalidate(); }
            if (quick && _error != null) EditorUtility.DisplayDialog("场景模式切换失败", _error, "知道了");
            GUIUtility.ExitGUI();
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ember.Basic.Editor;
using Ember.Core.Editor;
using UnityEditor;
using UnityEngine;

namespace Ember.BuildPipeline.Editor
{
    [InitializeOnLoad]
    internal sealed class EmberBuildSettingsProvider : SettingsProvider
    {
        #region 内部参数
        private const string PAGE = "Project/Ember/Build";
        private const string DRAFT_KEY = "Ember.BuildPipeline.UnsavedDraft";
        private EmberBuildSettings _draft;
        private EmberBuildSelection _selection;
        private string _fingerprint, _savedJson, _error, _lastResult;
        private Vector2 _scroll;
        private int _highWater;
        private bool _dirty;
        // Keep the conditional registration alive through the domain lifetime.
        private static readonly IDisposable Menu;
        #endregion

        #region 内部方法
        static EmberBuildSettingsProvider()
        {
            Menu = EmberConditionalMenu.Register("Ember/Build/构建管线", () => EmberExtensionProject.IsEnabled("ember.core"),
                () => { if (EmberExtensionProject.IsEnabled("ember.core")) SettingsService.OpenProjectSettings(PAGE); },
                () => !EditorApplication.isPlayingOrWillChangePlaymode && !EmberBuildRunner.IsRunning, 300);
        }

        private EmberBuildSettingsProvider() : base(PAGE, SettingsScope.Project)
        { label = "构建管线"; keywords = new HashSet<string>(new[] { "Ember", "Build", "Environment", "Release", "构建", "版本" }); }

        [SettingsProvider]
        private static SettingsProvider Create() => new EmberBuildSettingsProvider();

        private void Load(bool restoreDraft = true)
        {
            _draft = null; _error = null; _dirty = false;
            if (!restoreDraft) ClearRememberedDraft();
            Try(() =>
            {
                string remembered = restoreDraft ? SessionState.GetString(DRAFT_KEY, "") : "";
                _fingerprint = string.IsNullOrEmpty(remembered) ? EmberBuildStateStore.Fingerprint(EmberBuildStateStore.SettingsPath) : SessionState.GetString(DRAFT_KEY + ".Fingerprint", "missing");
                var loaded = !string.IsNullOrEmpty(remembered) ? JsonUtility.FromJson<EmberBuildSettings>(remembered) :
                    File.Exists(EmberBuildStateStore.SettingsPath) ? EmberBuildStateStore.Read<EmberBuildSettings>(EmberBuildStateStore.SettingsPath) : new EmberBuildSettings { appVersion = PlayerSettings.bundleVersion };
                if (loaded.schemaVersion != 1) throw new FormatException("未知 schema；禁止默认值覆盖：" + EmberBuildStateStore.SettingsPath);
                if (loaded.environments == null || loaded.environments.Any(e => e == null || e.parameters == null))
                    throw new FormatException("环境/参数结构损坏，请保留并修复原文件：" + EmberBuildStateStore.SettingsPath);
                _draft = loaded; _savedJson = string.IsNullOrEmpty(remembered) ? JsonUtility.ToJson(_draft) : SessionState.GetString(DRAFT_KEY + ".Saved", "");
                _selection = new EmberBuildSelection
                {
                    environmentId = ProjectLocalPrefs.GetString("Build.Environment", _draft.defaultEnvironmentId),
                    buildType = (EmberBuildType)ProjectLocalPrefs.GetInt("Build.Type", (int)_draft.defaultBuildType),
                    outputRoot = ProjectLocalPrefs.GetString("Build.Output", ""), target = EditorUserBuildSettings.activeBuildTarget,
                    appBundle = ProjectLocalPrefs.GetBool("Build.AAB", false),
                    scriptDebugging = ProjectLocalPrefs.GetBool("Build.Debug", false), profiler = ProjectLocalPrefs.GetBool("Build.Profiler", false), deepProfiling = ProjectLocalPrefs.GetBool("Build.Deep", false)
                };
                _highWater = EmberBuildStateStore.LoadState(EmberBuildStateStore.StatePath).lastSuccessfulBuildNo;
                if (EmberBuildStateStore.Fingerprint(EmberBuildStateStore.SettingsPath) != _fingerprint)
                    throw new IOException("磁盘配置已变化；已保留域重载前的草稿，需显式重载/合并。 ");
            });
        }

        private static void ClearRememberedDraft()
        {
            SessionState.EraseString(DRAFT_KEY); SessionState.EraseString(DRAFT_KEY + ".Fingerprint"); SessionState.EraseString(DRAFT_KEY + ".Saved");
        }

        private void Try(Action action)
        {
            try { action(); _error = null; }
            catch (Exception error) { _error = error.ToString(); }
        }

        private void Save()
        {
            if (!EmberExtensionProject.IsEnabled("ember.core")) throw new InvalidOperationException("Core 资格已失效，保留草稿。");
            _draft.Validate();
            EmberBuildStateStore.Write(EmberBuildStateStore.SettingsPath, _draft, _fingerprint);
            _fingerprint = EmberBuildStateStore.Fingerprint(EmberBuildStateStore.SettingsPath); _savedJson = JsonUtility.ToJson(_draft); _dirty = false;
            ClearRememberedDraft();
        }

        private void Environments()
        {
            EditorGUILayout.LabelField("Environment（共享项目数据）", EditorStyles.boldLabel);
            for (int i = 0; i < _draft.environments.Count; i++)
            {
                var environment = _draft.environments[i];
                bool builtIn = i == _draft.environments.FindIndex(e => e.id == "dev");
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                using (new EditorGUI.DisabledScope(builtIn)) environment.id = EditorGUILayout.TextField("稳定 ID", environment.id);
                environment.displayName = EditorGUILayout.TextField("显示名", environment.displayName);
                for (int j = 0; j < environment.parameters.Count; j++)
                {
                    EditorGUILayout.BeginHorizontal();
                    environment.parameters[j].key = EditorGUILayout.TextField(environment.parameters[j].key);
                    environment.parameters[j].value = EditorGUILayout.TextField(environment.parameters[j].value);
                    if (GUILayout.Button("−", GUILayout.Width(24))) environment.parameters.RemoveAt(j--);
                    EditorGUILayout.EndHorizontal();
                }
                if (GUILayout.Button("添加字符串参数")) environment.parameters.Add(new EmberBuildParameter { key = "key", value = "" });
                using (new EditorGUI.DisabledScope(builtIn))
                    if (GUILayout.Button("删除此环境")) { _draft.environments.RemoveAt(i--); }
                EditorGUILayout.EndVertical();
            }
            if (GUILayout.Button("新增环境")) _draft.environments.Add(new EmberBuildEnvironment { id = "new", displayName = "New" });
            _draft.defaultEnvironmentId = EditorGUILayout.TextField("共享默认环境 ID", _draft.defaultEnvironmentId);
            _draft.defaultBuildType = (EmberBuildType)EditorGUILayout.EnumPopup("共享默认 Build Type", _draft.defaultBuildType);
            string[] names = _draft.environments.Select(e => e.id + " / " + e.displayName).Prepend("请选择环境").ToArray();
            int index = _draft.environments.FindIndex(e => e.id == _selection.environmentId) + 1;
            int chosen = EditorGUILayout.Popup("本次环境", index, names);
            if (chosen != index) _selection.environmentId = chosen == 0 ? "" : _draft.environments[chosen - 1].id;
        }

        private void Choices()
        {
            EditorGUILayout.Space(); EditorGUILayout.LabelField("Build Type / 版本", EditorStyles.boldLabel);
            var before = _selection.buildType;
            _selection.buildType = (EmberBuildType)EditorGUILayout.EnumPopup("本次 Build Type", _selection.buildType);
            if (before != _selection.buildType && _selection.buildType == EmberBuildType.Release)
                _selection.scriptDebugging = _selection.profiler = _selection.deepProfiling = false;
            using (new EditorGUI.DisabledScope(_selection.buildType != EmberBuildType.Dev))
            {
                _selection.scriptDebugging = EditorGUILayout.Toggle("脚本调试", _selection.scriptDebugging);
                _selection.profiler = EditorGUILayout.Toggle("连接 Profiler", _selection.profiler);
                _selection.deepProfiling = EditorGUILayout.Toggle("Deep Profiling", _selection.deepProfiling);
            }
            EditorGUILayout.HelpBox("Development / GM：" + (_selection.buildType == EmberBuildType.Dev ? "Player 可用" : "Player 禁止") + "；Editor 调试始终保留。", MessageType.Info);
            _draft.appVersion = EditorGUILayout.TextField("AppVersion（三段）", _draft.appVersion);
            _draft.resourceRevision = EditorGUILayout.IntField("ResourceRevision（非流水号）", _draft.resourceRevision);
            EditorGUILayout.LabelField("ResourceVersion / BuildVersion", _draft.ResourceVersion);
            TryStateDisplay();
            _highWater = EditorGUILayout.IntField("显式初始种子 / 提高高水位", _highWater);
            if (GUILayout.Button("保存高水位（只增不减）")) Try(() => EmberBuildStateStore.RaiseHighWater(_highWater));
            EditorGUILayout.Space(); EditorGUILayout.LabelField("Unity 配置 / 输出", EditorStyles.boldLabel);
            _selection.target = (BuildTarget)EditorGUILayout.EnumPopup("本次目标（不自动切平台）", _selection.target);
            var profile = UnityEditor.Build.Profile.BuildProfile.GetActiveBuildProfile();
            EditorGUILayout.LabelField("活动 Profile", profile ? AssetDatabase.GetAssetPath(profile) : "无独立 Profile / Global");
            EditorGUILayout.LabelField("场景来源", profile && profile.overrideGlobalScenes ? "Build Profile" : "Global Build Settings");
            foreach (var scene in EmberBuildSceneRegistry.GetEffectiveScenes()) EditorGUILayout.LabelField(scene.enabled ? "✓ " + scene.path : "− " + scene.path);
            _draft.outputRoot = EditorGUILayout.TextField("共享默认输出根", _draft.outputRoot);
            _selection.outputRoot = EditorGUILayout.TextField("本机输出根覆盖（可空）", _selection.outputRoot);
            try { EditorGUILayout.LabelField("有效输出根", EmberBuildPlatform.OutputRoot(string.IsNullOrWhiteSpace(_selection.outputRoot) ? _draft.outputRoot : _selection.outputRoot)); }
            catch (Exception error) { EditorGUILayout.HelpBox(error.Message, MessageType.Error); }
            _selection.appBundle = EditorGUILayout.Toggle("Android AAB（否则 APK）", _selection.appBundle);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Unity Build Profiles")) EditorApplication.ExecuteMenuItem("File/Build Profiles");
            if (GUILayout.Button("Player Settings")) SettingsService.OpenProjectSettings("Project/Player");
            EditorGUILayout.EndHorizontal();
        }

        private void TryStateDisplay()
        {
            try
            {
                var state = EmberBuildStateStore.LoadState(EmberBuildStateStore.StatePath);
                EditorGUILayout.LabelField("编号高水位 / 下一候选", state.lastSuccessfulBuildNo + " / " + EmberBuildStateStore.Next(state));
                if (state.lastSuccessfulResult != null) EditorGUILayout.LabelField("最近成功实际编号", state.lastSuccessfulResult.committedBuildNo.ToString());
                else EditorGUILayout.HelpBox("本系统暂无成功记录。已有分发编号请先显式设置高水位。", MessageType.Info);
            }
            catch (Exception error) { EditorGUILayout.HelpBox(error.Message, MessageType.Error); }
        }

        private void PersistSelection()
        {
            ProjectLocalPrefs.SetString("Build.Environment", _selection.environmentId); ProjectLocalPrefs.SetInt("Build.Type", (int)_selection.buildType);
            ProjectLocalPrefs.SetString("Build.Output", _selection.outputRoot); ProjectLocalPrefs.SetBool("Build.AAB", _selection.appBundle);
            ProjectLocalPrefs.SetBool("Build.Debug", _selection.scriptDebugging); ProjectLocalPrefs.SetBool("Build.Profiler", _selection.profiler); ProjectLocalPrefs.SetBool("Build.Deep", _selection.deepProfiling);
        }
        #endregion

        #region 外部方法
        public override void OnGUI(string searchContext)
        {
            if (_selection == null && _draft == null && _error == null) Load();
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            bool core = EmberExtensionProject.IsEnabled("ember.core");
            if (!core) EditorGUILayout.HelpBox("正式 Core 资格失效；草稿保留，操作已禁用。", MessageType.Warning);
            if (_error != null) EditorGUILayout.HelpBox(_error, MessageType.Error);
            if (GUILayout.Button("从磁盘重载（显式丢弃本页草稿）")) Load(false);
            using (new EditorGUI.DisabledScope(!core || EmberBuildRunner.IsRunning))
            {
                if (_draft != null && _selection != null)
                {
                    EditorGUI.BeginChangeCheck(); Environments(); Choices();
                    bool changed = EditorGUI.EndChangeCheck();
                    _dirty = JsonUtility.ToJson(_draft) != _savedJson;
                    if (changed)
                    {
                        PersistSelection();
                        if (_dirty)
                        {
                            SessionState.SetString(DRAFT_KEY, JsonUtility.ToJson(_draft)); SessionState.SetString(DRAFT_KEY + ".Fingerprint", _fingerprint);
                            SessionState.SetString(DRAFT_KEY + ".Saved", _savedJson);
                        }
                        else ClearRememberedDraft();
                    }
                    if (GUILayout.Button(_dirty || _fingerprint == "missing" ? "保存共享配置" : "校验并保存共享配置")) Try(Save);
                    string[] pending = EmberBuildTransaction.PendingPaths();
                    foreach (string path in pending)
                    {
                        EditorGUILayout.HelpBox("待恢复：" + path, MessageType.Error);
                        if (GUILayout.Button("恢复本次临时设置：" + Path.GetFileName(Path.GetDirectoryName(path)))) Try(() => EmberBuildTransaction.Recover(path));
                    }
                    using (new EditorGUI.DisabledScope(_dirty || _fingerprint == "missing" || pending.Length != 0 || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating))
                    {
                        if (GUILayout.Button("预检（不构建 Player）")) Try(() =>
                        {
                            var state = EmberBuildStateStore.LoadState(EmberBuildStateStore.StatePath);
                            var request = EmberBuildRequest.Freeze(_draft, _selection, EmberBuildStateStore.Next(state), Guid.NewGuid().ToString("N"), EmberBuildStateStore.WorkRoot);
                            // Preflight is intentionally read-only in preview mode.
                            EmberBuildPreflight.Validate(request, false);
                            _lastResult = "预检通过；未构建 Player。最终 options 在真实构建中再次核对。";
                        });
                        if (GUILayout.Button("构建 Player")) Try(() =>
                        {
                            if (EmberBuildStateStore.Fingerprint(EmberBuildStateStore.SettingsPath) != _fingerprint) throw new IOException("共享配置已被外部修改，请重载。");
                            var result = EmberBuildRunner.Run(_draft, _selection); _lastResult = JsonUtility.ToJson(result, true);
                        });
                    }
                    if (_dirty) EditorGUILayout.HelpBox("共享草稿尚未保存，先保存再构建。", MessageType.Info);
                    if (!string.IsNullOrEmpty(_lastResult)) EditorGUILayout.TextArea(_lastResult);
                    if (GUILayout.Button("打开尝试记录目录")) { Directory.CreateDirectory(EmberBuildStateStore.WorkRoot); EditorUtility.RevealInFinder(EmberBuildStateStore.WorkRoot); }
                }
            }
            EditorGUILayout.EndScrollView();
        }
        #endregion
    }
}

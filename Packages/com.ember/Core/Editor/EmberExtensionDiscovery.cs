using System;
using System.IO;
using Ember.Basic;
using Ember.UPMManager.Editor;
using UnityEditor;

namespace Ember.Core.Editor
{
    /// <summary>配置/正式身份变化及域重载后收回失效发现副本；源与草稿保留。</summary>
    [InitializeOnLoad]
    internal static class EmberExtensionDiscovery
    {
        #region 内部参数
        private static string _signature;
        private const string PendingLoad = "Ember.ExtensionDiscovery.EditingLoad";
        private static string _loadingGeneration;
        private static double _nextCheck;
        internal static string Error { get; private set; }
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        static EmberExtensionDiscovery() { EditorApplication.update += Tick; }
        // 旧域没有目标模块的注册回调。仅允许成功提交的这一次加载在新域补齐发现副本。
        internal static void AfterEditingLoad(string generation)
        {
            _loadingGeneration = generation;
            SessionState.SetString(PendingLoad, generation);
        }

        internal static bool MatchesLoad(string pending, string loading, EditingTemplateRecord current) =>
            !string.IsNullOrEmpty(pending) && pending != loading && pending == current?.editingGeneration;

        private static bool FinishEditingLoad()
        {
            string pending = SessionState.GetString(PendingLoad, "");
            if (string.IsNullOrEmpty(pending)) return true;
            if (pending == _loadingGeneration || EditorUtility.scriptCompilationFailed) return true;
            try { EmberProjectOperationGate.EnsureAvailable(); }
            catch (InvalidOperationException) { return false; }
            SessionState.EraseString(PendingLoad);
            var current = EmberProjectSetup.GetEditingTemplate();
            if (!MatchesLoad(pending, _loadingGeneration, current)) return true;
            try
            {
                var preview = EmberProjectSetup.PreviewCurrentTemplateSkills();
                EmberAISkillInstaller.LimitToMissingModuleSkills(preview, EmberProjectSetup.GetTemplateAssetsPath(current.templateId));
                if (preview.HasChanges) EmberProjectSetup.CommitTemplateSkillUpdate(preview, false);
            }
            catch (Exception error)
            {
                EmberDebug.LogWarning("EmberExtension", $"模板 {current.templateId} 加载后未能补齐模块技能，请在项目中心核对。{error.Message}");
            }
            return true;
        }

        private static void Tick()
        {
            if (EditorApplication.timeSinceStartup < _nextCheck || EditorApplication.isCompiling || EditorApplication.isUpdating
                || EditorApplication.isPlayingOrWillChangePlaymode) return;
            _nextCheck = EditorApplication.timeSinceStartup + 2;
            if (!string.IsNullOrEmpty(EmberProjectOperationGate.Owner)) return;
            try
            {
                if (!FinishEditingLoad()) return;
                string path = EmberExtensionProject.ConfigurationPath;
                string root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
                string signature = path + ":" + File.GetLastWriteTimeUtc(path).Ticks + ":"
                    + File.GetLastWriteTimeUtc(EmberExtensionProject.DefaultsPath).Ticks + ":" + EmberExtensionProject.CurrentTemplateVersion
                    + ":" + string.Join(",", EmberExtensionDocuments.EnabledScopes)
                    + ":" + File.GetLastWriteTimeUtc("Assets/Editor/EmberEditingTemplate.json").Ticks
                    + ":" + File.GetLastWriteTimeUtc("Assets/Editor/EmberDeployedTemplates.json").Ticks
                    + ":" + File.GetLastWriteTimeUtc("Assets/" + EmberAISkillInstaller.TemplateSourceDirectory + "/catalog.json").Ticks
                    + ":" + EmberAISkillInstaller.ProjectSkillSourceFingerprint(root);
                if (_signature == signature) return;
                _signature = signature;
                var preview = EmberProjectSetup.PreviewExtensionSkills(EmberExtensionProject.Load());
                if (preview == null) return;
                EmberAISkillInstaller.LimitToUnavailableExtensions(preview);
                if (preview.HasChanges) Prune(preview);
                Error = null;
            }
            catch (Exception exception)
            {
                try
                {
                    var unavailable = EmberAISkillInstaller.PreviewUnavailableProjectSkills(Directory.GetParent(UnityEngine.Application.dataPath).FullName);
                    if (unavailable.HasChanges) Prune(unavailable);
                }
                catch (Exception cleanup) { exception = new AggregateException(exception, cleanup); }
                Error = "扩展发现副本未能同步；执行前检查仍会阻止失效入口。" + exception.Message;
                EmberDebug.LogWarning("EmberExtension", Error);
            }
        }
        private static void Prune(EmberAISkillInstaller.TemplatePreview preview)
        {
            // 完整门禁会解析事务日志，仅在有待提交差异时复查。
            try { EmberProjectOperationGate.EnsureAvailable(); }
            catch (InvalidOperationException) { _signature = null; return; }
            EmberProjectSetup.CommitExtensionDiscoveryPruning(preview);
        }
        #endregion
    }
}

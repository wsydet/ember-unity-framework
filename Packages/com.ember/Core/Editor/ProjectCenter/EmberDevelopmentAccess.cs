using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Ember.UPMManager.Editor;
using UnityEditor;

namespace Ember.Core.Editor
{
    /// <summary>开发工具共用的只读检查。每次提交仍须重新取得当前条件。</summary>
    public static class EmberDevelopmentAccess
    {
        #region 外部方法
        public static bool SourceVisible
        {
            get
            {
                try { return EmberProjectOperationService.IsSource(false); }
                catch (Exception) { return false; }
            }
        }

        public static void CheckPath(string path) => EmberTemplateTransaction.ValidatePathLinks(path);

        public static string Check(bool writing, bool manager = false)
        {
            EmberExtensionProject.Require(EmberExtensionProject.Core, writing);
            if (writing)
            {
                EmberProjectOperationGate.EnsureAvailable();
                string reason = EmberProjectCommandPolicy.Reason(false);
                if (reason != null || BuildPipeline.isBuildingPlayer || EditorUtility.scriptCompilationFailed)
                    throw new InvalidOperationException(reason ?? "请先结束构建或修复编译错误");
                if (manager) EmberProjectCommandPolicy.RequireSource();
            }
            var project = new EmberProjectCenterReader();
            if (project.Error != null || project.Ambiguous || string.IsNullOrEmpty(project.Id))
                throw new InvalidOperationException(project.Error ?? "活动模板身份失效");
            return project.Scope + "|" + EmberExtensionProject.CaptureScope(EmberExtensionProject.Core);
        }

        // 仅对候选文本做 05 声明检查，不签发写入凭据。
        public static void ValidateSkeleton(string folder, string assembly, string type, string fullName,
            string definition, string source, int phase, bool enabled)
        {
            var template = EmberProjectSetup.CachedTemplates.Single(t => t.id == EmberProjectSetup.CurrentIdentity.Id);
            string file = "Game/Module/" + folder + "/" + type + ".cs";
            var files = new Dictionary<string, string>
            {
                [file] = source,
                [file + ".meta"] = "guid: " + Guid.NewGuid().ToString("N"),
                ["Game/Module/" + folder + "/" + assembly + ".asmdef"] = definition
            };
            var reader = new ModuleDeclarationReader(files.Keys, p => Encoding.UTF8.GetBytes(files[p]), template);
            if (!reader.Rows.TryGetValue(assembly + "/" + fullName, out var row) || !row.Known ||
                row.Reason != null || row.Enabled != enabled || row.Phase != phase)
                throw new InvalidOperationException(row?.Reason ?? "项目中心无法识别模块声明");
        }
        #endregion
    }
}

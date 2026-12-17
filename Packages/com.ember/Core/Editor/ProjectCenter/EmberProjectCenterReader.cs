// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
// Package: com.ember

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ember.UPMManager.Editor;
using UnityEditor;

namespace Ember.Core.Editor
{
    internal static class EmberProjectCommandPolicy
    {
        #region 外部方法
        internal static string Block(bool busy, string owner, bool compiling, bool updating, bool playing)
        {
            if (!string.IsNullOrEmpty(owner)) return "操作占用 · " + owner;
            if (busy) return "项目中心正在处理操作";
            if (compiling) return "正在编译";
            if (updating) return "正在导入资源";
            return playing ? "播放或切换中，仅可浏览和运行时捕获" : null;
        }

        internal static string Reason(bool busy, bool capture = false) =>
            Block(busy, EmberProjectOperationGate.Owner, EditorApplication.isCompiling, EditorApplication.isUpdating,
                capture ? !EditorApplication.isPlaying || !EditorApplication.isPlayingOrWillChangePlaymode
                        : EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode);

        internal static void RequireSource(bool capture = false)
        {
            EmberProjectOperationGate.EnsureAvailable();
            EmberEditorMetadataCache.ValidateNow();
            string reason = Reason(false, capture);
            if (reason != null || !EmberProjectOperationService.IsSource())
                throw new InvalidOperationException(reason ?? "仅框架源码工程可维护模板。");
        }

        internal static int Route(int tab, bool source) => tab < 0 || tab > 6 || tab == 1 && !source ? 0 : tab;
        #endregion
    }

    /// <summary>按编辑器元数据代次读取，不把窗口选择用作正式身份。</summary>
    internal sealed class EmberProjectCenterReader
    {
        #region 内部参数
        internal readonly long Generation = EmberEditorMetadataCache.Generation;
        internal readonly bool Embedded = EmberProjectSetup.IsEmbeddedPackage();
        internal readonly List<TemplateInfo> Cards = new();
        internal readonly HashSet<string> Compatible = new();
        internal readonly List<string> Diagnostics = new();
        internal readonly string Package = EmberEditorMetadataCache.Package?.version;
        internal readonly string Origin = EmberEditorMetadataCache.Package?.source.ToString();
        internal readonly string Id, Version, Error;
        internal readonly bool Source, Ambiguous;
        internal readonly EmberProjectSetup.LegacyReview Legacy;
        private readonly string _recordDigest;
        internal string Scope => $"{Origin}|{Source}|{Id}|{Version}|{_recordDigest}|{Error}|{Generation}";
        internal string Summary => (Embedded ? "编辑副本" : "活动部署") + "    " +
            (Id != null ? Id + "   v" + Version : Ambiguous ? "待认定" : Error != null ? "记录异常" : Embedded ? "未加载" : "尚未部署");
        #endregion

        #region 外部方法
        internal EmberProjectCenterReader()
        {
            try
            {
                if (Package == null) throw new InvalidDataException("未解析到 com.ember");
                Source = Embedded && EmberProjectOperationService.IsSource(false);
                ReadCatalog();
                string recordPath = Embedded ? EmberProjectSetup.EditingRecordPath : EmberProjectSetup.DeployedRecordsPath;
                EmberTemplateTransaction.ValidatePathLinks(recordPath);
                if (Directory.Exists(recordPath)) throw new InvalidDataException("身份记录路径被目录占用。");
                if (File.Exists(recordPath)) _recordDigest = Ember.Basic.CryptographyUtils.GetMD5(File.ReadAllBytes(recordPath));
                var identity = EmberProjectSetup.CurrentIdentity;
                Id = identity.Id;
                Version = identity.Version;
                if (Id != null && !Cards.Any(t => t.id == Id))
                    Error = "当前模板的正式目录或父链异常。";
                if (Embedded)
                {
                    if (File.Exists(EmberProjectSetup.EditingRecordPath) && Id == null)
                        Error = "编辑记录无效，或包内模板及父链缺失。";
                }
                else if (File.Exists(EmberProjectSetup.DeployedRecordsPath))
                {
                    var records = EmberProjectSetup.GetDeployedTemplates();
                    Ambiguous = EmberProjectSetup.HasAmbiguousDeploymentState();
                    if (!ValidRecords(records) || !Ambiguous && Id == null)
                        Error = "部署记录损坏、重复或活动身份悬空，请先核对记录。";
                    else if (Ambiguous) Legacy = new EmberProjectSetup.LegacyReview();
                }
            }
            catch (Exception ex) { Error = ex.Message; Source = false; }
        }

        internal static bool ValidRecords(List<DeployedTemplateRecord> records) =>
            records != null && records.Count > 0 && records.All(r => r != null && !string.IsNullOrWhiteSpace(r.templateId))
            && records.Select(r => r.templateId).Distinct().Count() == records.Count;
        #endregion

        #region 内部方法
        private void ReadCatalog()
        {
            var root = Path.Combine(EmberEditorMetadataCache.Package.resolvedPath, "Templates~");
            EmberTemplateTransaction.ValidatePathLinks(root);
            if (!Directory.Exists(root)) throw new IOException("包内模板目录缺失");
            var catalog = EmberProjectSetup.GetTemplates();
            var valid = new List<TemplateInfo>();
            foreach (string folder in Directory.GetDirectories(root))
            {
                string id = Path.GetFileName(folder);
                if (id.StartsWith(".", StringComparison.Ordinal) || id.EndsWith("~", StringComparison.Ordinal)) continue;
                try
                {
                    EmberTemplateTransaction.ValidatePathLinks(Path.Combine(folder, "template.json"));
                    var template = catalog.Single(t => t.id == id);
                    if (EmberEditorMetadataCache.ReadJson<TemplateInfo>(Path.Combine(folder, "template.json"))?.id != id)
                        throw new InvalidDataException();
                    string assets = EmberProjectSetup.GetTemplateAssetsPath(id);
                    EmberTemplateTransaction.ValidatePathLinks(assets);
                    if (!Directory.Exists(assets) ||
                        string.IsNullOrWhiteSpace(template.version)) throw new InvalidDataException();
                    valid.Add(template);
                }
                catch (Exception) { Diagnostics.Add(id + " 目录、版本或身份异常"); }
            }
            foreach (var template in valid.OrderBy(t => t.order))
            {
                if (!EmberProjectSetup.IsTemplateActiveForIdentity(template.id, true, template.id, null, valid))
                {
                    Diagnostics.Add(template.id + " 父链缺失或循环");
                    continue;
                }
                Cards.Add(template);
                if (template.channel != "deprecated" && EmberProjectSetup.IsFrameworkCompatible(template.frameworkVersion))
                    Compatible.Add(template.id);
            }
        }
        #endregion
    }
}

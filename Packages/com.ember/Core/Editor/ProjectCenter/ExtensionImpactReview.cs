using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using Project = Ember.Core.Editor.EmberExtensionProject;
using Skills = Ember.UPMManager.Editor.EmberAISkillInstaller;

namespace Ember.Core.Editor
{
    /// <summary>只读审阅。目标和候选只能解释依赖，不能产生工具访问权。</summary>
    internal static class ExtensionImpactReview
    {
        internal const string Defaults = "Game/Config/EmberExtensionDefaults.json";
        private const string Documents = "Game/Documentation/ExtensionDocuments.json";
        private const string Catalog = Skills.TemplateSourceDirectory + "/catalog.json";

        // 展示已知入口名称，不加载业务程序集或调用适配器。
        private static readonly Dictionary<string, string> Tools = new()
        {
            [Project.Core] = "构建管线",
            [Project.FsmBlueprint] = EmberFsmBlueprintAccess.MenuPath,
            [Project.LevelAuthoring] = "2D 关卡工作台",
            [Project.RoomGraph] = "房间地图组合",
            [Project.LevelTrial] = "关卡试玩（适配器另核）"
        };

#pragma warning disable CS0649
        [Serializable] private sealed class Registry
        {
            public Item[] skills, documents;
        }
        [Serializable] private sealed class Item
        {
            public string id, requiredModuleScope, moduleScope;
            public string[] requiredExtensions;
        }
#pragma warning restore CS0649

        internal static string List(IEnumerable<string> values)
        {
            string text = string.Join(", ", values);
            return text == "" ? "无" : text;
        }

        internal static byte[] Read(string path)
        {
            EmberTemplateTransaction.ValidatePathLinks(path);
            if (Directory.Exists(path)) throw new IOException("配置路径被目录占用 " + path);
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        }

        private static T Decode<T>(byte[] bytes) where T : class => bytes == null ? null :
            JsonUtility.FromJson<T>(new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF'))
            ?? throw new InvalidDataException("无法识别组合或目录。");

        private static Project.Configuration Configuration(byte[] bytes)
        {
            var c = Decode<Project.Configuration>(bytes);
            if (c != null && (c.schemaVersion < 1 || c.schemaVersion > 2 || c.enabled == null || c.enabled.Any(string.IsNullOrWhiteSpace)))
                throw new InvalidDataException("扩展配置格式无效。");
            return c;
        }

        internal static string Source(TemplateInfo target, Func<string, byte[]> read, byte[] project, string[] live)
        {
            var defaults = Configuration(read(Defaults));
            var config = Configuration(project);
            bool useProject = config != null && config.ownerTemplateId == target.id;
            string owner = config == null ? "项目文件缺失" : useProject ? "采用同 owner 项目配置" :
                $"忽略异主项目配置 {config.ownerTemplateId}";
            var value = useProject ? config : defaults ?? new Project.Configuration
                { ownerTemplateId = target.id, ownerTemplateVersion = target.version };
            // 同 SourceIdentities 的 owner 优先级，绑定按目标精确校验。结构解算不调用目标的兼容提供者。
            var definitions = Project.All.Select(d =>
                new EmberExtensionDefinition(d.Id, d.DisplayName, d.Kind, d.Dependencies)).ToArray();
            var structural = EmberExtensionCatalog.Resolve(definitions, value.enabled);
            var verified = Project.ReviewSource(value, target.id, target.version);
            var roots = defaults == null ? "无文件" :
                $"{defaults.ownerTemplateId}@{defaults.ownerTemplateVersion} [{List(defaults.enabled)}]";
            string delta = Describe(live, structural.Enabled, read, false);
            string original = useProject && defaults != null
                ? "  ·  默认闭包 " + List(EmberExtensionCatalog.Resolve(definitions, defaults.enabled).Enabled) : "";
            return $"默认 {roots}{original}  ·  {owner}  ·  显式 {List(value.enabled)}\n" +
                $"依赖闭包 {List(structural.Enabled)}  ·  当前可核绑定 {List(verified.Enabled)}\n" +
                (verified.Problems.Count == 0 ? "" : "待核 " + List(verified.Problems.Values) + "\n") + delta;
        }

        private static IEnumerable<(string label, string[] needs, string scope)> Items(Func<string, byte[]> read, bool current)
        {
            foreach (var pair in Tools) yield return ("工具 " + pair.Value, new[] { pair.Key }, null);
            if (current)
            {
                foreach (var d in EmberExtensionDocuments.ReviewEntries())
                    yield return ("文档 " + d.title, d.requiredExtensions, d.moduleScope);
            }
            else
            {
                yield return ("文档 FSM 蓝图操作与接线", new[] { Project.FsmBlueprint }, null);
                foreach (var d in Decode<Registry>(read(Documents))?.documents ?? Array.Empty<Item>())
                    yield return ("文档 " + d.id, d.requiredExtensions, d.moduleScope);
            }
            foreach (var file in new[] { read(Catalog), Read(Skills.ProjectSourceDirectory + "/catalog.json") })
                foreach (var s in Decode<Registry>(file)?.skills ?? Array.Empty<Item>())
                    yield return ("Skill " + s.id, s.requiredExtensions, s.requiredModuleScope);
        }

        internal static string Describe(IEnumerable<string> before, IEnumerable<string> after, Func<string, byte[]> read, bool current,
            string node = null)
        {
            var old = before.ToHashSet();
            var next = after.ToHashSet();
            var lines = new List<string>();
            foreach (var item in Items(read, current))
            {
                var requirements = item.needs ?? Array.Empty<string>();
                if (node != null && !requirements.Contains(node)) continue;
                bool was = requirements.All(old.Contains), will = requirements.All(next.Contains);
                string scope = string.IsNullOrEmpty(item.scope) ? "" : " · 模块 " + item.scope +
                    (current && EmberExtensionDocuments.EnabledScopes.Contains(item.scope) ? " 已满足" : " 未确认");
                if (node != null || was != will || scope != "")
                    lines.Add((was == will ? will ? "满足 " : "未满足 " : will ? "＋ " : "－ ") + item.label + scope);
            }
            return $"依赖变化  ＋ {List(next.Except(old))}   － {List(old.Except(next))}\n扩展条件影响  {List(lines)}";
        }
    }

    internal sealed partial class EmberProjectSetupPanel
    {
        private string _sourceText, _sourceKey;
        private IReadOnlyList<EmberExtensionDefinition> _sourceCatalog;
        private EmberProjectSetup.ConsumerPlanService.Projection _sourceStamp;

        internal void DrawExtensionSources(EmberProjectCenterReader model)
        {
            var target = model.Cards.SingleOrDefault(x => x.id == (_selectedTemplateId ?? model.Id));
            if (target == null) { GUILayout.Label("请先选择目标模板。"); return; }
            string key = model.Scope + "|" + target.id + "|" + target.contentHash + "|" + _consumer?.Id + "|" + _consumer?.Closed;
            bool refresh = GUILayout.Button("核对目标及最终候选 P    ·    " + target.id + "  v" + target.version, EditorStyles.miniButton);
            var catalog = Project.All;
            if (refresh || !ReferenceEquals(_sourceCatalog, catalog) || _sourceKey != key ||
                _sourceText == null || _sourceStamp != _consumer?.Candidate)
            {
                _sourceCatalog = catalog;
                _sourceKey = key;
                _sourceStamp = _consumer?.Candidate;
                _sourceText = "";
                try
                {
                    var path = EmberProjectSetup.GetTemplateAssetsPath(target.id);
                    string project = model.Embedded ? "ProjectSettings/EmberExtensions." + target.id + ".json" : "ProjectSettings/EmberExtensions.json";
                    var bytes = ExtensionImpactReview.Read(project);
                    var live = Project.Resolve().Enabled.ToArray();
                    _sourceText = "目标模板    " + ExtensionImpactReview.Source(target,
                        file => ExtensionImpactReview.Read(Path.Combine(path, file)), bytes, live);
                    if (_consumer == null || _consumer.Closed || _consumer.Candidate == null || _consumer.Target.id != target.id)
                        _sourceText += "\nP    未预览、未决或已失效";
                    else
                    {
                        var p = _consumer.Final();
                        _sourceText += "\nP    " + p.Digest.Substring(0, 12) + "    " + ExtensionImpactReview.Source(target,
                            file => p.Paths.Contains(file) ? p.Read(file) : null, bytes, live) +
                            "\n部署 Skill 预览    " + (string.IsNullOrEmpty(_consumer.Skills) ? "无差异" : _consumer.Skills);
                    }
                }
                catch (Exception ex) { _sourceText += "\n目标或 P 无法核对，请重新预览。" + ex.Message; }
            }
            GUILayout.Label(_sourceText, EditorStyles.wordWrappedMiniLabel);
            GUILayout.Label("以上为只读快照，仅比较扩展条件。模块驱动、适配器、文档身份及 Skill 安装须在目标重载后复核，不授予权限。", EditorStyles.wordWrappedMiniLabel);
        }
    }
}

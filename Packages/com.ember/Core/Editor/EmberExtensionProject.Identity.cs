using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Ember.UPMManager.Editor;
using UnityEditor;
using UnityEngine;

namespace Ember.Core.Editor
{
    public static partial class EmberExtensionProject
    {
        #region 内部参数
        private static readonly Dictionary<string, string> ContentHashes = new(StringComparer.Ordinal);
        public static string CurrentTemplateVersion => EmberProjectSetup.CurrentIdentity.Version;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static string[] BuiltinRoots(string id) => id switch
        {
            Core => new[] { "Core/Editor", "UPMManager/Editor" },
            FsmRuntime => new[] { "Core/Runtime" },
            FsmBlueprint => new[] { "Core/Editor", "Documentation~/manual/fsm-blueprint-access.md" },
            LevelRuntime => new[] { "LevelAuthoring/Runtime" },
            LevelAuthoring or LevelTrial or RoomGraph => new[] { "LevelAuthoring/Editor" },
            _ => Array.Empty<string>()
        };
        private static string ContentHash(EmberExtensionDefinition definition)
        {
            long generation = EmberEditorMetadataCache.Generation;
            if (_hashGeneration != generation) { ContentHashes.Clear(); _hashGeneration = generation; }
            if (ContentHashes.TryGetValue(definition.Id, out var hash)) return hash;
            ContentHashBuilds++;
            string root = PackageInfoRoot();
            var paths = definition.SourceRoots.Count > 0 ? definition.SourceRoots : BuiltinRoots(definition.Id);
            var text = new StringBuilder(definition.Id + "\n" + definition.ContractVersion + "\n" + definition.Compatibility
                + "\n" + string.Join("\n", definition.Dependencies));
            foreach (string relative in paths)
            {
                string path = Path.GetFullPath(Path.Combine(root, relative));
                if (!path.StartsWith(Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("扩展内容根必须位于 com.ember 包内。");
                // 缺失根也必须登记；否则失败快照可能在源码恢复后永久拒绝。
                EmberEditorMetadataCache.Track(path, Directory.Exists(path), true);
                string ancestor = Path.GetDirectoryName(path);
                while (!string.IsNullOrEmpty(ancestor))
                {
                    EmberEditorMetadataCache.Track(ancestor, true, true);
                    if (Directory.Exists(ancestor)) break;
                    ancestor = Path.GetDirectoryName(ancestor);
                }
                var files = Directory.Exists(path) ? Directory.GetFiles(path, "*", SearchOption.AllDirectories)
                    : File.Exists(path) ? new[] { path } : throw new FileNotFoundException("扩展内容根不存在：" + relative);
                if (Directory.Exists(path))
                {
                    EmberEditorMetadataCache.Track(path, true, true);
                    foreach (string directory in Directory.GetDirectories(path, "*", SearchOption.AllDirectories))
                        EmberEditorMetadataCache.Track(directory, true, true);
                }
                foreach (string file in files.Where(f => !f.EndsWith(".meta", StringComparison.Ordinal)).OrderBy(f => f, StringComparer.Ordinal))
                {
                    EmberEditorMetadataCache.Track(file, false, true);
                    using var algorithm = SHA256.Create();
                    byte[] bytes = File.ReadAllBytes(file);
                    if (new[] { ".cs", ".asmdef", ".asmref", ".json", ".md", ".uss", ".uxml", ".txt" }.Contains(Path.GetExtension(file).ToLowerInvariant()))
                        bytes = CanonicalSource(bytes);
                    text.Append('\n').Append(file.Substring(root.Length).Replace('\\', '/')).Append(':')
                        .Append(Convert.ToBase64String(algorithm.ComputeHash(bytes)));
                }
            }
            using var sha = SHA256.Create();
            hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text.ToString()))).Replace("-", "").ToLowerInvariant();
            ContentHashes[definition.Id] = hash; return hash;
        }
        private static string PackageInfoRoot() => EmberEditorMetadataCache.Package?.resolvedPath
            ?? throw new InvalidOperationException("无法定位 com.ember 包。");
        internal static byte[] CanonicalSource(byte[] bytes) => Encoding.UTF8.GetBytes(new UTF8Encoding(false, true).GetString(bytes)
            .TrimStart('\uFEFF').Replace("\r\n", "\n").Replace("\r", "\n"));
        private static string BindingProblem(string id, Configuration config)
        {
            var pending = new Stack<string>(); pending.Push(id);
            var visited = new HashSet<string>(StringComparer.Ordinal);
            while (pending.Count > 0)
            {
                string current = pending.Pop();
                if (!visited.Add(current) || !Definitions.TryGetValue(current, out var definition)) continue;
                var binding = config.bindings?.SingleOrDefault(x => x != null && x.id == current);
                if (binding == null || binding.contractVersion != definition.ContractVersion || binding.contentHash != ContentHash(definition))
                    return "扩展或传递依赖版本/hash 未签收或已变化：" + current;
                foreach (string dependency in definition.Dependencies) pending.Push(dependency);
            }
            return null;
        }
        internal static EmberExtensionResolution ResolveConfiguration(Configuration config, string templateId, string version)
            => EmberExtensionCatalog.Resolve(PrepareConfiguration(config, templateId, version), config.enabled);

        internal static EmberExtensionResolution ReviewSource(Configuration config, string templateId, string version) =>
            EmberExtensionCatalog.Resolve(PrepareConfiguration(config, templateId, version, true), config.enabled);

        private static EmberExtensionDefinition[] PrepareConfiguration(Configuration config, string templateId, string version, bool sourceOnly = false)
        {
            string reason = config.schemaVersion != 2 ? "旧扩展配置尚未签收版本/hash，请在项目中心检查并保存组合。"
                : (config.ownerTemplateId ?? "") != (templateId ?? "") || (config.ownerTemplateVersion ?? "") != (version ?? "")
                    ? "扩展配置与正式活动模板 ID/版本不一致。" : null;
            bool missingOwner = string.IsNullOrEmpty(templateId);
#if UNITY_INCLUDE_TESTS
            if (EmberExtensionTestScope.IsSample(config)) missingOwner = false;
#endif
            return All.Select(d =>
            {
                string stableProblem = d.Kind == EmberExtensionKind.Infrastructure ? null
                    : missingOwner ? "缺少有效的正式模板身份。" : reason ?? BindingProblem(d.Id, config);
                return new EmberExtensionDefinition(d.Id, d.DisplayName, d.Kind, d.Dependencies,
                d.Compatibility, () =>
                {
                    if (stableProblem != null) return stableProblem;
                    if (sourceOnly && d.CheckCompatibility != null && d.Id != Core)
                        return "自定义兼容条件待目标重载复核";
                    return d.CheckCompatibility?.Invoke();
                }, d.ContractVersion, d.SourceRoots);
            }).ToArray();
        }
        internal static EmberAISkillInstaller.ExtensionIdentity[] Identities(EmberExtensionResolution resolution) =>
            All.Where(d => resolution.IsEnabled(d.Id)).Select(d => new EmberAISkillInstaller.ExtensionIdentity
                { id = d.Id, contractVersion = d.ContractVersion, contentHash = ContentHash(d) }).ToArray();
        internal static string ReviewLoadBindings(TemplateInfo template)
        {
            string assets = EmberProjectSetup.GetTemplateAssetsPath(template.id);
            string defaults = Path.Combine(assets, "Game/Config/EmberExtensionDefaults.json");
            string project = "ProjectSettings/EmberExtensions." + template.id + ".json";
            return ReviewLoadBindings(template,
                File.Exists(defaults) ? Read(defaults) : null,
                File.Exists(project) ? Read(project) : null);
        }

        internal static string ReviewLoadBindings(TemplateInfo template, Configuration defaults, Configuration project)
        {
            // 本机覆盖不能证明存储模板的默认组合仍适用于其他工程。
            var issues = new List<string>();
            void Check(Configuration value, string label)
            {
                if (value == null) return;
                var review = ReviewSource(value, template.id, template.version);
                var unavailable = value.enabled.Where(id => !review.IsEnabled(id)).ToArray();
                if (unavailable.Length > 0)
                    issues.Add(label + "待核对 " + string.Join(", ", unavailable) + "\n" +
                        string.Join("\n", review.Problems.Values.Distinct()));
            }
            // 派生模板可保留祖先的默认文件，但不能继承其可选权限。项目覆盖必须精确归属。
            if (project != null && project.ownerTemplateId != template.id)
                throw new InvalidDataException($"本机项目组合归属与目标模板 {template.id} 不符。");
            Check(defaults, "模板默认组合");
            Check(project, "本机项目组合");
            if (issues.Count == 0) return "";
            return (project == null ? "加载后采用模板默认组合。" : "加载后采用本机项目组合。") +
                "请在项目中心的扩展组合页核对绑定，加载不会自动签收。\n" + string.Join("\n", issues);
        }

        internal static EmberAISkillInstaller.ExtensionIdentity[] SourceIdentities(string assets, string projectRoot, string id, string version)
        {
            string relative = EmberProjectSetup.IsEmbeddedPackage() ? "ProjectSettings/EmberExtensions." + id + ".json" : "ProjectSettings/EmberExtensions.json";
            string config = Path.Combine(projectRoot, relative);
            // A different consumer template never borrows the previous template's override.
            Configuration value = Ember.UPMManager.Editor.EmberTemplateFileSystem.File.Exists(config) ? Read(config) : null;
            if (value != null && value.ownerTemplateId != id)
            {
                if (EmberProjectSetup.IsEmbeddedPackage())
                    throw new InvalidDataException("目标模板的项目扩展配置归属不符：" + relative);
                value = null;
            }
            string defaults = Path.Combine(assets, "Game/Config/EmberExtensionDefaults.json");
            value ??= Ember.UPMManager.Editor.EmberTemplateFileSystem.File.Exists(defaults) ? Read(defaults) : new Configuration { ownerTemplateId = id, ownerTemplateVersion = version };
            return Identities(ResolveConfiguration(value, id, version));
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        /// <summary>窗口持有的只读身份；重新启用同一版本可恢复，升级后旧窗口草稿不会自动接管新版本。</summary>
        public static string CaptureScope(string id)
        {
            var resolution = EmberExtensionCatalog.Resolve(All, new[] { id });
            return (EmberFsmBlueprintAccess.CurrentTemplateId ?? "") + "@" + (CurrentTemplateVersion ?? "") + ":"
                + string.Join(";", Identities(resolution).Select(x => x.id + "@" + x.contractVersion + ":" + x.contentHash));
        }
        public static bool AllowsScope(string id, string scope) => IsEnabled(id) && scope == CaptureScope(id);
        /// <summary>创建待审阅的当前版本绑定；不写文件、不启用任何工具。</summary>
        public static Configuration CreateConfiguration(IEnumerable<string> enabled)
            => CreateConfiguration(enabled, EmberFsmBlueprintAccess.CurrentTemplateId, CurrentTemplateVersion);

        private static Configuration CreateConfiguration(IEnumerable<string> enabled, string owner, string version)
        {
            var roots = (enabled ?? Array.Empty<string>()).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToArray();
            var resolution = EmberExtensionCatalog.Resolve(All, roots);
            if (resolution.Problems.Count > 0) throw new InvalidOperationException(string.Join("\n", resolution.Problems.Values));
            return new Configuration { ownerTemplateId = owner, ownerTemplateVersion = version,
                enabled = roots, bindings = Identities(resolution) };
        }

        // 只重签明确选择了制作工具的模板。项目覆盖和其他模板不参与。
        internal static Configuration ReviewDefaults(Configuration source, string owner, string version, bool requireSigned)
        {
            if (source?.enabled == null) throw new InvalidDataException("模板扩展默认组合格式无效。");
            if (!source.enabled.Any(id => id == FsmBlueprint || id == LevelAuthoring || id == LevelTrial)) return null;
            if (source.schemaVersion != 2 || string.IsNullOrEmpty(owner) || source.ownerTemplateId != owner ||
                string.IsNullOrEmpty(version) || source.enabled.Any(string.IsNullOrWhiteSpace) ||
                source.enabled.Distinct(StringComparer.Ordinal).Count() != source.enabled.Length)
                throw new InvalidDataException("默认组合版本、模板身份或显式选择无效。");
            var target = CreateConfiguration(source.enabled, owner, version);
            var resolved = ResolveConfiguration(target, owner, version);
            if (resolved.Problems.Count != 0) throw new InvalidDataException(string.Join("\n", resolved.Problems.Values));
            if (requireSigned && JsonUtility.ToJson(source) != JsonUtility.ToJson(target))
                throw new InvalidDataException("请先在项目中心扩展页核对并签收作者默认组合，再普通保存。");
            return target;
        }
        public static EmberAISkillInstaller.ExtensionIdentity[] EnabledIdentities()
        { try { return Identities(Resolve()); } catch (Exception) { return Array.Empty<EmberAISkillInstaller.ExtensionIdentity>(); } }
        #endregion
    }
}

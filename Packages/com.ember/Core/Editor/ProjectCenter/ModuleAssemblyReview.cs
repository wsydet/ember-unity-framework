using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;
using Gate = Ember.UPMManager.Editor.EmberProjectOperationGate;
using Plans = Ember.Core.Editor.EmberProjectSetup.ConsumerPlanService;
using Reader = Ember.Core.Editor.ModuleDeclarationReader;

namespace Ember.Core.Editor
{
    /// <summary>编译观察只记录本会话事件。所有写步骤均由项目中心显式触发。</summary>
    [InitializeOnLoad]
    internal static class ModuleAssemblyReview
    {
        #region 内部参数
        private const string Root = "Library/Ember/ProjectCenter/Modules/";
        private const string Key = "Ember.ProjectCenter.Modules.";
        private static readonly string Domain = Guid.NewGuid().ToString("N");
        [Serializable] internal sealed class Edit
        {
            public string key, path, guid, diff, before, after, backup, previousMvid;
            public bool enabled;
            public int phase;
        }
        [Serializable] internal sealed class Ticket
        {
            public int schema = 2;
            public string outside;
            public string id, project, template, version, content, projection, input, output, domain, state, platform, identity, metadata;
            public Edit[] edits;
            internal string FileName => Root + id + "-" + state + ".json";
            internal string Summary => $"{template}  v{version}   ·   {state}   ·   {id}\n" +
                string.Join("\n", edits.Select(e => e.diff + "\n" + e.before + " → " + e.after));
        }
        private static readonly ModuleTicketStore Store = new(Root, Application.dataPath, Key, Domain);
        internal static string Pending => Store.Pending;
        internal static string Status => Store.Status;
        internal static string Block => Store.Block;
        private static string Platform => EditorUserBuildSettings.activeBuildTarget + "|" +
            string.Join(",", EditorUserBuildSettings.activeScriptCompilationDefines.OrderBy(x => x));
        #endregion

        #region 生命周期
        static ModuleAssemblyReview()
        {
            CompilationPipeline.compilationStarted += _ => Store.Started();
            CompilationPipeline.assemblyCompilationFinished += (path, messages) =>
            {
                if (Pending == "") return;
                var error = messages.FirstOrDefault(m => m.type == CompilerMessageType.Error);
                if (!string.IsNullOrEmpty(error.message)) Store.Failed(path + " · " + error.message);
            };
            CompilationPipeline.compilationFinished += _ => Store.Finished();
        }
        #endregion

        #region 外部方法
        internal static Dictionary<string, Type> Types()
        {
            var runtime = CompilationPipeline.GetAssemblies(AssembliesType.PlayerWithoutTestAssemblies)
                .Select(a => a.name).ToHashSet();
            string[] skipped = { "System", "Unity", "mscorlib", "netstandard", "Mono.", "Sirenix", "UniTask", "Cysharp", "TMPro", "Autodesk", "Coffee", "Feel", "YooAsset", "HybridCLR" };
            return TypeCache.GetTypesDerivedFrom<IEmberModule>()
            .Where(t => t.IsClass && !t.IsAbstract && !t.ContainsGenericParameters && runtime.Contains(t.Assembly.GetName().Name)
                && !skipped.Any(prefix => t.Assembly.GetName().Name.StartsWith(prefix, StringComparison.Ordinal)))
            .GroupBy(t => t.Assembly.GetName().Name + "/" + t.FullName).Where(g => g.Count() == 1)
            .ToDictionary(g => g.Key, g => g.Single());
        }

        internal static string Runtime(Type type)
        {
            if (!EditorApplication.isPlaying) return "未运行";
            if (type == null || !EmberModuleCollector.TryGetInstance(out var collector) || !collector.IsDiscovered) return "待发现";
            var entry = collector.DiscoveredModules.FirstOrDefault(x => x.Module.GetType() == type);
            return entry == null ? "未收集" : entry.IsActive ? "已激活" : "未激活";
        }

        internal static Ticket Prepare(Reader source, Dictionary<string, bool> delta, TemplateInfo template, Plans.Plan plan)
        {
            if (Pending != "" || delta.Count == 0) throw new IOException("请先核对待办或选择变化项。");
            var final = plan?.Final();
            if (final != null && new Reader(final.Paths, final.Read, template).Digest != source.Digest)
                throw new IOException("候选已变化，请重新预选。");
            var patch = source.Patch(delta);
            var types = Types();
            var ticket = new Ticket
            {
                id = plan?.Id ?? Guid.NewGuid().ToString("N"), project = Application.dataPath, template = template.id,
                version = template.version, content = template.contentHash, projection = final?.Digest, metadata = Metadata(template.id),
                platform = Platform, domain = Domain, state = final == null ? "本地待核" : "部署待核",
                outside = (final == null ? source : Reader.Disk(Application.dataPath, template)).OutsideDigest,
                identity = final == null ? Identity() : "", input = source.Digest, output = source.Fingerprint(patch),
                edits = delta.Select(pair =>
                {
                    var row = source.Rows[pair.Key];
                    return new Edit { key = row.Key, path = row.Path, enabled = pair.Value, guid = row.Guid, phase = row.Phase,
                        diff = row.Diff(pair.Value), before = row.Raw, after = Reader.Hash(patch[row.Path]),
                        backup = Convert.ToBase64String(Encoding.UTF8.GetBytes(row.Text)),
                        previousMvid = types.TryGetValue(row.Key, out var t) ? t.Module.ModuleVersionId.ToString() : "" };
                }).ToArray()
            };
            Store.Begin(ticket);
            return ticket;
        }

        internal static Ticket Load() => Store.Load();
        internal static void Forget() => Store.Forget();

        internal static void Request()
        {
            AssetDatabase.Refresh();
            CompilationPipeline.RequestScriptCompilation();
        }

        internal static bool Reloaded(string status, string original, string started, string current) =>
            status == "编译完成" && original != current && !string.IsNullOrEmpty(started) && started != current;

        internal static string Review(EmberSetupWindowContext context, string reviewedFile, bool commit, bool restore)
        {
            context.VerifyScope(EmberProjectSetup.IsEmbeddedPackage());
            var ticket = Load();
            if (ticket.FileName != reviewedFile) throw new IOException("待核清单已变化，请重新读取。");
            bool written = ticket.state == "已写待核";
            bool restored = ticket.state == "还原待核";
            Store.Require(ticket, commit, restore);
            CheckIdentity(ticket);
            if (!restore && EditorUtility.scriptCompilationFailed) throw new IOException("请先核对 Console 编译错误。");
            var template = EmberProjectSetup.GetCompatibleTemplates().Single(x => x.id == ticket.template);
            var current = Reader.Disk(Application.dataPath, template);
            VerifyInputs(ticket, current, null, RequireEditable);
            var types = Types();
            var assemblies = CompilationPipeline.GetAssemblies(AssembliesType.PlayerWithoutTestAssemblies);
            foreach (var e in ticket.edits)
            {
                var row = current.Rows[e.key];
                if (restore) continue;
                if (!types.TryGetValue(e.key, out var type)) throw new IOException(e.key + " · 类型缺失");
                var attr = type.GetCustomAttribute<EmberModuleAttribute>(false);
                var prop = type.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy);
                if (attr == null || attr.Phase != row.Phase || attr.Enabled != row.Enabled || prop?.GetGetMethod() == null ||
                    prop.PropertyType != type || prop.GetIndexParameters().Length != 0 ||
                    AssetDatabase.AssetPathToGUID("Assets/" + e.path) != e.guid ||
                    !assemblies.Any(a => a.name == row.Assembly && a.sourceFiles.Any(s =>
                        Path.GetFullPath(s) == Path.GetFullPath("Assets/" + e.path))) ||
                    written && type.Module.ModuleVersionId.ToString() == e.previousMvid)
                    throw new IOException(e.key + " · 编译输入、MVID 或特性不符。");
            }
            if (!commit)
            {
                string proof = string.Join("\n", ticket.edits.Select(e => e.key + "  MVID  " + types[e.key].Module.ModuleVersionId));
                if (!written && !restored) return "声明与编译特性一致。请再确认应用。\n" + proof;
                EmberExtensionProject.ValidateCurrent();
                var result = EmberExtensionProject.Resolve();
                var skills = EmberProjectSetup.PreviewExtensionSkills(EmberExtensionProject.Load());
                string report = "编译核对完成，运行激活待下次 Play。请运行项目校验。\n" +
                    proof + "\n" + string.Join("\n", result.Problems.Values) + "\nSkill 变化（扩展组合页另行确认）\n" +
                    (skills == null ? "无" : string.Join("\n", skills.Differences));
                Forget();
                return report;
            }

            var changes = restore ? ticket.edits.GroupBy(x => x.path).ToDictionary(g => g.Key, g => Convert.FromBase64String(g.First().backup))
                : current.Patch(ticket.edits.ToDictionary(x => x.key, x => x.enabled));
            if (current.Fingerprint(changes) != (restore ? ticket.input : ticket.output)) throw new IOException("差异复核失败。");
            string pending = Pending;
            string identity = Identity();
            var expected = ticket.edits.GroupBy(x => x.path).ToDictionary(g => g.Key, g => restore ? g.First().after : g.First().before);
            context.VerifyScope(EmberProjectSetup.IsEmbeddedPackage());
            // 在文件事务之前持久化预期结果和原字节；仅在事务成功后切换会话指针。
            var next = JsonUtility.FromJson<Ticket>(JsonUtility.ToJson(ticket));
            foreach (var e in next.edits)
                if (types.TryGetValue(e.key, out var type)) e.previousMvid = type.Module.ModuleVersionId.ToString();
            next.identity = identity;
            next.state = restore ? "还原待核" : "已写待核";
            Gate.Reserve(ticket.id);
            try
            {
                Gate.Enter(ticket.id);
                try
                {
                    Gate.ConfigureWriteGuard(() =>
                    {
                        try
                        {
                            if (pending != Pending || Load().id != ticket.id || Gate.Owner != ticket.id || Identity() != identity ||
                                EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating ||
                                !restore && EditorUtility.scriptCompilationFailed) throw new IOException("写前输入失效。");
                            CheckIdentity(ticket);
                            VerifyInputs(ticket, Reader.Disk(Application.dataPath, template), current, RequireEditable);
                        }
                        catch (Exception ex) { ex.Data["ModuleGuardRejected"] = true; throw; }
                    });
                    Store.Transition(ticket, next, () => Commit(Application.dataPath, changes, expected));
                }
                finally { Gate.Exit(); }
            }
            finally { Gate.Release(ticket.id); }
            Request();
            return next.state;
        }

        internal static void Commit(string assets, Dictionary<string, byte[]> changes, Dictionary<string, string> expected, Action<int> fault = null)
        {
            string stage = Root + Guid.NewGuid().ToString("N") + "~";
            EmberTemplateTransaction.ValidatePathLinks(stage);
            Directory.CreateDirectory(stage);
            var targets = new List<TemplateTransactionTarget>();
            foreach (var pair in changes)
            {
                string path = Path.GetFullPath(Path.Combine(assets, pair.Key));
                if (!pair.Key.StartsWith("Game/", StringComparison.Ordinal) || pair.Key.Contains("..") || pair.Key.Contains('\\')
                    || !pair.Key.EndsWith(".cs", StringComparison.Ordinal) || !path.StartsWith(Path.GetFullPath(assets) + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                    throw new IOException("路径无效。");
                EmberTemplateTransaction.ValidatePathLinks(path);
                if (Reader.Hash(File.ReadAllBytes(path)) != expected[pair.Key]) throw new IOException(path + " 原字节改变");
                string temp = Path.GetFullPath(Path.Combine(stage, targets.Count + ".cs"));
                File.WriteAllBytes(temp, pair.Value);
                targets.Add(new TemplateTransactionTarget(temp, path));
            }
            EmberTemplateTransaction.CommitPreparedTargets(targets, fault);
        }
        #endregion

        #region 内部方法
        private static string Identity()
        {
            string path = EmberProjectSetup.IsEmbeddedPackage() ? "Assets/Editor/EmberEditingTemplate.json" : "Assets/Editor/EmberDeployedTemplates.json";
            string record = Reader.Hash(File.ReadAllBytes(path));
            if (EmberProjectSetup.IsEmbeddedPackage()) return record;
            var nodes = EmberTemplateRawTree.Capture(EmberProjectSetup.DeploymentBaselinePath).Nodes;
            return record + "|" + Reader.Hash(Encoding.UTF8.GetBytes(string.Concat(nodes.Select(n => n.Key.Length + ":" + n.Key + n.Value))));
        }

        private static string Metadata(string id) => Reader.Hash(File.ReadAllBytes(Path.Combine(
            Path.GetDirectoryName(EmberProjectSetup.GetTemplateAssetsPath(id)), "template.json")));

        private static void CheckIdentity(Ticket t)
        {
            var id = EmberProjectSetup.CurrentIdentity;
            var current = EmberProjectSetup.GetCompatibleTemplates().Single(x => x.id == t.template);
            if (id.Id != t.template || id.Version != t.version || Platform != t.platform || current.version != t.version || Metadata(t.template) != t.metadata ||
                current.contentHash != t.content || !string.IsNullOrEmpty(t.identity) && Identity() != t.identity)
                throw new IOException("正式身份、模板或平台变化。");
            if (t.state == "本地待核" && (EmberProjectSetup.IsEmbeddedPackage() ?
                EmberProjectSetup.GetEditingTemplate()?.contentHash : EmberProjectSetup.GetActiveDeployedTemplate()?.contentHash) != t.content)
                throw new IOException("正式记录与模板 hash 不一致。");
            var receipt = Plans.Latest(Directory.GetCurrentDirectory());
            if (receipt?.Pending == true) throw new IOException("部署有未完成步骤。");
            if (!string.IsNullOrEmpty(t.projection) && (receipt == null || receipt.simulated || !receipt.Complete ||
                receipt.id != t.id || receipt.expected != t.projection || EmberProjectSetup.GetActiveDeployedTemplate()?.contentHash != t.content))
                throw new IOException("部署未提交或回执不匹配，禁止重放。");
            if (t.state == "部署待核") Plans.VerifySite(Directory.GetCurrentDirectory(), receipt);
        }

        private static void RequireEditable(Edit e, Reader.Declaration row)
        {
            string path = "Assets/" + e.path;
            var script = AssetDatabase.LoadAssetAtPath<MonoScript>(path);
            if (script == null || !AssetDatabase.IsOpenForEdit(path) || EditorUtility.IsDirty(script) ||
                new FileInfo(path).IsReadOnly || AssetDatabase.AssetPathToGUID(path) != e.guid ||
                CompilationPipeline.GetAssemblyNameFromScriptPath(path) != row.Assembly + ".dll")
                throw new IOException(path + " · 文件只读、未保存或 Unity 脚本映射已变化。");
        }

        // 初检和正式事务的最后写前守卫复用完全相同的声明检查。
        internal static void VerifyInputs(Ticket ticket, Reader fresh, Reader initial, Action<Edit, Reader.Declaration> editable)
        {
            bool written = ticket.state == "已写待核";
            string path = initial?.FirstChange(fresh);
            foreach (var e in ticket.edits)
            {
                if (!fresh.Rows.TryGetValue(e.key, out var row) || !row.Known || row.Reason != null ||
                    row.Key != e.key || row.Path != e.path || row.Guid != e.guid || row.Phase != e.phase ||
                    row.Raw != (written ? e.after : e.before) || row.Enabled != (written ? e.enabled : !e.enabled))
                    throw new IOException($"{e.path} · {e.key} 声明、程序集或可写资格变化 {row?.Reason} {path}");
                editable(e, row);
            }
            if (fresh.OutsideDigest != ticket.outside || fresh.Digest != (written ? ticket.output : ticket.input) || path != null)
                throw new IOException((fresh.OutsideDigest != ticket.outside ? "五根外编译输入" : "受管输入") +
                    "变化，请重新核对 " + path);
        }
        #endregion
    }
}

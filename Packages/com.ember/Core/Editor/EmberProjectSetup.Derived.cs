using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace Ember.Core.Editor
{
    public static partial class EmberProjectSetup
    {
        // 仅在派生子级第一次适配时，旧子自身没有示例场景。旧 GUID 必须来自当前直接父级封存。
        internal static (string path, string oldId, string newId)[] VerifiedExampleBindings(out string identity)
        {
            var editing = GetEditingTemplate() ?? throw new InvalidDataException("缺少编辑身份");
            var child = GetTemplates().Single(t => t.id == editing.templateId);
            RequireEditingSeal(child, editing.templateVersion, editing.contentHash);
            var parent = GetTemplates().Single(t => t.id == child.parentId);
            var sync = ComputeParentSyncPlan(child.id);
            if (!sync.IsEligible || sync.Status != TemplateSyncStatus.ParentChanged ||
                !string.IsNullOrEmpty(parent.parentId) && ComputeParentSyncPlan(parent.id).Status != TemplateSyncStatus.Synced)
                throw new InvalidDataException("须核对直接父级及上游封存");
            if (!string.IsNullOrEmpty(parent.parentId)) GuardDerivedStored(parent);
            var prior = VerifiedDerivedSeal(child);
            var incoming = VerifiedDerivedSeal(parent);
            var parentRoot = GetTemplateAssetsPath(parent.id);
            var snapshot = Path.Combine(Path.GetDirectoryName(GetTemplateAssetsPath(child.id)), "ParentSnapshot~", "Assets");
            var old = EmberTemplateBaseline.Capture(snapshot, new TemplateInfo
                { id = parent.id, version = child.parentVersion, contentHash = child.parentContentHash });
            RequireGuidRepairParent(child,parent,old,incoming);
            CheckDerivedDeclaration(parent, old, incoming, parentRoot,oldRoot:snapshot);
            EmberSceneMigration.CheckRetainedSource(parentRoot,parent,parent);
            CheckDerivedSource(parentRoot,parent);
            var candidate = DerivedProjection(child);
            // Bind 校验实际场景角色、配置、旧身份和工厂，不产生部署或封存记录。
            EmberSceneMigration.Bind(Application.dataPath, prior, candidate, new List<string>());
            CheckDerivedSource(Application.dataPath,child);
            EmberSceneMigration Read(string root) => JsonUtility.FromJson<EmberSceneMigration>(
                File.ReadAllText(Path.Combine(root,EmberSceneMigration.Manifest)));
            var source = Read(parentRoot);
            var local = Read(Application.dataPath);
            var live = EmberSceneModeService.Resolve().Proof;
            if (source.template != parent.id || local.template != child.id || local.project != live.ProjectId ||
                !source.example.SequenceEqual(local.example) || local.example.Length != 3 ||
                AssetDatabase.GetAssetPath(live.Config) != "Assets/" + local.config)
                throw new InvalidDataException("父子示例角色或配置不一致");
            var keys = new[] { "Main", "Gameplay", "Settings" };
            var allIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string Role(string group, int i, string path)
            {
                var role = live.Entries.Single(e => e.Key == group + "." + keys[i]);
                if (role.Path != "Assets/" + path || !allIds.Add(role.Guid) ||
                    ReadAssetGuid(role.Path + ".meta") != role.Guid ||
                    (group == "Production" && prior.files.Single(f => f.path == path).guid != role.Guid))
                    throw new InvalidDataException("场景角色与原件不匹配：" + path);
                return role.Guid;
            }
            for (int i = 0; i < keys.Length; i++) Role("Production",i,local.production[i]);
            var result = local.example.Select((path,i) =>
            {
                if (prior.files.Any(f => f.path == path || f.path == path + ".meta") ||
                    old.files.Any(f => f.path == path || f.path == path + ".meta"))
                    throw new InvalidDataException("旧基线已含示例：" + path);
                var parentId = incoming.files.Single(f => f.path == path).guid;
                if (!allIds.Add(parentId) || !string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath(parentId)))
                    throw new InvalidDataException("旧父 GUID 仍在使用：" + path);
                return ("Assets/" + path, parentId, Role("Example",i,path));
            }).ToArray();
            identity = EmberSceneModeService.Pack(JsonUtility.ToJson(editing),JsonUtility.ToJson(child),
                JsonUtility.ToJson(parent),old.treeHash,prior.treeHash,incoming.treeHash,candidate.treeHash);
            return result;
        }

        internal static void RequireEditingSeal(TemplateInfo child,string version,string hash)
        {
            if (string.IsNullOrEmpty(child.parentId) || child.version != version || child.contentHash != hash ||
                child.versionedContentHash != hash || child.migrations.Any(EmberSceneMigration.IsHandler))
                throw new InvalidDataException("须为旧子级封存的原始编辑身份");
        }

        internal static void RequireGuidRepairParent(TemplateInfo child,TemplateInfo parent,
            EmberTemplateBaselineManifest old,EmberTemplateBaselineManifest incoming)
        {
            if (child.parentId!=parent.id || old.templateId!=parent.id || incoming.templateId!=parent.id ||
                old.templateVersion!=child.parentVersion || old.treeHash!=child.parentContentHash ||
                incoming.templateVersion!=parent.version || incoming.treeHash!=parent.versionedContentHash ||
                incoming.treeHash!=parent.contentHash || incoming.treeHash==old.treeHash)
                throw new InvalidDataException("直接父级、旧父快照或新封存不一致");
        }

        static EmberTemplateBaselineManifest VerifiedDerivedSeal(TemplateInfo info)
        {
            var assets = GetTemplateAssetsPath(info.id);
            var seal = EmberTemplateBaseline.ReadSeal(Path.GetDirectoryName(assets), out var error);
            var actual = EmberTemplateBaseline.Capture(assets, info);
            RequireDerivedSeal(info, seal, actual, error);
            return actual;
        }

        internal static void RequireDerivedSeal(TemplateInfo info, EmberTemplateBaselineManifest seal,
            EmberTemplateBaselineManifest actual, string error)
        {
            string Key(EmberTemplateBaselineFile f) => EmberSceneModeService.Pack(f.path, f.hash, f.guid ?? "");
            if (seal == null || seal.templateId != info.id || seal.templateVersion != info.version ||
                seal.treeHash != info.versionedContentHash || seal.treeHash != info.contentHash ||
                actual.treeHash != seal.treeHash || seal.hashVersion != actual.hashVersion ||
                !seal.files.Select(Key).SequenceEqual(actual.files.Select(Key)) ||
                !seal.directories.SequenceEqual(actual.directories))
                throw new InvalidDataException("派生封存或实树不匹配：" + info.id + error);
        }

        static EmberTemplateBaselineManifest DerivedProjection(TemplateInfo child)
        {
            var manifest = new EmberTemplateBaselineManifest { templateId = child.id, hashVersion = EmberContentHash.CurrentVersion };
            foreach (var dir in BusinessDirectories)
            {
                string root = Path.Combine(Application.dataPath, dir);
                if (!Directory.Exists(root)) continue;
                EmberTemplateTransaction.ValidateDirectorySafety(root);
                manifest.directories.Add(dir);
                if (dir.Contains("/")) manifest.directories.Add(dir.Substring(0, dir.IndexOf('/')));
                manifest.directories.AddRange(Directory.GetDirectories(root, "*", SearchOption.AllDirectories)
                    .Select(path => Path.GetRelativePath(Application.dataPath,path).Replace('\\','/')));
                foreach (var file in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
                {
                    var path = Path.GetRelativePath(Application.dataPath, file).Replace('\\','/');
                    var meta = path.EndsWith(".meta", StringComparison.Ordinal) ? file : file + ".meta";
                    var bytes = ReadProjectTemplateBytes(file, path);
                    manifest.files.Add(new EmberTemplateBaselineFile { path = path,
                        guid = File.Exists(meta) ? ReadAssetGuid(meta) : null,
                        hash = EmberContentHash.ComputeFile(path, bytes, manifest.hashVersion) });
                }
            }
            EmberTemplateBaseline.CompleteDirectories(Application.dataPath, manifest);
            manifest.treeHash = EmberTemplateBaseline.ComputeManifestTree(manifest, manifest.hashVersion);
            return manifest;
        }

        internal static void DerivedChoices(EmberTemplateBaselineManifest snapshot, EmberTemplateBaselineManifest parent,
            EmberTemplateBaselineManifest child, EmberTemplateBaselineManifest candidate, EmberOperationChoice[] choices,
            List<EmberOperationDifference> changes, List<string> blockers)
        {
            var maps = new[] { snapshot, parent, child, candidate }.Select(m =>
                m.files.ToDictionary(f => f.path, StringComparer.Ordinal)).ToArray();
            var selected = (choices ?? Array.Empty<EmberOperationChoice>()).ToDictionary(c => c.path, StringComparer.Ordinal);
            foreach (var path in maps.SelectMany(m => m.Keys).Distinct().OrderBy(p => p, StringComparer.Ordinal))
            {
                var f = maps.Select(m => m.TryGetValue(path, out var item) ? item : null).ToArray();
                string Hash(int i) => f[i]?.hash;
                if (Hash(0) == Hash(1) && Hash(2) == Hash(3)) continue;
                var choice = Hash(3) == Hash(2) ? "keep" : Hash(3) == Hash(1) ? "parent" : "manual";
                bool conflict = Hash(0) != Hash(1) && Hash(0) != Hash(2) && Hash(1) != Hash(2);
                changes.Add(new EmberOperationDifference { path = path, kind = "derived", conflict = conflict,
                    oldHash = Hash(0), incomingHash = Hash(1), localHash = Hash(2), candidateHash = Hash(3),
                    oldGuid = f[0]?.guid, incomingGuid = f[1]?.guid, localGuid = f[2]?.guid, candidateGuid = f[3]?.guid,
                    choice = choice });
                if (!selected.TryGetValue(path, out var review) || review.choice != choice)
                    blockers.Add("review:" + path + "=" + choice);
                selected.Remove(path);
            }
            if (selected.Count > 0) blockers.Add("过期或多余的选择");
        }

        // 仅接受模板现有的显式注册语法，不执行用户提供的注册代码。
        static string SourceTokens(string text)
        {
            const string pattern = @"//[^\r\n]*|/\*[\s\S]*?\*/|@""(?:""""|[^""])*""|""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*'";
            return Regex.Replace(text,pattern,m => m.Value.StartsWith("/") ? " " : m.Value);
        }

        internal static void RequireDerivedFactory(EmberSceneMigration plan, IEnumerable<KeyValuePair<string,string>> scripts)
        {
            var calls = scripts.SelectMany(s =>
            {
                var tokens = SourceTokens(s.Value);
                var masked = Regex.Replace(tokens, @"@?""(?:""""|\\.|[^""\\])*""", " ");
                return Regex.Matches(masked, @"\bRegisterFactories(?:WithLegacy)?\s*\(")
                    .Cast<Match>().Select(m => (s.Key,tokens));
            }).ToArray();
            if (calls.Length != 1 || calls[0].Key != plan.factory)
                throw new InvalidDataException("必须仅有一个子级工厂注册入口");
            var code = Regex.Replace(calls[0].tokens, @"\s+", "");
            string legacy = "\"" + plan.LegacyId + "\"";
            var expected = "EmberSceneModeBootstrap.RegisterFactoriesWithLegacy(\"" + plan.template + "\",1,Create,";
            var register = "[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]privatestaticvoidRegister(){";
            if (code.Contains("#") || !(code.Contains(register + expected + legacy + ",CreateLegacy);}") ||
                code.Contains(register + expected + "LEGACY_ID,CreateLegacy);}") &&
                code.Contains("conststringLEGACY_ID=" + legacy + ";")))
                throw new InvalidDataException("工厂与子级旧身份不符");
        }

        internal static void RequireDerivedLauncher(string yaml, string id, string configGuid)
        {
            var component = Regex.Split(yaml.Replace("\r",""), @"(?m)^--- !u!")
                .SingleOrDefault(s => s.Contains("  m_Script: {fileID: 11500000, guid: d022a8ad038e1dd4393ca7c34fa37933, type: 3}"));
            if (component == null || !component.StartsWith("114 &",StringComparison.Ordinal) ||
                !component.Split('\n').Contains("  m_Enabled: 1"))
                throw new InvalidDataException("旧入口未绑定唯一启用的 GameLauncher");
            if (configGuid == null) return;
            foreach (var field in new[]{"_modeRequired: 1","_modeSchema: 1","_modeProject: " + id,
                "_modeConfig: {fileID: 11400000, guid: " + configGuid + ", type: 2}"})
                if (!component.Split('\n').Contains("  " + field)) throw new InvalidDataException("启动组件绑定无效：" + field);
        }

        internal static void RequireDerivedLegacy(string oldRoot, EmberSceneMigration plan)
        {
            var roles = new[]{"Main","Gameplay","Settings"};
            var states = new[]{"Init","Main","Gameplay","Settings"};
            if (plan.startup != "Game/Scenes/FrameworkScene.unity" ||
                !plan.production.SequenceEqual(roles.Select(r => "Game/Scenes/" + r + "Scene.unity")) ||
                !plan.states.SequenceEqual(states.Select(r => "Game/State/Game" + r + "State.cs")))
                throw new InvalidDataException("旧封存角色需独立映射，禁止重新指定");
            RequireDerivedLauncher(File.ReadAllText(Path.Combine(oldRoot,plan.startup)),plan.template,null);
            for (int i = 0; i < states.Length; i++)
            {
                var text = SourceTokens(File.ReadAllText(Path.Combine(oldRoot,plan.states[i])));
                if (!Regex.IsMatch(text, @"\bclass\s+Game" + states[i] + @"State\s*:\s*" + states[i] + @"State\b"))
                    throw new InvalidDataException("旧状态身份不匹配：" + states[i]);
                if (i == 3 && (plan.oldSettings != EmberSettingsPresentation.Popup || !IsLegacySettingsPopup(text)))
                    throw new InvalidDataException("不支持或无法证明旧设置入口，保留原件");
            }
        }

        internal static bool IsLegacySettingsPopup(string tokens)
        {
            if (Regex.IsMatch(tokens, @"\bOnSettingsEnter\s*\(object\s+args\)\s*\{\s*EUIManager\.Instance\.ShowPopup\(GamePages\.EUISettingPage,\s*args\);\s*\}"))
                return true;

            // 旧会话只控制暂停，弹窗必须无条件打开，退出时释放同一请求。
            const string pausedPopup =
                "classGameSettingsState:SettingsState{privatePlayerPauseRequest_worldPause;" +
                "protectedoverridevoidOnSettingsEnter(objectargs){" +
                "if(EmberModuleCollector.Instance.TryGetModule<PlayerModule>(outvarplayer)&&player.HasSession)" +
                "_worldPause=player.Pause();EUIManager.Instance.ShowPopup(GamePages.EUISettingPage,args);}" +
                "protectedoverridevoidOnSettingsExit(){_worldPause?.Dispose();_worldPause=null;" +
                "EUIManager.Instance.CloseAllPopups();}}";
            return !tokens.Contains("#") && !tokens.Contains("\"") && Regex.Replace(tokens, @"\s+", "").Contains(pausedPopup);
        }

        internal static void CheckDerivedDeclaration(TemplateInfo parent, EmberTemplateBaselineManifest old,
            EmberTemplateBaselineManifest incoming, string root, string retainedSnapshot = null,string oldRoot=null)
        {
            var declaration = parent.migrations.Single(EmberSceneMigration.IsHandler);
            if (!Regex.IsMatch(declaration.targetContentHash ?? "", "^[a-f0-9]{32}$") ||
                !Regex.IsMatch(declaration.structureSha256 ?? "", "^[A-F0-9]{64}$"))
                throw new InvalidDataException("父声明缺少目标和结构凭据");
            if (parent.id != old.templateId || parent.id != incoming.templateId ||
                parent.version != incoming.templateVersion || parent.contentHash != incoming.treeHash ||
                parent.versionedContentHash != incoming.treeHash || declaration.templateId != parent.id ||
                declaration.version != 1 || !IsForwardTemplatePatch(declaration.fromVersion,declaration.introducedIn))
                throw new InvalidDataException("父模板身份或迁移区间不匹配");
            if (retainedSnapshot != null)
            {
                // 快照没有历史 template.json。只接受仍直接锚定首次封存的更新，不能推断更远的历史。
                if (old.templateVersion != declaration.introducedIn || old.treeHash != declaration.targetContentHash ||
                    !IsForwardTemplatePatch(old.templateVersion,parent.version) ||
                    Version.Parse(parent.version).Build != Version.Parse(old.templateVersion).Build + 1 ||
                    !old.files.Select(f => (f.path,f.guid)).SequenceEqual(incoming.files.Select(f => (f.path,f.guid))))
                    throw new InvalidDataException("缺少可验证的父级历史封存或连续补丁区间");
                EmberSceneMigration.CheckRetainedSource(retainedSnapshot,parent,parent);
                return;
            }
            if (declaration.introducedIn != parent.version)
                throw new InvalidDataException("首次适配必须直接命中父级首次封存，禁止跨版本");
            if (declaration.targetContentHash != incoming.treeHash)
                throw new InvalidDataException("父声明与本次封存不符");
            if (old.treeHash == incoming.treeHash) throw new InvalidDataException("父内容未变化");
            if (old.treeHash != declaration.fromSealHash || old.templateVersion != declaration.fromVersion)
                throw new InvalidDataException("旧父基线与首次声明区间不符");
            var expected = EmberSceneMigration.Bind(root,old,incoming,new List<string>());
            if (expected.structureSha256!=declaration.structureSha256 && !string.IsNullOrEmpty(parent.parentId) && oldRoot!=null)
                expected=EmberSceneMigration.BindDerived(root,oldRoot,SnapshotRoot(parent),parent,old,incoming,out _,out _);
            EmberSceneMigration.RequireDeclaration(expected,JsonUtility.ToJson(declaration));
        }
        static void CheckDerivedSource(string root, TemplateInfo info)
        {
            var plan = JsonUtility.FromJson<EmberSceneMigration>(File.ReadAllText(Path.Combine(root, EmberSceneMigration.Manifest)));
            RequireDerivedLauncher(File.ReadAllText(Path.Combine(root,plan.startup)),plan.template,
                ReadAssetGuid(Path.Combine(root,plan.config) + ".meta"));
            RequireDerivedFactory(plan, Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories)
                .Select(p => new KeyValuePair<string,string>(Path.GetRelativePath(root,p).Replace('\\','/'), File.ReadAllText(p))));
            if (root == Application.dataPath)
            {
                if (!EmberSceneModeService.Declared || EmberBuildSceneRegistry.ResolveBootstrap() != "Assets/" + plan.startup ||
                    AssetDatabase.FindAssets("t:EmberSceneModeConfig", new[] { "Assets" }).Select(AssetDatabase.GUIDToAssetPath)
                        .Single() != "Assets/" + plan.config)
                    throw new InvalidDataException("请核准唯一子配置、启动器和场景清单");
                EmberSceneModeService.Resolve().Check();
            }
        }

        internal static TemplateInfo PreviewDerived(TemplateInfo child, EmberOperationParameters parameters,
            List<EmberOperationDifference> changes, List<string> blockers, EmberOperationResult result)
        {
            if (string.IsNullOrEmpty(child.parentId) || parameters.bumpField != 2 ||
                parameters.versionPolicy != "seal_changed" || !string.IsNullOrEmpty(parameters.targetVersion))
                throw new InvalidOperationException("只接受派生模板的下一补丁");
            var plan = ComputeParentSyncPlan(child.id);
            if (plan.Status == TemplateSyncStatus.Synced && child.migrations.Any(EmberSceneMigration.IsHandler))
            {
                GuardDerivedStored(child);
                return null;
            }
            if (!plan.IsEligible || plan.Status != TemplateSyncStatus.ParentChanged || plan.ParentContentHash == plan.SnapshotContentHash)
                throw new InvalidOperationException(plan.Error ?? "须有真实父内容更新，纯指针用 parent_sync");
            var parent = GetTemplates().Single(t => t.id == child.parentId);
            if (!string.IsNullOrEmpty(parent.parentId) && ComputeParentSyncPlan(parent.id).Status != TemplateSyncStatus.Synced)
                throw new InvalidDataException("请先核对直接父级的上游基线");
            if (!string.IsNullOrEmpty(parent.parentId)) GuardDerivedStored(parent);
            var prior = VerifiedDerivedSeal(child);
            var incoming = VerifiedDerivedSeal(parent);
            var parentAssets = GetTemplateAssetsPath(parent.id);
            EmberSceneMigration.CheckRetainedSource(parentAssets, parent, parent);
            CheckDerivedSource(parentAssets, parent);
            var snapshot = Path.Combine(Path.GetDirectoryName(GetTemplateAssetsPath(child.id)), "ParentSnapshot~", "Assets");
            var old = EmberTemplateBaseline.Capture(snapshot, new TemplateInfo { id = parent.id, version = child.parentVersion, contentHash = child.parentContentHash });
            CheckDerivedDeclaration(parent,old,incoming,parentAssets,
                child.migrations.Any(EmberSceneMigration.IsHandler) ? snapshot : null,snapshot);
            bool editing = GetEditingTemplate()?.templateId == child.id;
            var candidate = editing ? DerivedProjection(child) : prior;
            DerivedChoices(old, incoming, prior, candidate, parameters.choices, changes, blockers);
            if (!editing) { blockers.Add("请加载旧子级并在作者副本完成适配"); return null; }
            EnsureEditingCopyCanSave(child);
            if (!File.Exists(Path.Combine(Application.dataPath, EmberSceneMigration.Manifest)))
            { blockers.Add("请完成子级独立清单"); return null; }
            var updated = EmberTemplateInheritanceEngine.Clone(child);
            updated.parentVersion = parent.version;
            updated.parentContentHash = parent.contentHash;
            updated.frameworkVersion = parent.frameworkVersion;
            updated.contentHash = candidate.treeHash;
            bool changed = child.contentHash != candidate.treeHash;
            if (changed) updated = EmberTemplateInheritanceEngine.BuildBumpedMetadata(updated, 2);
            CheckSignedDefaults(Application.dataPath, updated);
            candidate.templateVersion = updated.version;
            if (!child.migrations.Any(EmberSceneMigration.IsHandler))
            {
                var declaration = EmberSceneMigration.BindDerived(Application.dataPath,GetTemplateAssetsPath(child.id),
                    parentAssets,updated,prior,candidate,out var relocated,out var evidence);
                if (relocated!=null)
                    changes.Add(new EmberOperationDifference { path=relocated,kind="scene_relocation",choice=evidence });
                RequireDerivedLegacy(GetTemplateAssetsPath(child.id),JsonUtility.FromJson<EmberSceneMigration>(
                    File.ReadAllText(Path.Combine(Application.dataPath,EmberSceneMigration.Manifest))));
                result.detailJson = JsonUtility.ToJson(declaration);
                if (string.IsNullOrEmpty(parameters.sceneMigrationJson)) blockers.Add("请审核并提交子级声明");
                else EmberSceneMigration.RequireDeclaration(declaration, parameters.sceneMigrationJson);
                updated.migrations.Add(declaration);
                EmberSceneMigration.GuardFirstDerived(parent,child,updated,prior,candidate,Application.dataPath,
                    GetTemplateAssetsPath(child.id),parentAssets);
            }
            else
            {
                if (!string.IsNullOrEmpty(parameters.sceneMigrationJson) ||
                    !prior.files.Select(f => (f.path,f.guid)).SequenceEqual(candidate.files.OrderBy(f => f.path,StringComparer.Ordinal).Select(f => (f.path,f.guid))))
                    throw new InvalidDataException("后续同步不得改变声明、结构或 GUID");
                EmberSceneMigration.CheckRetainedSource(Application.dataPath, child, updated);
                EmberSceneMigration.GuardParent(parent, child, updated, prior, candidate, Application.dataPath);
            }
            CheckDerivedSource(Application.dataPath, updated);
            foreach (var p in new[] { "ParentSnapshot~/Assets", "template.json", "seal-manifest.json", "Assets/Editor/EmberEditingTemplate.json" })
                changes.Add(new EmberOperationDifference { path = p, kind = "derived_commit" });
            return updated;
        }

        internal static string[] DerivedTargets(string id)
        {
            var assets = GetTemplateAssetsPath(id);
            var root = Path.GetDirectoryName(assets);
            return new[] { assets, Path.Combine(root, "ParentSnapshot~", "Assets"), Path.Combine(root, "template.json"),
                Path.Combine(root, "seal-manifest.json"), ToFullPath(EditingRecordPath) };
        }

        internal static string CommitDerived(TemplateInfo child, EmberOperationParameters parameters, string[] fontProofs)
        {
            EnsureTemplateDevelopmentAllowed();
            TemplateInfo Recheck()
            {
                var blockers = new List<string>();
                var current = PreviewDerived(child, parameters, new List<EmberOperationDifference>(), blockers, new EmberOperationResult());
                if (current == null || blockers.Count != 0) throw new InvalidOperationException("适配计划已失效");
                return current;
            }
            var next = Recheck();
            var paths = DerivedTargets(child.id);
            var root = Path.GetDirectoryName(paths[0]);
            string token = Guid.NewGuid().ToString("N");
            var stage = Path.Combine(Path.GetDirectoryName(root), ".adapt-" + token + "~");
            var originals = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Library", "EmberDerived", token));
            EmberDerivedFontGuard.VerifyTargets(paths, stage, originals);
            EmberProjectOperationService.VerifyDerivedDirty(child.id, fontProofs);
            var staged = paths.Select((_,i) => Path.Combine(stage,i.ToString())).ToArray();
            var options = EmberTemplateCommitOptions.ForConsumerReplacement(stage,2);
            try
            {
                EmberTemplateTransaction.ValidatePathLinks(originals);
                Directory.CreateDirectory(originals);
                for (int i = 0; i < paths.Length; i++)
                {
                    var dest = Path.Combine(originals,i.ToString());
                    if (i < 2) EmberTemplateTransaction.CopyDirectory(paths[i],dest);
                    else File.Copy(paths[i],dest);
                    EmberTemplateRawTree.Capture(paths[i]).Verify(dest);
                }
                EmberProjectOperationService.VerifyDerivedDirty(child.id, fontProofs, Path.Combine(originals, "0"));
                CopyProjectBusinessLayer(Path.GetDirectoryName(Application.dataPath),staged[0]);
                Ember.UPMManager.Editor.EmberAISkillInstaller.ValidateTemplateSkillSource(staged[0]);
                EmberTemplateTransaction.CopyDirectory(GetTemplateAssetsPath(child.parentId),staged[1]);
                void Verify(int index,string path)
                {
                    if (!EmberTemplateInheritanceEngine.TryValidateTemplateAssets(path,out var hash,out var error) ||
                        hash != (index == 0 ? next.contentHash : next.parentContentHash))
                        throw new IOException("适配树验证失败：" + error);
                }
                Verify(0,staged[0]);
                Verify(1,staged[1]);
                if (!child.migrations.Any(EmberSceneMigration.IsHandler))
                    EmberSceneMigration.GuardFirstDerived(GetTemplates().Single(t=>t.id==child.parentId),child,next,
                        VerifiedDerivedSeal(child),EmberTemplateBaseline.Capture(staged[0],next),
                        staged[0],paths[0],staged[1]);
                EmberSceneMigration.CheckRetainedSource(staged[0],next,next);
                CheckDerivedSource(staged[0],next);
                EmberTemplateTransaction.WriteTemplateJson(staged[2],next);
                EmberTemplateBaseline.WriteSealFile(staged[3], EmberTemplateBaseline.Capture(staged[0],next));
                EmberTemplateTransaction.WriteJson(staged[4],CreateEditingRecord(next));
                options.ValidateData = Verify;
                var expected = staged.Select(EmberTemplateRawTree.Capture).ToArray();
                File.WriteAllLines(Path.Combine(originals,"destinations.txt"),paths);
                File.WriteAllLines(Path.Combine(originals,"expected.txt"),expected.SelectMany((tree,i) =>
                    tree.Nodes.Select(n => i + "\t" + n.Key + "\t" + n.Value)));
                AssetDatabase.DisallowAutoRefresh();
                try
                {
                    EmberTemplateTransaction.CommitPreparedTargets(paths.Select((path,i) =>
                        new TemplateTransactionTarget(staged[i],path)).ToArray(),options:options,beforeWrite:() =>
                        {
                            Ember.UPMManager.Editor.EmberProjectOperationGate.ValidateWriteInputs();
                            if (JsonUtility.ToJson(next) != JsonUtility.ToJson(Recheck()))
                                throw new IOException("提交前派生输入漂移");
                            for (int i = 0; i < paths.Length; i++)
                            {
                                expected[i].Verify(staged[i]);
                                EmberTemplateRawTree.Capture(paths[i]).Verify(Path.Combine(originals,i.ToString()));
                            }
                            EmberDerivedFontGuard.VerifyTargets(paths, stage, originals);
                            EmberProjectOperationService.VerifyDerivedDirty(child.id, fontProofs, Path.Combine(originals, "0"), staged[0]);
                        });
                }
                finally { AssetDatabase.AllowAutoRefresh(); }
                return originals;
            }
            catch (Exception error) { error.Data["EmberDerivedOriginals"] = originals; throw; }
            finally { if (!options.RetainStage) TryCleanTransactionPath(stage); }
        }
    }
}

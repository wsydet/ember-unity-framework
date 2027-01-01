using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ember.Core.Editor
{
    [Serializable]
    internal sealed class LegacySceneProtection
    {
        public string[] paths, hashes;
        public EmberLegacyGameplay[] gameplay;
        public string legacy, project, profile;
        public EmberSettingsPresentation presentation;
        [NonSerialized] internal string context;

        internal static string Profile()
        {
            var p=UnityEditor.Build.Profile.BuildProfile.GetActiveBuildProfile();
            if (!p) return "none";
            var path=AssetDatabase.GetAssetPath(p);
            if (string.IsNullOrEmpty(path) || EditorUtility.IsDirty(p))
                throw new InvalidOperationException("请先保存独立 Profile");
            return EmberSceneModeService.Pack(path,AssetDatabase.AssetPathToGUID(path),
                EmberSceneMigration.FactoryDigest(path),p.overrideGlobalScenes.ToString(),
                p.overrideGlobalScenes?EmberSceneModeService.Rows(p.scenes):"");
        }

        internal static LegacySceneProtection Capture(EmberSceneMigration plan,string root)
        {
            var files=plan.production.SelectMany(p=>new[]{p,p+".meta"}).ToArray();
            if (files.Length!=6 || files.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=6)
                throw new InvalidDataException("旧业务场景路径不唯一");
            files = files.Concat(plan.LevelPaths().SelectMany(p=>new[]{p,p+".meta"})).ToArray();
            var result=new LegacySceneProtection
            {
                gameplay=plan.levels.Select(l=>l.permit).ToArray(),
                paths=files,hashes=files.Select(p=>EmberSceneMigration.FactoryDigest(Path.Combine(root,p))).ToArray(),
                legacy=plan.LegacyId,project=plan.project,presentation=plan.oldSettings,
                profile=Profile(),context=EmberSceneModeService.Context()
            };
            result.Verify(root);
            return result;
        }

        internal void Verify(string assets)
        {
            if (profile!=Profile() || paths==null || paths.Length<6 || paths.Length%2!=0 || hashes?.Length!=paths.Length ||
                paths.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=paths.Length)
                throw new IOException("旧业务保护凭据或 Profile 已变化");
            for(int i=0;i<paths.Length;i++)
            {
                var path=Path.Combine(assets,paths[i]);
                EmberTemplateTransaction.ValidatePathLinks(path);
                if (!File.Exists(path) || EmberSceneMigration.FactoryDigest(path)!=hashes[i])
                    throw new IOException("受保护的本地正式场景或 meta 已变化："+paths[i]);
            }
        }

        internal void RequireRecord(DeployedTemplateRecord active)
        {
            if (active==null || !active.sceneUpgrade || active.sceneSchema!=1 ||
                active.sceneLegacyId!=legacy || active.sceneProject!=project || active.sceneLegacySettings!=presentation ||
                !(gameplay ?? Array.Empty<EmberLegacyGameplay>()).SequenceEqual(active.sceneLegacyGameplay ?? Array.Empty<EmberLegacyGameplay>()))
                throw new IOException("旧业务身份或设置未保留");
        }

        internal void GuardTargets(string assets,System.Collections.Generic.IEnumerable<string> targets)
        {
            foreach(var item in targets)
            {
                var target=Path.GetFullPath(item).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
                foreach(var file in paths)
                {
                    var full=Path.GetFullPath(Path.Combine(assets,file));
                    if (full.Equals(target,StringComparison.OrdinalIgnoreCase) ||
                        full.StartsWith(target+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase) ||
                        target.StartsWith(full+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                        throw new IOException("事务目标覆盖本地正式场景或其父目录："+item);
                }
            }
        }

        internal void RequireChoices(System.Collections.Generic.IDictionary<string,TemplateConflictChoice> choices)
        {
            if (choices==null) return;
            foreach(var pair in choices)
                if (pair.Value!=TemplateConflictChoice.KeepChild && paths.Any(p=>
                    p.Equals(pair.Key,StringComparison.OrdinalIgnoreCase) ||
                    p.StartsWith(pair.Key+"/",StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException("旧版正式场景及 meta 已锁定为保留本地："+pair.Key);
        }

        internal void Lock(System.Collections.Generic.List<TemplateChange> changes,string old,string incoming,string local)
        {
            foreach(var path in paths.Where(p=>!p.EndsWith(".meta",StringComparison.Ordinal)))
            {
                var unit=new[]{path,path+".meta"};
                foreach(var change in changes.ToArray())
                {
                    if (change.UnitKind==TemplateChangeUnitKind.PathTypeConflict &&
                        unit.Any(p=>p==change.UnitPath || p.StartsWith(change.UnitPath+"/",StringComparison.Ordinal)))
                        throw new InvalidDataException("旧业务路径类型冲突："+change.UnitPath);
                    if (change.UnitPath!=path && !change.Files.Any(f=>unit.Contains(f.RelativePath))) continue;
                    if (change.UnitPath!=path || change.Files.Any(f=>!unit.Contains(f.RelativePath)))
                        throw new InvalidDataException("旧业务变更单元跨越保护范围："+path);
                    changes.Remove(change);
                }
                if (Array.IndexOf(paths,path)>=6 && unit.All(p=>!File.Exists(Path.Combine(old,p)) && !File.Exists(Path.Combine(incoming,p))))
                    continue; // 仅本地登记，项目保护清单仍逐文件验证
                string GuidAt(string root)=>EmberProjectSetup.ReadAssetGuid(Path.Combine(root,path+".meta"));
                var guid=GuidAt(old);
                if (string.IsNullOrEmpty(guid) || GuidAt(local)!=guid || GuidAt(incoming)!=guid)
                    throw new InvalidDataException("旧业务 GUID 不一致："+path);
                string Hash(string root,string p)=>EmberContentHash.ComputeFile(p,
                    File.ReadAllBytes(Path.Combine(root,p)),EmberContentHash.CurrentVersion);
                changes.Add(new TemplateChange(path,TemplateChangeUnitKind.Asset,TemplateChangeKind.KeepLegacyScene,
                    TemplateConflictChoice.KeepChild,unit.Select(p=>new TemplateFileChange(p,
                        Hash(old,p),Hash(incoming,p),Hash(local,p),guid,guid,guid)).ToList()));
            }
        }
    }

    // 模板提供相对 Assets 的明确角色映射。旧场景及状态始终留在原路径。
    [Serializable]
    internal sealed class EmberSceneMigration
    {
        internal const string Manifest = "Game/Config/EmberSceneMigration.json";
        public string project, template, startup, config, factory;
        public string[] example, production, states;
        public EmberSettingsPresentation oldSettings;
        public string legacyVersion, legacyContentHash, legacyFactorySha256;
        [NonSerialized] internal DeployedTemplateRecord priorDeployment;
        [NonSerialized] internal TemplateInfo nextDeployment;
        [NonSerialized] internal string priorAssets;
        internal string LegacyId => template + "/" + legacyVersion + "/" + legacyContentHash;

        internal void RequireLegacy(string version,string contentHash,string factoryDigest)
        {
            if (string.IsNullOrWhiteSpace(legacyVersion) || string.IsNullOrWhiteSpace(legacyContentHash) ||
                legacyVersion != version || legacyContentHash != contentHash ||
                oldSettings != EmberSettingsPresentation.Popup && oldSettings != EmberSettingsPresentation.Additive ||
                legacyFactorySha256?.Length != 64 || !string.Equals(legacyFactorySha256,factoryDigest,StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("待迁移：旧业务版本、原稿、设置或专属工厂未获匹配，保留原项目");
        }

        internal static void CheckIdentity(DeployedTemplateRecord record,EmberSceneModeConfig config)
        {
            if (record.sceneUpgrade != !string.IsNullOrEmpty(record.sceneLegacyId) ||
                !record.sceneUpgrade && record.sceneLegacyGameplay?.Length>0 ||
                record.sceneUpgrade && (!record.sceneLegacyId.StartsWith(record.templateId+"/",StringComparison.Ordinal) ||
                    record.sceneLegacySettings != config.Production.Presentation))
                throw new InvalidOperationException("旧业务身份或设置已变化，请核对原部署记录");
        }

        internal static string FactoryDigest(string path)
        {
            using var sha = System.Security.Cryptography.SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","");
        }
        internal static void GuardParent(bool contentChanged, bool bump, params string[] roots)
        {
            if ((contentChanged || bump) && roots.Any(root => Involved(root, null)))
                throw new InvalidOperationException("EMB-2113 派生模板须先独立适配角色、工厂和旧业务身份，禁止父同步升版。");
        }

        // 仅供派生候选认证。普通父同步始终使用上面的拒绝分支。
        internal static void GuardParent(TemplateInfo parent, TemplateInfo child, TemplateInfo updated,
            EmberTemplateBaselineManifest prior, EmberTemplateBaselineManifest candidate, string source)
            => GuardRoles(parent,child,updated,prior,candidate,source,null);

        private static void GuardRoles(TemplateInfo parent,TemplateInfo child,TemplateInfo updated,
            EmberTemplateBaselineManifest prior,EmberTemplateBaselineManifest candidate,string source,string relocated)
        {
            if (parent.id != child.parentId || updated.id != child.id || updated.parentId != parent.id ||
                updated.parentVersion != parent.version || updated.parentContentHash != parent.contentHash ||
                parent.contentHash != parent.versionedContentHash || prior.templateId != child.id ||
                prior.treeHash != child.versionedContentHash || child.contentHash != prior.treeHash ||
                candidate.templateId != child.id || candidate.treeHash != updated.versionedContentHash ||
                updated.contentHash != candidate.treeHash || updated.version != candidate.templateVersion ||
                prior.templateVersion != child.version)
                throw new InvalidDataException("派生候选与父子封存身份不符");
            var plan = JsonUtility.FromJson<EmberSceneMigration>(File.ReadAllText(Path.Combine(source, Manifest)));
            var files = candidate.files.ToDictionary(f => f.path, StringComparer.Ordinal);
            foreach (var entry in prior.files)
                if (!files.TryGetValue(entry.path, out var next) || next.guid != entry.guid ||
                    (plan.production.Contains(entry.path) && entry.path!=relocated ||
                        entry.path.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                    && entry.hash != next.hash)
                    throw new InvalidDataException("不得替换旧业务场景、资源身份或 meta：" + entry.path);
            CheckRetainedSource(source, updated, updated);
        }

        internal static bool IsHandler(TemplateMigrationDeclaration item) =>
            item?.id == typeof(EmberSceneMigration).FullName;

        internal static bool Involved(string source, TemplateInfo template) =>
            template?.migrations?.Any(IsHandler) == true || File.Exists(Path.Combine(source, Manifest)) ||
            File.Exists(Path.Combine(source, "Game/Config/EmberSceneModeConfig.asset"));

        internal static void RequireDeclaration(TemplateMigrationDeclaration expected, string json)
        {
            if (string.IsNullOrWhiteSpace(json) ||
                JsonUtility.ToJson(JsonUtility.FromJson<TemplateMigrationDeclaration>(json)) != JsonUtility.ToJson(expected))
                throw new InvalidDataException("缺少或不匹配的场景迁移声明。");
        }

        internal static void CheckRetainedSource(string source, TemplateInfo original, TemplateInfo updated)
        {
            var prior = original.migrations.Single(IsHandler);
            var declaration = updated.migrations.Single(IsHandler);
            string file = Path.Combine(source, Manifest);
            if (JsonUtility.ToJson(prior) != JsonUtility.ToJson(declaration) || declaration.version != 1 ||
                declaration.templateId != updated.id || declaration.manifestSha256 != FactoryDigest(file) ||
                !EmberProjectSetup.IsForwardTemplatePatch(declaration.fromVersion, declaration.introducedIn) ||
                Version.Parse(declaration.introducedIn) > Version.Parse(original.version))
                throw new InvalidDataException("场景迁移历史声明或原始映射不一致。");
            var plan = JsonUtility.FromJson<EmberSceneMigration>(File.ReadAllText(file));
            if (plan.template != updated.id || plan.project != updated.id ||
                plan.production?.Length != 3 || plan.example?.Length != 3 || plan.states?.Length != 4)
                throw new InvalidDataException("已接入模板身份或角色不一致。");
            plan.Check(source, null);
            var factory = FactoryDigest(Path.Combine(source, plan.factory));
            plan.RequireLegacy(declaration.fromVersion, declaration.fromSealHash, factory);
            if (declaration.factorySha256 != factory)
                throw new InvalidDataException("旧业务工厂与历史声明不一致。");
        }

        internal static TemplateMigrationDeclaration Bind(string source, EmberTemplateBaselineManifest prior,
            EmberTemplateBaselineManifest current, System.Collections.Generic.List<string> changes)
            => BindCore(source,prior,current,changes,null);

        private static TemplateMigrationDeclaration BindCore(string source, EmberTemplateBaselineManifest prior,
            EmberTemplateBaselineManifest current, System.Collections.Generic.List<string> changes,string evidence)
        {
            var path = Path.Combine(source, Manifest);
            var plan = JsonUtility.FromJson<EmberSceneMigration>(File.ReadAllText(path));
            if (plan == null || plan.template != current.templateId || prior.templateId != plan.template ||
                plan.project != plan.template || plan.production?.Length != 3 || plan.example?.Length != 3 ||
                plan.states?.Length != 4)
                throw new InvalidDataException("项目、模板或角色数量不匹配。");
            plan.Check(source, null);
            var factoryHash = FactoryDigest(Path.Combine(source, plan.factory));
            plan.RequireLegacy(prior.templateVersion, prior.treeHash, factoryHash);
            var old = prior.files.ToDictionary(f => f.path, StringComparer.OrdinalIgnoreCase);
            var next = current.files.ToDictionary(f => f.path, StringComparer.OrdinalIgnoreCase);
            foreach (var entry in old.Values)
                if (!next.TryGetValue(entry.path, out var file) || file.path != entry.path || file.guid != entry.guid ||
                    entry.path.EndsWith(".meta", StringComparison.OrdinalIgnoreCase) && entry.hash != file.hash)
                    throw new InvalidDataException("原路径或 GUID 不匹配：" + entry.path);
            foreach (var role in plan.production.Concat(plan.states).Append(plan.startup))
                if (!old.ContainsKey(role) || !old.ContainsKey(role + ".meta"))
                    throw new InvalidDataException("原角色缺失：" + role);
            foreach (var role in plan.example.Append(plan.config).Append(plan.factory).Append(Manifest))
                if (old.ContainsKey(role) || old.ContainsKey(role + ".meta"))
                    throw new InvalidDataException("新角色已占用：" + role);
            changes.Clear();
            var encoded = new System.Text.StringBuilder();
            foreach (var entry in current.files.OrderBy(f => f.path, StringComparer.Ordinal))
            {
                if (old.ContainsKey(entry.path)) continue;
                changes.Add("新增：" + entry.path + " " + entry.guid);
                encoded.Append(EmberSceneModeService.Pack("add", entry.path, "", entry.guid));
            }
            if (evidence!=null) encoded.Append(evidence);
            using var sha = System.Security.Cryptography.SHA256.Create();
            return new TemplateMigrationDeclaration
            {
                id = typeof(EmberSceneMigration).FullName, version = 1,
                templateId = plan.template, fromVersion = prior.templateVersion, fromSealHash = prior.treeHash,
                introducedIn = current.templateVersion, targetContentHash = current.treeHash,
                structureSha256 = BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(encoded.ToString()))).Replace("-", ""),
                manifestSha256 = FactoryDigest(path), factorySha256 = factoryHash
            };
        }

        // 证据仅从可信旧封存/部署基线、直接父级和当前候选的实物重建。普通 Bind 保持旧编码。
        internal static string RelocationEvidence(EmberSceneMigration local,EmberSceneMigration parent,
            string priorRoot,string source,string parentRoot,TemplateInfo target,
            EmberTemplateBaselineManifest prior,EmberTemplateBaselineManifest current,out string relocated)
        {
            relocated=null;
            string evidence=null;
            if (local.template!=target.id || prior.templateId!=local.template || current.templateId!=target.id ||
                prior.treeHash!=local.legacyContentHash || prior.templateVersion!=local.legacyVersion ||
                current.treeHash!=target.contentHash || current.templateVersion!=target.version ||
                parent.template!=target.parentId || !local.production.SequenceEqual(parent.production) ||
                !local.example.SequenceEqual(parent.example) ||
                local.production.Length!=3 || local.example.Length!=3)
                throw new InvalidDataException("派生角色或来源身份不符");
            for(int i=0;i<local.production.Length;i++)
            {
                var role=local.production[i];
                var old=Path.Combine(priorRoot,role);
                var next=Path.Combine(source,role);
                var skeleton=Path.Combine(parentRoot,parent.production[i]);
                var oldId=EmberProjectSetup.ReadAssetGuid(old+".meta");
                if (FactoryDigest(old+".meta")!=FactoryDigest(next+".meta") ||
                    oldId!=EmberProjectSetup.ReadAssetGuid(skeleton+".meta") ||
                    oldId!=prior.files.Single(f=>f.path==role).guid ||
                    oldId!=current.files.Single(f=>f.path==role).guid)
                    throw new InvalidDataException("正式场景身份或原始 meta 已变化："+role);
                var oldRaw=FactoryDigest(old);
                var nextRaw=FactoryDigest(next);
                if (oldRaw==nextRaw) continue;
                var example=local.example[i];
                var examplePath=Path.Combine(source,example);
                var exampleId=EmberProjectSetup.ReadAssetGuid(examplePath+".meta");
                var version=Version.Parse(prior.templateVersion);
                var expected=new Version(version.Major,version.Minor,checked(version.Build+1)).ToString();
                if (evidence!=null || target.version!=expected || local.oldSettings!=EmberSettingsPresentation.Popup ||
                    target.versionedContentHash!=current.treeHash || string.IsNullOrEmpty(target.parentContentHash) ||
                    prior.files.Any(f=>f.path==example || f.path==example+".meta" || f.guid==exampleId) ||
                    !Guid.TryParseExact(exampleId,"N",out var parsed) || parsed==Guid.Empty ||
                    current.files.Single(f=>f.path==example).guid!=exampleId ||
                    oldRaw!=FactoryDigest(examplePath) || nextRaw!=FactoryDigest(skeleton))
                    throw new InvalidDataException("无法证明首次分流的完整业务副本与父级骨架："+role);
                relocated=role;
                evidence=EmberSceneModeService.Pack("scene-relocation-v1",i.ToString(),target.id,
                    prior.templateVersion,prior.treeHash,role,oldId,example,exampleId,oldRaw,nextRaw,
                    FactoryDigest(old+".meta"),target.parentId,target.parentVersion,target.parentContentHash);
            }
            return evidence;
        }

        internal static TemplateMigrationDeclaration BindDerived(string source,string priorRoot,string parentRoot,
            TemplateInfo target,EmberTemplateBaselineManifest prior,EmberTemplateBaselineManifest current,
            out string relocated,out string evidence)
        {
            var changes=new System.Collections.Generic.List<string>();
            var normal=Bind(source,prior,current,changes);
            var local=JsonUtility.FromJson<EmberSceneMigration>(File.ReadAllText(Path.Combine(source,Manifest)));
            var parent=JsonUtility.FromJson<EmberSceneMigration>(File.ReadAllText(Path.Combine(parentRoot,Manifest)));
            var parentInfo=new TemplateInfo { id=target.parentId,version=target.parentVersion,contentHash=target.parentContentHash };
            if (EmberTemplateBaseline.Capture(parentRoot,parentInfo).treeHash!=target.parentContentHash)
                throw new InvalidDataException("派生分流的父快照实树不匹配");
            evidence=RelocationEvidence(local,parent,priorRoot,source,parentRoot,target,prior,current,out relocated);
            if (evidence==null) return normal;
            var parentExamples=parent.example.Select(p=>EmberProjectSetup.ReadAssetGuid(Path.Combine(parentRoot,p+".meta")))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (local.example.Any(p=>parentExamples.Contains(EmberProjectSetup.ReadAssetGuid(Path.Combine(source,p+".meta")))))
                throw new InvalidDataException("派生示例不得复用直接父示例 GUID");
            EmberProjectSetup.RequireDerivedLegacy(priorRoot,local);
            parent.Check(parentRoot,null);
            return BindCore(source,prior,current,changes,evidence);
        }

        internal static void GuardFirstDerived(TemplateInfo parent,TemplateInfo child,TemplateInfo updated,
            EmberTemplateBaselineManifest prior,EmberTemplateBaselineManifest candidate,
            string source,string oldRoot,string parentRoot)
        {
            if (child.migrations.Any(IsHandler) || parent.id!=child.parentId ||
                EmberTemplateBaseline.Capture(oldRoot,child).treeHash!=prior.treeHash)
                throw new InvalidDataException("仅允许从原始旧子封存执行首次适配");
            var expected=BindDerived(source,oldRoot,parentRoot,updated,prior,candidate,out var relocated,out _);
            RequireDeclaration(expected,JsonUtility.ToJson(updated.migrations.Single(IsHandler)));
            GuardRoles(parent,child,updated,prior,candidate,source,relocated);
        }

        // 迁移预检读取候选目录，不能用当前工程的 AssetDatabase 代替待部署内容。
        void ValidateReferences(string source)
        {
            string Id(string path) => EmberProjectSetup.ReadAssetGuid(Path.Combine(source, path) + ".meta");
            IEnumerable<string> Scenes()
            {
                foreach (string dir in EmberProjectSetup.BusinessDirectories)
                {
                    string root = Path.Combine(source, dir);
                    if (!Directory.Exists(root)) continue;
                    EmberTemplateTransaction.ValidateDirectorySafety(root);
                    foreach (string file in Directory.EnumerateFiles(root, "*.unity", SearchOption.AllDirectories))
                        yield return Path.GetRelativePath(source, file).Replace('\\', '/');
                }
            }

            ValidateSceneText(File.ReadAllText(Path.Combine(source, config)),
                File.ReadLines(Path.Combine(source, startup)), Id, Scenes());
        }

        // 只接受 Unity 写出的组、角色和列表结构。旧版没有 Extras 字段时按空列表处理。
        internal void ValidateSceneText(string yaml, IEnumerable<string> launcher, Func<string, string> id,
            IEnumerable<string> scenePaths)
        {
            ProductionYaml(yaml, oldSettings);
            var rows = yaml.Replace("\r\n", "\n").TrimEnd('\n').Split('\n');
            string configId = id(config);
            var bindings = launcher.Where(line => line.StartsWith("  _modeConfig:", StringComparison.Ordinal)).ToArray();
            if (bindings.Length != 1 || bindings[0] != "  _modeConfig: {fileID: 11400000, guid: " + configId + ", type: 2}")
                throw new InvalidDataException("入口场景配置引用不符：" + startup);

            int at = Array.IndexOf(rows, "  Schema: 1");
            string[] reserved = { "Schema", "ProjectId", "Mode", "Example", "Production", "Extras" };
            if (at < 0 || rows.Take(at).Any(line => line.TrimStart().StartsWith("_scene", StringComparison.Ordinal) ||
                reserved
                    .Any(key => line.TrimStart().StartsWith(key + ":", StringComparison.Ordinal))))
                throw new InvalidDataException("场景配置头缺失或重复：" + config);

            string Read(string prefix)
            {
                if (at >= rows.Length || !rows[at].StartsWith(prefix, StringComparison.Ordinal))
                    throw new InvalidDataException($"{config} 第 {at+1} 行应为 {prefix}");
                return rows[at++].Substring(prefix.Length);
            }
            void Expect(string value)
            {
                if (Read(value).Length != 0) throw new InvalidDataException($"{config} 第 {at} 行格式错误：{value}");
            }
            int Number(string prefix)
            {
                if (!int.TryParse(Read(prefix), System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out int value))
                    throw new InvalidDataException($"{config} 第 {at} 行数值错误：{prefix}");
                return value;
            }

            Expect("  Schema: 1");
            Expect("  ProjectId: " + project);
            Expect("  Mode: 0");
            var entries = new List<(string Key, string Guid, string Path)> { ("Startup", id(startup), "Assets/" + startup) };
            var extrasByGuid = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            EmberSceneField Reference(string key, string path = null)
            {
                string asset = Read("      _sceneAsset: {fileID: 102900000, guid: ");
                string guid = asset.Length >= 32 ? asset.Substring(0, 32) : "";
                if (asset != guid + ", type: 3}" || !Guid.TryParseExact(guid, "N", out _))
                    throw new InvalidDataException("场景引用格式错误：" + key);
                if (path == null && !extrasByGuid.TryGetValue(guid, out path))
                    throw new InvalidDataException("额外场景不在候选目录：" + key);
                if (guid != id(path)) throw new InvalidDataException("场景 GUID 不符：" + key);
                string name = Path.GetFileNameWithoutExtension(path);
                Expect("      _sceneName: " + name);
                entries.Add((key, guid, "Assets/" + path));
                return new EmberSceneField(name);
            }
            EmberSceneGroup Group(string label, string[] paths)
            {
                Expect("  " + label + ":");
                Expect("    Main:");
                var main = Reference(label + ".Main", paths[0]);
                Expect("    Gameplay:");
                var gameplay = Reference(label + ".Gameplay", paths[1]);
                Expect("    Settings:");
                var settings = Reference(label + ".Settings", paths[2]);
                return new EmberSceneGroup
                {
                    Main = main, Gameplay = gameplay, Settings = settings,
                    Presentation = (EmberSettingsPresentation)Number("    Presentation: ")
                };
            }

            var candidate = ScriptableObject.CreateInstance<EmberSceneModeConfig>();
            try
            {
                candidate.ProjectId = project;
                candidate.Example = Group("Example", example);
                candidate.Production = Group("Production", production);
                var extras = new List<EmberSceneExtra>();
                if (at < rows.Length && rows[at] == "  Extras:")
                {
                    Expect("  Extras:");
                    foreach (string path in scenePaths)
                    {
                        string guid = id(path);
                        if (string.IsNullOrEmpty(guid) || !extrasByGuid.TryAdd(guid, path))
                            throw new InvalidDataException("候选场景 GUID 缺失或重复：" + path);
                    }
                    do
                    {
                        var extra = new EmberSceneExtra
                        {
                            Id = Read("  - Id: "),
                            Scope = (EmberSceneScope)Number("    Scope: "),
                            Usage = (EmberExtraUsage)Number("    Usage: ")
                        };
                        Expect("    Scene:");
                        extra.Scene = Reference($"{extra.Scope}.{extra.Usage}.{extra.Id}");
                        extras.Add(extra);
                    } while (at < rows.Length);
                }
                else if (at < rows.Length) Expect("  Extras: []");
                if (at != rows.Length) throw new InvalidDataException("场景配置存在额外字段：" + config);
                candidate.Extras = extras.ToArray();

                var proof = new EmberSceneProof
                {
                    Config = candidate, ConfigGuid = configId, Schema = 1, ProjectId = project,
                    Mode = EmberSceneMode.Example, Example = candidate.Example.Presentation,
                    Production = candidate.Production.Presentation, Entries = entries.ToArray(),
                    Token = "migration-preview", Fingerprint = "migration-preview"
                };
                if (!EmberSceneModeSnapshot.TryFreeze(candidate, proof, "Assets/" + startup, null, out var snapshot, out var reason))
                    throw new InvalidDataException(reason);
                sourceEntries = proof.Entries;
                // 与已冻结的示例模式共用额外场景的作用域判定。加载前 AssetDatabase 仍指向旧模板。
                editingScenes = entries.Take(snapshot.Presentation == EmberSettingsPresentation.Additive ? 4 : 3)
                    .Concat(entries.Skip(7).Where((entry, i) =>
                        snapshot.TryResolveExtraIdentity(extras[i].Id, extras[i].Usage, out _)))
                    .Select(e => (e.Path, e.Guid)).ToArray();
            }
            finally { UnityEngine.Object.DestroyImmediate(candidate); }
        }

        // 仅旧业务升级使用。由已验证原部署里的 MonoScript GUID 和工作台数据共同证明来源。
        [Serializable]
        internal sealed class LevelEvidence
        {
            public EmberLegacyGameplay permit;
            public string definition, scene, reference, source, scheme, graph, prefab;
            public bool append;
            internal IEnumerable<string> Paths => new[] { definition, scene, reference, scheme, graph, prefab }
                .Where(p=>p!=null).Distinct(StringComparer.Ordinal);
        }

        [NonSerialized] internal LevelEvidence[] levels = Array.Empty<LevelEvidence>();
        [NonSerialized] private (string Key, string Guid, string Path)[] sourceEntries;
        [NonSerialized] private string levelSource, levelLocal, confirmed;

        private static string Field(string[] lines, string key)
        {
            string prefix = "  " + key + ": ";
            var row = lines.SingleOrDefault(l => l.StartsWith(prefix, StringComparison.Ordinal));
            return row?.Substring(prefix.Length) ?? throw new InvalidDataException("关卡字段缺失：" + key);
        }

        private static string ReferenceId(string[] lines, string key, int fileId = 11400000)
        {
            string value = Field(lines, key);
            var match = System.Text.RegularExpressions.Regex.Match(value,
                @"^\{fileID: " + fileId + @", guid: ([a-f0-9]{32}), type: " + (fileId == 11500000 ? "3" : "2") + @"\}$");
            if (!match.Success) throw new InvalidDataException("关卡引用无效：" + key);
            return match.Groups[1].Value;
        }

        private static string[] Lines(string path) => File.ReadAllLines(path);

        private static string[] PlayerAsset(string root, string path, string type, string script)
        {
            var lines = Lines(Path.Combine(root,path));
            if (!path.EndsWith(".asset",StringComparison.Ordinal) || !lines.Contains("--- !u!114 &11400000") ||
                Field(lines,"m_EditorClassIdentifier") != type || ReferenceId(lines,"m_Script",11500000) != script)
                throw new InvalidDataException("关卡资产类型或脚本不匹配：" + path);
            return lines;
        }

        private static string[] Component(string[] lines,string type,string script)
        {
            var marker = "  m_EditorClassIdentifier: Game.Player.Runtime::Game.Player." + type;
            int index = Array.IndexOf(lines,marker);
            if (index < 0 || lines.Count(l=>l==marker)!=1 ||
                lines.Count(l=>l=="  m_Script: {fileID: 11500000, guid: " + script + ", type: 3}")!=1)
                throw new InvalidDataException("场景组件缺失、重复或脚本不符：" + type);
            int start = Array.FindLastIndex(lines,index,l=>l.StartsWith("--- ",StringComparison.Ordinal));
            if (start<0 || !lines[start].StartsWith("--- !u!114 &",StringComparison.Ordinal))
                throw new InvalidDataException("关卡组件没有序列化对象：" + type);
            var part = lines.Skip(start).Take(1).Concat(lines.Skip(start+1)
                .TakeWhile(l=>!l.StartsWith("--- ",StringComparison.Ordinal))).ToArray();
            if (ReferenceId(part,"m_Script",11500000)!=script || Field(part,"m_Enabled")!="1")
                throw new InvalidDataException("关卡组件脚本或启用状态无效：" + type);
            return part;
        }

        private static string[] Owner(string[] lines,string[] part, bool requireActive = true)
        {
            string value = Field(part,"m_GameObject");
            var id = System.Text.RegularExpressions.Regex.Match(value,@"^\{fileID: (-?[1-9]\d*)\}$");
            string key = "--- !u!1 &" + id.Groups[1].Value;
            int index = Array.FindIndex(lines,l=>l==key || l==key+" stripped");
            if (!id.Success || index < 0) throw new InvalidDataException("关卡组件缺少所属对象：" + value);
            var owner = lines.Skip(index+1).TakeWhile(l=>!l.StartsWith("--- ",StringComparison.Ordinal)).ToArray();
            if (lines[index]==key && (!owner.Contains("  - component: {fileID: "+part[0].Split('&')[1]+"}") ||
                requireActive && !owner.Contains("  m_IsActive: 1")))
                throw new InvalidDataException("关卡组件未挂载或未激活：" + value);
            return owner;
        }

        private static string PlayerScript(string root,string source,string type)
        {
            string file = "Game/Module/Player/" + type + ".cs.meta";
            string guid = EmberProjectSetup.ReadAssetGuid(Path.Combine(source,file));
            if (!Guid.TryParseExact(guid,"N",out var parsed) || parsed==Guid.Empty ||
                EmberProjectSetup.ReadAssetGuid(Path.Combine(root,file)) != guid)
                throw new InvalidDataException("玩家脚本来源不匹配：" + file);
            return guid;
        }

        private static void CheckDiscovery(string root,bool topdown,string script,Dictionary<string,string> managed)
        {
            string type = topdown ? "TopdownLevelDefinition" : "PlatformerAuthoringLevel";
            if (Identity(root)==Identity(Application.dataPath))
            {
                foreach (string guid in AssetDatabase.FindAssets("t:" + type,new[]{topdown ? "Assets/GameResource" : "Assets"}))
                {
                    var path = AssetDatabase.GUIDToAssetPath(guid);
                    if (!path.StartsWith("Assets/",StringComparison.Ordinal) ||
                        !managed.TryGetValue(path.Substring(7),out string actual) || actual!=guid)
                        throw new InvalidDataException("工作台关卡不在受管来源中：" + path);
                }
            }
            // 离线来源同样拒绝根外登记和缺 meta 的关卡。
            foreach (var folder in Directory.EnumerateDirectories(root))
            {
                if (topdown && Path.GetFileName(folder)!="GameResource") continue;
                if (!EmberProjectSetup.BusinessDirectories.Contains(Path.GetFileName(folder)))
                    EmberTemplateTransaction.ValidateDirectorySafety(folder);
                foreach (string file in Directory.EnumerateFiles(folder,"*.asset",SearchOption.AllDirectories))
                {
                    var path = Path.GetRelativePath(root,file).Replace('\\','/');
                    if (managed.ContainsKey(path)) continue;
                    if (File.ReadLines(file).Take(16).Any(l=>l=="  m_EditorClassIdentifier: Game.LevelAuthoring.Runtime::Game.LevelAuthoring."+type ||
                        l=="  m_Script: {fileID: 11500000, guid: "+script+", type: 3}"))
                        throw new InvalidDataException("工作台关卡缺 meta 或超出受管范围：" + path);
                }
            }
        }

        private static Dictionary<string, LevelEvidence> ReadLevels(string root, bool topdown, string script,string source)
        {
            var byGuid = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var byPath = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string folder in EmberProjectSetup.BusinessDirectories)
            {
                string dir = Path.Combine(root, folder);
                if (!Directory.Exists(dir)) continue;
                EmberTemplateTransaction.ValidateDirectorySafety(dir);
                foreach (string file in Directory.EnumerateFiles(dir, "*.meta", SearchOption.AllDirectories))
                {
                    string path = Path.GetRelativePath(root, file).Replace('\\','/')[..^5];
                    if (!path.EndsWith(".asset",StringComparison.Ordinal) && !path.EndsWith(".unity",StringComparison.Ordinal) &&
                        !path.EndsWith(".prefab",StringComparison.Ordinal)) continue;
                    string guid = EmberProjectSetup.ReadAssetGuid(file);
                    if (!Guid.TryParseExact(guid,"N",out var parsed) || parsed == Guid.Empty ||
                        !byGuid.TryAdd(guid,path) || !byPath.TryAdd(path,guid) || !File.Exists(Path.Combine(root,path)))
                        throw new InvalidDataException("关卡来源 GUID 缺失或重复：" + path);
                }
            }
            CheckDiscovery(root,topdown,script,byPath);
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var result = new Dictionary<string, LevelEvidence>(StringComparer.OrdinalIgnoreCase);
            string type = topdown ? "TopdownLevelDefinition" : "PlatformerAuthoringLevel";
            string identifier = "Game.LevelAuthoring.Runtime::Game.LevelAuthoring." + type;
            foreach (var file in byPath.Where(x => x.Key.EndsWith(".asset",StringComparison.Ordinal)))
            {
                string path = file.Key;
                if (topdown && !path.StartsWith("GameResource/",StringComparison.Ordinal)) continue;
                var lines = File.ReadLines(Path.Combine(root,path)).Take(16).ToArray();
                if (!lines.Contains("  m_EditorClassIdentifier: " + identifier) &&
                    !lines.Contains("  m_Script: {fileID: 11500000, guid: " + script + ", type: 3}")) continue;
                lines = PlayerAsset(root,path,identifier,script);
                string id = Field(lines,"_id");
                if (!ids.Add(id)) throw new InvalidDataException("工作台关卡 ID 重复：" + id);
                if (!System.Text.RegularExpressions.Regex.IsMatch(id,@"^[a-zA-Z0-9_][a-zA-Z0-9_.-]*$"))
                    throw new InvalidDataException("关卡 ID 无法安全投影：" + id);
                string sceneGuid = topdown ? byPath[Field(lines,"_scenePath").Substring("Assets/".Length)] : Field(lines,"_sceneGuid");
                string scene = byGuid[sceneGuid];
                if (!scene.EndsWith(".unity",StringComparison.Ordinal) ||
                    topdown && Field(lines,"_scenePath") != "Assets/" + scene)
                    throw new InvalidDataException("关卡路径与 GUID 不匹配：" + id);
                if (topdown && id == "starter")
                {
                    if (scene != "Game/Scenes/GameplayScene.unity") throw new InvalidDataException("starter 必须保留原正式场景。");
                    continue;
                }
                string config = ReferenceId(lines,topdown ? "_scheme" : "_config");
                string reference = byGuid[config];
                if (!reference.EndsWith(".asset",StringComparison.Ordinal)) throw new InvalidDataException("关卡配置类型不匹配：" + id);
                string scheme = reference;
                if (!topdown)
                {
                    var player = PlayerAsset(root,reference,"Game.Player.Runtime::Game.Player.PlayerConfig",
                        PlayerScript(root,source,"PlayerConfig"));
                    if (Field(player,"_scene")!=Path.GetFileNameWithoutExtension(scene))
                        throw new InvalidDataException("关卡配置与目标场景不匹配：" + id);
                    scheme = byGuid[ReferenceId(player,"_scheme")];
                }
                var data = PlayerAsset(root,scheme,"Game.Player.Runtime::Game.Player.PlayerScheme",
                    PlayerScript(root,source,"PlayerScheme"));
                string graph = byGuid[ReferenceId(data,"_graph")];
                PlayerAsset(root,graph,"Ember.Core.Runtime::Ember.Core.Fsm.EmberFsmGraph",
                    AssetDatabase.AssetPathToGUID("Packages/com.ember/Core/Runtime/Fsm/EmberFsmGraph.cs"));
                string[] sceneLines = Lines(Path.Combine(root,scene));
                string typeName = topdown ? "TopdownLevelIdentity" : "PlayerSceneParticipant";
                string componentScript = PlayerScript(root,source,typeName);
                var identity = Component(sceneLines,typeName,componentScript);
                var owner = Owner(sceneLines,identity);
                string prefab = null;
                if (topdown)
                {
                    if (Field(identity,"_levelId") != id || Field(identity,"_scenePath") != "Assets/" + scene ||
                        ReferenceId(identity,"_configuration") != file.Value)
                        throw new InvalidDataException("关卡身份、路径或登记引用不匹配：" + id);
                }
                else if (identity[0].EndsWith(" stripped",StringComparison.Ordinal))
                {
                    var link = System.Text.RegularExpressions.Regex.Match(Field(identity,"m_CorrespondingSourceObject"),
                        @"^\{fileID: (-?\d+), guid: ([a-f0-9]{32}), type: 3\}$");
                    string guid = link.Groups[2].Value;
                    prefab = byGuid[guid];
                    var original = Lines(Path.Combine(root,prefab));
                    var part = Component(original,typeName,componentScript);
                    Owner(original,part);
                    string instance = Field(identity,"m_PrefabInstance");
                    string key = "--- !u!1001 &" + System.Text.RegularExpressions.Regex.Match(instance,@"-?\d+").Value;
                    int start = Array.IndexOf(sceneLines,key);
                    if (!prefab.EndsWith(".prefab",StringComparison.Ordinal) || part[0]!="--- !u!114 &"+link.Groups[1].Value ||
                        Field(owner,"m_CorrespondingSourceObject")!=Field(part,"m_GameObject").TrimEnd('}')+", guid: "+guid+", type: 3}" ||
                        Field(owner,"m_PrefabInstance")!=instance || start<0 ||
                        !sceneLines.Skip(start+1).TakeWhile(l=>!l.StartsWith("--- ",StringComparison.Ordinal))
                            .Contains("  m_SourcePrefab: {fileID: 100100000, guid: "+guid+", type: 3}"))
                        throw new InvalidDataException("玩家参与者与预制体来源不一致：" + id);
                }
                if (!result.TryAdd(id,new LevelEvidence { definition=path, scene=scene, reference=reference,
                    scheme=scheme, graph=graph, prefab=prefab,
                    permit=new EmberLegacyGameplay { id=id,guid=sceneGuid,definitionGuid=file.Value,referenceGuid=config } }))
                    throw new InvalidDataException("关卡 ID 重复：" + id);
            }
            return result;
        }

        private string LevelScript(string root)
        {
            string file = template == "topdown-2d" ? "TopdownLevelDefinition" : "PlatformerAuthoringLevel";
            string path = Path.Combine(root,"Game/Module/LevelAuthoring",file + ".cs.meta");
            EmberTemplateTransaction.ValidatePathLinks(path);
            string guid = EmberProjectSetup.ReadAssetGuid(path);
            if (!Guid.TryParseExact(guid,"N",out var parsed) || parsed == Guid.Empty)
                throw new InvalidDataException("缺少工作台登记脚本来源：" + file);
            return guid;
        }

        internal void PlanLevels(string baseline, string local, string source)
        {
            if (!Upgrade || template != "topdown-2d" && template != "platformer-2d") return;
            string script = LevelScript(baseline);
            if (LevelScript(local) != script || LevelScript(source) != script)
                throw new InvalidDataException("工作台登记脚本身份已变化。");
            bool topdown = template == "topdown-2d";
            priorAssets = baseline;
            var old = ReadLevels(baseline,topdown,script,source);
            var live = ReadLevels(local,topdown,script,source);
            var incoming = ReadLevels(source,topdown,script,source);
            var result = new List<LevelEvidence>();
            foreach (var prior in old.Values)
                if (!live.ContainsKey(prior.permit.id)) throw new InvalidDataException("原关卡登记缺失：" + prior.permit.id);
            foreach (var row in live.Values.OrderBy(x=>x.permit.id,StringComparer.Ordinal))
            {
                var permit = row.permit;
                bool shipped = old.TryGetValue(permit.id,out var prior);
                if (shipped != incoming.TryGetValue(permit.id,out var next) ||
                    shipped && (!prior.permit.Equals(permit) || !next.permit.Equals(permit) ||
                        !row.Paths.SequenceEqual(prior.Paths) || !row.Paths.SequenceEqual(next.Paths)))
                    throw new InvalidDataException("工作台登记与部署原件、候选不一致：" + permit.id);
                var matches = sourceEntries.Where(x=>x.Guid == permit.guid ||
                    Path.GetFileNameWithoutExtension(x.Path).Equals(Path.GetFileNameWithoutExtension(row.scene),StringComparison.OrdinalIgnoreCase) ||
                    x.Key.Split(new[]{'.'},3).ElementAtOrDefault(2)?.Equals(permit.id,StringComparison.OrdinalIgnoreCase)==true).ToArray();
                if (matches.Length == 0 && shipped) continue; // 原稿中未被选为业务入口的验收样本不自动开放
                if (matches.Length == 0)
                {
                    if (new[]{baseline,source}.Any(root=>File.Exists(Path.Combine(root,row.definition)) || File.Exists(Path.Combine(root,row.scene))))
                        throw new InvalidDataException("本地新增关卡占用原稿路径：" + permit.id);
                    row.append = true;
                    permit.scope = EmberSceneScope.Production;
                }
                else
                {
                    var match = matches[0];
                    if (!shipped || matches.Length != 1 || match.Guid != permit.guid || match.Path != "Assets/" + row.scene ||
                        !Enum.TryParse(match.Key.Split('.')[0],out permit.scope) ||
                        match.Key != $"{permit.scope}.Gameplay.{permit.id}")
                        throw new InvalidDataException("额外场景 ID、用途、路径或 GUID 冲突：" + permit.id);
                }
                row.permit = permit;
                row.source = shipped ? "部署原件" : "本地工作台新增";
                result.Add(row);
            }
            levels = result.ToArray();
            levelSource = source;
            levelLocal = local;
            ValidateLevelProjection(File.ReadAllText(Path.Combine(source,config)), source, local);
        }

        internal void RetainLevels(DeployedTemplateRecord active,string local,string source)
        {
            if (active.sceneLegacyGameplay == null || active.sceneLegacyGameplay.Length == 0) return;
            var script = LevelScript(source);
            if (LevelScript(local) != script) throw new InvalidDataException("原工作台脚本不匹配。");
            var live = ReadLevels(local,template == "topdown-2d",script,source);
            levels = active.sceneLegacyGameplay.Select(p =>
            {
                if (!live.TryGetValue(p.id,out var level)) throw new InvalidDataException("缺少原正式关卡：" + p.id);
                level.permit.scope = p.scope;
                if (!level.permit.Equals(p)) throw new InvalidDataException("旧业务关卡身份漂移：" + p.id);
                return level;
            }).ToArray();
        }

        internal string[] LevelPaths() => levels.SelectMany(l=>l.Paths).Distinct(StringComparer.Ordinal).ToArray();

        private string LevelInput()
        {
            if (levels.Length == 0) return "";
            string Hash(string root,string path) => File.Exists(Path.Combine(root,path)) ? FactoryDigest(Path.Combine(root,path)) : "-";
            var rows = new List<string>();
            foreach (var level in levels)
            {
                var p = level.permit;
                if (Identity(levelLocal) == Identity(Application.dataPath))
                    foreach (var path in level.Paths)
                    {
                        string assetPath = "Assets/" + path;
                        // 场景对象不能按普通子资源批量加载，直接查已打开场景的未保存状态。
                        if (path == level.scene)
                        {
                            var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(assetPath);
                            if (!scene.IsValid() || !scene.isDirty) continue;
                        }
                        else if (!AssetDatabase.LoadAllAssetsAtPath(assetPath).Any(o => o && EditorUtility.IsDirty(o)))
                            continue;
                        throw new InvalidDataException("旧关卡资源仍有未保存修改：" + path);
                    }
                rows.Add($"{level.source} {p.id} {p.guid} {p.scope} Gameplay " +
                    (level.append ? "追加正式" : "保留原键及正式访问") + $" 登记 {p.definitionGuid} 引用 {p.referenceGuid}");
                foreach (string path in level.Paths.SelectMany(x=>new[]{x,x+".meta"}))
                    rows.Add($"{path} {Hash(priorAssets,path)}/{Hash(levelLocal,path)}/{Hash(levelSource,path)}");
            }
            return string.Join("\n", rows);
        }

        internal EmberLegacyGameplay[] ConfirmedGameplay()
        {
            if (levels.Length > 0 && (confirmed == null || confirmed != Signature || !Upgrade))
                throw new InvalidOperationException("请先确认旧关卡迁移预览。");
            return levels.Select(x=>x.permit).ToArray();
        }

        internal string AppendLevels(string yaml)
        {
            string result = yaml;
            foreach (var row in levels.Where(l=>l.append))
            {
                string name = Path.GetFileNameWithoutExtension(row.scene);
                if (!System.Text.RegularExpressions.Regex.IsMatch(name,@"^[\p{L}\p{N}_][\p{L}\p{N}_ .-]*$"))
                    throw new InvalidDataException("关卡短名无法安全写入：" + name);
                if (!result.Contains("\n  Extras:")) result = result.TrimEnd('\r','\n') + "\n  Extras:";
                result = result.Replace("\n  Extras: []","\n  Extras:").TrimEnd('\r','\n') +
                    $"\n  - Id: {row.permit.id}\n    Scope: 1\n    Usage: 1\n    Scene:\n" +
                    "      _sceneAsset: {fileID: 102900000, guid: " + row.permit.guid + ", type: 3}\n      _sceneName: " + name + "\n";
            }
            return result;
        }

        private void ValidateLevelProjection(string yaml,string source,string local)
        {
            var added = levels.Where(l=>l.append).Select(l=>l.scene).ToHashSet(StringComparer.Ordinal);
            string GuidAt(string path) => EmberProjectSetup.ReadAssetGuid(Path.Combine(added.Contains(path)?local:source,path)+".meta");
            var scenes = sourceEntries.Skip(7).Select(e=>e.Path.Substring(7)).Concat(added).ToArray();
            ValidateSceneText(AppendLevels(yaml),File.ReadLines(Path.Combine(source,startup)),GuidAt,scenes);
        }

        [NonSerialized] internal string Signature;
        [NonSerialized] internal bool Upgrade;
        [NonSerialized] internal string Message;

        internal static string Identity(string root) => Path.GetFullPath(root).TrimEnd('/','\\');
        internal static bool Live(string root) => Identity(root) == Identity(Path.GetDirectoryName(Application.dataPath));

        internal enum ActionKind { Legacy, Install, Upgrade, Retain }

        internal static ActionKind Classify(DeployedTemplateRecord active,TemplateInfo target,bool patch,bool source,bool replace=false)
        {
            if (replace && !patch && source && active?.templateId == target.id)
                return ActionKind.Install;
            if (active?.sceneSchema == 1)
            {
                if (target.id != active.templateId || (!patch && target.version != active.version))
                    throw new InvalidOperationException("已接入，禁止完整替换覆盖项目选择");
                return ActionKind.Retain;
            }
            if (active != null && active.templateId == target.id && active.version != target.version)
            {
                if (!source) throw new InvalidOperationException("待迁移：缺少模板场景、设置和工厂来源 " + Manifest);
                if (!patch) throw new InvalidOperationException("场景迁移必须经三方补丁预览，请勿覆盖原业务");
                return ActionKind.Upgrade;
            }
            if (!source) return ActionKind.Legacy;
            if (active != null && active.templateId == target.id)
                throw new InvalidOperationException("待迁移：旧部署需前向补丁，禁止补缺覆盖项目内容");
            return ActionKind.Install;
        }

        internal static ActionKind ClassifySource(string source, DeployedTemplateRecord active, TemplateInfo target, bool patch,bool replace=false)
        {
            if (active?.sceneSchema != 1 && !Involved(source, target)) return ActionKind.Legacy;
            var file = Path.Combine(source,Manifest);
            if (!File.Exists(file)) throw new InvalidDataException("缺少场景迁移来源：" + file);
            return Classify(active,target,patch,true,replace);
        }

        internal static EmberSceneMigration Preview(string root,string source,TemplateInfo target,bool patch,bool replace=false)
        {
            EmberProjectSetup.GuardDerivedConsumption(target,source);
            if (!Live(root)) return null;
            var active = EmberProjectSetup.GetActiveDeployedTemplate();
            var file = Path.Combine(source,Manifest);
            var action = ClassifySource(source,active,target,patch,replace);
            if (action == ActionKind.Legacy) return null;
            if (action == ActionKind.Retain)
            {
                EmberSceneModeService.Resolve().Check();
                if (active.sceneUpgrade)
                {
                    var next = File.Exists(file) ? JsonUtility.FromJson<EmberSceneMigration>(File.ReadAllText(file)) : null;
                    if (next == null || next.LegacyId != active.sceneLegacyId || next.oldSettings != active.sceneLegacySettings ||
                        next.project != active.sceneProject)
                        throw new InvalidOperationException("补丁缺少已迁移项目的旧业务适配，保留当前选择");
                    next.Check(source,root);
                    next.VerifyLegacyRoles(root,source,active);
                    next.RequireLegacy(next.legacyVersion,next.legacyContentHash,FactoryDigest(Path.Combine(source,next.factory)));
                }
                return null;
            }
            bool upgrade = action == ActionKind.Upgrade;
            var plan = JsonUtility.FromJson<EmberSceneMigration>(File.ReadAllText(file));
            if (plan == null || plan.template != target.id || string.IsNullOrWhiteSpace(plan.project) ||
                plan.example?.Length != 3 || plan.production?.Length != 3 || plan.states?.Length != 4 ||
                upgrade && plan.oldSettings != EmberSettingsPresentation.Popup && plan.oldSettings != EmberSettingsPresentation.Additive)
                throw new InvalidDataException("待迁移：来源映射缺失 " + file);
            plan.Upgrade = upgrade;
            plan.priorDeployment=active;
            plan.nextDeployment=target;
            if (upgrade) plan.priorAssets=EmberProjectSetup.ValidateDeploymentBaseline(root,active);
            plan.Check(source,root);
            if (upgrade) plan.RequireLegacy(active.version,active.contentHash,FactoryDigest(Path.Combine(source,plan.factory)));
            if (upgrade)
            {
                var baseline = plan.priorAssets;
                var prior=EmberTemplateBaseline.Capture(baseline,active);
                var current=EmberTemplateBaseline.Capture(source,target);
                var expected = string.IsNullOrEmpty(target.parentId)
                    ? Bind(source,prior,current,new System.Collections.Generic.List<string>())
                    : BindDerived(source,baseline,Path.Combine(Path.GetDirectoryName(source),"ParentSnapshot~","Assets"),
                        target,prior,current,out _,out _);
                RequireDeclaration(expected, JsonUtility.ToJson(target.migrations.Single(IsHandler)));
                plan.PlanLevels(baseline, Path.Combine(root,"Assets"), source);
            }
            plan.CaptureSignature();
            plan.Message = (upgrade ? "迁移至正式组，保留原业务与 GUID、存档、状态：" : replace ? "按目标模板重新安装示例组：" : "首次安装示例组：") +
                string.Join(", ",plan.production.Concat(plan.states)) + "\n示例与配置：" +
                string.Join(", ",plan.example.Append(plan.config)) + (upgrade ? "\n旧业务：" + plan.LegacyId + "，保留设置：" + plan.oldSettings : "\n两组设置使用模板各自声明") +
                "\n启动：" + plan.startup + "。同步全局列表，独立 Profile 只读。" +
                "\n以下原有行按归属投影，当前组必需项即使原来禁用也将启用，撤回还原：\n" +
                EmberSceneModeService.Summary(EditorBuildSettings.globalScenes);
            if (plan.levels.Length != 0)
                plan.Message += "\n旧业务访问（原部署 / 本地 / 候选 SHA256），确认后逐项保留：\n" + plan.LevelInput();
            return plan;
        }

        internal static void Guard(string expected,string actual)
        {
            if (string.IsNullOrEmpty(expected) || expected != actual)
                throw new InvalidOperationException("迁移输入或 Profile 已变化，请重新预览");
        }

        internal void Verify() => Guard(Signature,Input());

        internal void Confirm(Func<string,bool> confirm)
        {
            confirmed = null;
            if (!confirm(Message)) throw new OperationCanceledException("已取消场景接入");
            Verify();
            confirmed = Signature;
        }

        internal void CaptureSignature() => Signature = Input();

        string Input() => EmberSceneModeService.Pack(EmberSceneModeService.Context(),
            EmberBuildSceneRegistry.Fingerprint(EmberBuildSceneRegistry.ResolveBootstrap()),Upgrade.ToString(),JsonUtility.ToJson(this),
            EmberSceneMigrationJournal.Ticket,priorDeployment?.version,priorDeployment?.frameworkVersion,
            nextDeployment?.version,nextDeployment?.frameworkVersion,LevelInput());

        void Check(string source,string root)
        {
            var names = example.Concat(production).Append(startup).ToArray();
            if (names.Any(p=>p == null || !p.EndsWith(".unity",StringComparison.Ordinal)) ||
                names.Select(Path.GetFileNameWithoutExtension).Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Length)
                throw new InvalidDataException("场景同名或路径无效");
            var paths = names.Concat(states).Append(config).Append(factory).Append(Manifest).ToArray();
            var seen = new System.Collections.Generic.HashSet<Guid>();
            foreach (string p in paths)
            {
                if (string.IsNullOrEmpty(p) || !p.StartsWith("Game/",StringComparison.Ordinal) ||
                    p.Contains("..") || p.Contains('\\') || p.Contains(':') || !File.Exists(Path.Combine(source,p)) ||
                    !Guid.TryParseExact(EmberProjectSetup.ReadAssetGuid(Path.Combine(source,p)+".meta"),"N",out var guid) ||
                    guid == Guid.Empty || !seen.Add(guid))
                    throw new InvalidDataException("模板资产或 meta 缺失：" + p);
            }
            ValidateReferences(source);
            if (!Upgrade) return;
            if (EditorBuildSettings.globalScenes.Any(row=>!AssetDatabase.LoadAssetAtPath<SceneAsset>(row.path) ||
                row.guid.ToString() != AssetDatabase.AssetPathToGUID(row.path)))
                throw new InvalidOperationException("请先修复旧清单中的失效场景");
            if (EmberSceneModeService.Declared) throw new InvalidOperationException("旧项目已有部分声明，请先核对");
            if (EmberBuildSceneRegistry.ResolveBootstrap() != "Assets/" + startup)
                throw new InvalidOperationException("自定义入口未映射，保留现场");
            CheckLocal(source, Path.Combine(root,EmberProjectSetup.DeploymentBaselinePath,"Assets"), Path.Combine(root,"Assets"));
        }

        internal void CheckLocal(string source, string baseline, string local)
        {
            foreach (var p in example.Append(config).Append(factory).Append(Manifest))
                if (new[]{"",".meta"}.Any(s => File.Exists(Path.Combine(local,p+s)) || Directory.Exists(Path.Combine(local,p+s))))
                    throw new InvalidOperationException("迁移目标已占用：" + p);
            foreach (var p in production.Concat(states).Append(startup))
            {
                var original = Path.Combine(baseline,p);
                var live = Path.Combine(local,p);
                if (!File.Exists(live) || !File.Exists(original) ||
                    EmberProjectSetup.ReadAssetGuid(original+".meta") != EmberProjectSetup.ReadAssetGuid(live+".meta") ||
                    EmberProjectSetup.ReadAssetGuid(live+".meta") != EmberProjectSetup.ReadAssetGuid(Path.Combine(source,p)+".meta"))
                    throw new InvalidOperationException("无法证明旧业务归属：" + p);
                if (!production.Contains(p) && new[]{"",".meta"}.Any(s=>!DeployedBytes(original+s,p,s,priorDeployment?.version,priorDeployment?.frameworkVersion)
                    .SequenceEqual(File.ReadAllBytes(live+s))))
                    throw new InvalidOperationException("自定义入口或状态覆盖，请先提供适配：" + p);
            }
        }

        internal void CheckContinuity(DeployedTemplateRecord record,EmberSceneMigration prior)
        {
            if (record == null || !record.sceneUpgrade || record.sceneSchema != 1 || template != record.templateId ||
                LegacyId != record.sceneLegacyId || oldSettings != record.sceneLegacySettings ||
                project != record.sceneProject || production?.Length != 3 || prior?.production?.Length != 3 ||
                prior.template != template || prior.project != project || prior.LegacyId != LegacyId ||
                prior.oldSettings != oldSettings || !production.SequenceEqual(prior.production,StringComparer.Ordinal))
                throw new InvalidOperationException("后续升级必须保留旧业务身份和基线中的正式 Main、Gameplay、Settings 对应关系");
        }

        // 基线已由上一版部署封存。新版不能通过重排清单自行指定受保护的业务文件。
        internal string[] VerifyLegacyRoles(string root,string source,DeployedTemplateRecord record)
        {
            var baseline = EmberProjectSetup.ValidateDeploymentBaseline(root,record);
            var file = Path.Combine(baseline,Manifest);
            var prior = File.Exists(file) ? JsonUtility.FromJson<EmberSceneMigration>(File.ReadAllText(file)) : null;
            CheckContinuity(record,prior);
            var seen = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var role in prior.production)
            {
                var original = Path.Combine(baseline,role);
                var local = Path.Combine(root,"Assets",role);
                var id = EmberProjectSetup.ReadAssetGuid(original+".meta");
                if (!File.Exists(original) || !File.Exists(local) || !Guid.TryParseExact(id,"N",out var parsed) ||
                    parsed == Guid.Empty || !seen.Add(id) || EmberProjectSetup.ReadAssetGuid(local+".meta") != id ||
                    EmberProjectSetup.ReadAssetGuid(Path.Combine(source,role)+".meta") != id)
                    throw new InvalidOperationException("旧业务场景归属变化，保留本地：" + role);
            }
            return prior.production;
        }

        internal static void PreserveLegacy(string assets,string source,DeployedTemplateRecord record)
        {
            if (record?.sceneUpgrade != true) return;
            var plan = JsonUtility.FromJson<EmberSceneMigration>(File.ReadAllText(Path.Combine(source,Manifest)));
            string root = Path.GetDirectoryName(Application.dataPath);
            plan.Check(source,root);
            var protectedRoles = plan.VerifyLegacyRoles(root,source,record);
            plan.RequireLegacy(plan.legacyVersion,plan.legacyContentHash,FactoryDigest(Path.Combine(assets,plan.factory)));
            foreach (var p in protectedRoles)
            {
                var local = Path.Combine(root,"Assets",p);
                foreach (var suffix in new[]{"",".meta"}) File.Copy(local+suffix,Path.Combine(assets,p+suffix),true);
            }
        }

        internal void Stage(string assets,string source)
        {
            if (!Upgrade) return;
            Verify();
            ConfirmedGameplay();
            var active = EmberProjectSetup.GetActiveDeployedTemplate();
            RequireLegacy(active.version,active.contentHash,FactoryDigest(Path.Combine(assets,factory)));
            foreach (var suffix in new[]{"",".meta"})
                if (!File.ReadAllBytes(Path.Combine(source,Manifest+suffix)).SequenceEqual(File.ReadAllBytes(Path.Combine(assets,Manifest+suffix))))
                    throw new InvalidOperationException("迁移清单未完整采用");
            Project(assets,source,"Assets");
        }

        byte[] DeployedBytes(string file,string path,string suffix,string version,string framework)
        {
            return suffix=="" && (states.Contains(path) || path==factory)
                ? EmberProjectSetup.ReadDeploymentTemplateBytes(file,version,framework)
                : File.ReadAllBytes(file);
        }

        internal bool MatchesStaged(string path,string suffix,string source,string assets)
        {
            var incoming=Path.Combine(source,path+suffix);
            var staged=File.ReadAllBytes(Path.Combine(assets,path+suffix));
            if (DeployedBytes(incoming,path,suffix,nextDeployment?.version,nextDeployment?.frameworkVersion)
                .SequenceEqual(staged)) return true;
            if (suffix!="" || priorAssets==null || priorDeployment==null || !states.Contains(path)) return false;
            var old=Path.Combine(priorAssets,path);
            // 未发生业务变化的脚本在 Patch 中保留已部署头。只允许准确的旧部署投影。
            return DeployedBytes(old,path,"",nextDeployment.version,nextDeployment.frameworkVersion)
                .SequenceEqual(DeployedBytes(incoming,path,"",nextDeployment.version,nextDeployment.frameworkVersion))
                && DeployedBytes(old,path,"",priorDeployment.version,priorDeployment.frameworkVersion).SequenceEqual(staged);
        }

        internal void Project(string assets,string source,string original)
        {
            foreach (var p in production)
                foreach (var suffix in new[]{"",".meta"})
                    File.Copy(Path.Combine(original,p+suffix),Path.Combine(assets,p+suffix),true);
            foreach (var p in example.Append(config).Append(startup).Append(factory).Concat(states))
                foreach (var suffix in new[]{"",".meta"})
                    if (!MatchesStaged(p,suffix,source,assets))
                        throw new InvalidOperationException("迁移来源未完整采用：" + p);
            var so = Path.Combine(assets,config);
            var projected = ProductionYaml(AppendLevels(File.ReadAllText(so)),oldSettings);
            File.WriteAllText(so,projected);
            if (File.ReadAllText(so)!=projected) throw new IOException("迁移关卡后像不符。");
        }

        internal static string ProductionYaml(string yaml,EmberSettingsPresentation oldSettings)
        {
            var field = new System.Text.RegularExpressions.Regex(@"(?m)^  Mode: 0(?=\r?$)");
            if (field.Matches(yaml).Count != 1) throw new InvalidDataException("模板配置必须是示例模式的文本 SO");
            if (oldSettings != EmberSettingsPresentation.Popup && oldSettings != EmberSettingsPresentation.Additive)
                throw new InvalidDataException("旧设置来源无效");
            var block = new System.Text.RegularExpressions.Regex(@"(?m)^  Production:\r?\n(?:^    [^\n]*(?:\n|$))*");
            var presentation = new System.Text.RegularExpressions.Regex(@"(?m)^    Presentation: [12](?=\r?$)");
            if (block.Matches(yaml).Count != 1 || presentation.Matches(block.Match(yaml).Value).Count != 1)
                throw new InvalidDataException("无法唯一定位正式组的设置声明");
            string projected = block.Replace(yaml,m=>presentation.Replace(m.Value,"    Presentation: "+(int)oldSettings));
            return field.Replace(projected,"  Mode: 1");
        }

        internal void ValidateInstall(EmberSceneModeConfig config,bool upgrade)
        {
            if (!config || config.ProjectId != project || config.Mode != (upgrade ? EmberSceneMode.Production : EmberSceneMode.Example) ||
                config.Schema != 1 || config.Example == null || config.Production == null ||
                (upgrade && (config.Production.Presentation != oldSettings || string.IsNullOrEmpty(legacyVersion) ||
                    string.IsNullOrEmpty(legacyContentHash))) ||
                config.Production.Presentation != EmberSettingsPresentation.Popup &&
                config.Production.Presentation != EmberSettingsPresentation.Additive)
                throw new InvalidOperationException("待迁移：配置来源、旧设置行为不一致");
        }

        [NonSerialized] private (string Path, string Guid)[] editingScenes;

        internal static EmberSceneMigration EditingTarget(string source, string id)
        {
            var plan = JsonUtility.FromJson<EmberSceneMigration>(File.ReadAllText(Path.Combine(source, Manifest)));
            if (plan == null || plan.template != id || plan.project != id || plan.example?.Length != 3 ||
                plan.production?.Length != 3 || plan.states?.Length != 4)
                throw new InvalidDataException("加载模板的场景身份或角色不一致：" + id);
            plan.Check(source, null);
            return plan;
        }

        internal EditorBuildSettingsScene[] EditingRows(EditorBuildSettingsScene[] shared)
        {
            if (shared.Any(row => row.enabled))
                throw new InvalidOperationException("请先核对未归类的启用场景：" + shared.First(row => row.enabled).path);
            var rows = editingScenes.Select(e => new EditorBuildSettingsScene(e.Path, true)
                { guid = new GUID(e.Guid) }).ToList();
            rows.InsertRange(1, shared);
            return rows.ToArray();
        }

        internal void RegisterTarget(EmberBuildSceneDeclarations store,string configGuid,string startupGuid,bool replace)
        {
            if (replace)
            {
                store.origins.Clear();
                store.entries.RemoveAll(e=>ManagedScene(e.lastPath));
                store.enrollmentBefore = store.enrollmentRows = "";
                if (ManagedScene(store.lastPath))
                {
                    store.mode = 0;
                    store.overrideGuid = store.lastPath = "";
                }
            }
            store.modeTemplate = template;
            store.modeProject = project;
            store.modeConfig = configGuid;
            store.modeStartup = startupGuid;
        }

        internal static bool ManagedScene(string path) => !string.IsNullOrEmpty(path) &&
            EmberProjectSetup.BusinessDirectories.Any(dir=>path.StartsWith("Assets/"+dir+"/",StringComparison.Ordinal));

        // 首次部署的业务程序集尚未加载。只允许本次交付、能定位到具体组件槽的脚本等待编译。
        internal sealed class StartupImports
        {
            private readonly HashSet<(string asset, ulong owner, int slot)> _pending = new();
            private readonly string _startup;

            private StartupImports(string startupPath) => _startup = startupPath;

            internal bool Contains(string asset, ulong owner, int slot) => _pending.Contains((asset, owner, slot));

            internal void CheckMissing(UnityEngine.SceneManagement.Scene scene, string path, int missing)
            {
                if (path != _startup || scene.path != path || !UnityEditor.SceneManagement.EditorSceneManager.IsPreviewScene(scene))
                    throw new InvalidOperationException("待编译脚本仅限本次部署的启动预览：" + path);
                foreach (var root in scene.GetRootGameObjects())
                foreach (var node in root.GetComponentsInChildren<Transform>(true))
                {
                    var components = node.GetComponents<Component>();
                    for (int i = 0; i < components.Length; ++i)
                    {
                        if (components[i]) continue;
                        var source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(node.gameObject);
                        string asset = source ? AssetDatabase.GetAssetPath(source) : path;
                        var id = GlobalObjectId.GetGlobalObjectIdSlow(source ? source : node.gameObject);
                        if (!Contains(asset, id.targetObjectId, i))
                            throw new InvalidOperationException($"启动脚本缺失：{asset} / {node.name} / 组件 {i}");
                        missing--;
                    }
                }
                if (missing != 0) throw new InvalidOperationException("无法定位缺失脚本：" + path);
            }

            internal static StartupImports Prepare(string source, string root, string startup,
                Action<string, string> importPrefab, Func<string, bool> externalPrefab, TemplateInfo target = null)
            {
                var result = new StartupImports("Assets/" + startup);
                var assets = new Dictionary<string, string>();
                foreach (string folder in EmberProjectSetup.BusinessDirectories)
                {
                    string dir = Path.Combine(source, folder);
                    if (!Directory.Exists(dir)) continue;
                    EmberTemplateTransaction.ValidateDirectorySafety(dir);
                    foreach (var meta in Directory.EnumerateFiles(dir, "*.meta", SearchOption.AllDirectories))
                    {
                        if (!meta.EndsWith(".cs.meta", StringComparison.Ordinal) &&
                            !meta.EndsWith(".prefab.meta", StringComparison.Ordinal)) continue;
                        string relative = Path.GetRelativePath(source, meta)[..^5].Replace('\\', '/');
                        assets.Add(EmberProjectSetup.ReadAssetGuid(meta), relative);
                    }
                }

                string Verify(string relative)
                {
                    string file = Path.Combine(root, relative);
                    string original = Path.Combine(source, relative);
                    var expected = target == null ? File.ReadAllBytes(original) :
                        EmberProjectSetup.ReadDeploymentTemplateBytes(original, target.version, target.frameworkVersion);
                    if (!File.ReadAllBytes(file).SequenceEqual(expected) ||
                        EmberProjectSetup.ReadAssetGuid(file + ".meta") != EmberProjectSetup.ReadAssetGuid(original + ".meta"))
                        throw new InvalidDataException("启动依赖与本次模板不符：" + file);
                    return file;
                }

                var visiting = new HashSet<string>();
                var done = new HashSet<string>();
                void Visit(string relative, string guid)
                {
                    if (done.Contains(relative)) return;
                    if (!visiting.Add(relative)) throw new InvalidDataException("启动预制体循环引用：" + relative);
                    string[] lines = Lines(Verify(relative));
                    for (int i = 0; i < lines.Length; ++i)
                    {
                        if (lines[i].StartsWith("  m_SourcePrefab:", StringComparison.Ordinal))
                        {
                            var match = System.Text.RegularExpressions.Regex.Match(lines[i],
                                @"^  m_SourcePrefab: \{fileID: 100100000, guid: ([a-f0-9]{32}), type: 3\}$");
                            string id = match.Groups[1].Value;
                            if (match.Success && assets.TryGetValue(id, out string child) && child.EndsWith(".prefab", StringComparison.Ordinal))
                                Visit(child, id);
                            else if (!match.Success || !externalPrefab(id))
                                throw new InvalidDataException("启动预制体缺失：" + relative + " / " + lines[i]);
                        }
                        if (!lines[i].StartsWith("  m_Script:", StringComparison.Ordinal)) continue;
                        var script = System.Text.RegularExpressions.Regex.Match(lines[i],
                            @"^  m_Script: \{fileID: 11500000, guid: ([a-f0-9]{32}), type: 3\}$");
                        if (!script.Success || !assets.TryGetValue(script.Groups[1].Value, out string cs) ||
                            !cs.EndsWith(".cs", StringComparison.Ordinal)) continue;
                        string file = Verify(cs);
                        int begin = Array.FindLastIndex(lines, i, l => l.StartsWith("--- ", StringComparison.Ordinal));
                        if (begin < 0 || !lines[begin].StartsWith("--- !u!114 &", StringComparison.Ordinal))
                            throw new InvalidDataException("启动脚本组件不明：" + cs);
                        var part = lines.Skip(begin).Take(1).Concat(lines.Skip(begin + 1)
                            .TakeWhile(l => !l.StartsWith("--- ", StringComparison.Ordinal))).ToArray();
                        string name = Path.GetFileNameWithoutExtension(file);
                        if (!Field(part, "m_EditorClassIdentifier").EndsWith("." + name, StringComparison.Ordinal) ||
                            !System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(file), @"\bclass\s+" +
                                System.Text.RegularExpressions.Regex.Escape(name) + @"\b"))
                            throw new InvalidDataException("启动脚本类型与来源不符：" + cs);
                        var owner = Owner(lines, part, false);
                        int slot = Array.IndexOf(owner.Where(l => l.StartsWith("  - component:", StringComparison.Ordinal)).ToArray(),
                            "  - component: {fileID: " + part[0].Split('&')[1] + "}");
                        if (slot < 0 || !ulong.TryParse(Field(part, "m_GameObject")[9..^1], out var objectId) ||
                            !result._pending.Add(("Assets/" + relative, objectId, slot)))
                            throw new InvalidDataException("启动脚本挂载位置不明：" + cs);
                    }
                    if (guid != null) importPrefab("Assets/" + relative, guid);
                    visiting.Remove(relative);
                    done.Add(relative);
                }
                Visit(startup, null);
                return result;
            }
        }

        internal string[] InstallAssetPaths(string root, bool upgrade)
        {
            // 清单反序列化后没有预览期的 sourceEntries。按实际落盘的配置重建全部直引，
            // 先导入两组角色和额外场景，最后才允许 Unity 解析配置与启动场景。
            // 旧项目升级已改写为正式模式，保留其独立的旧关卡迁移校验。
            if (!upgrade) ValidateReferences(root);
            var roles = upgrade
                ? example.Concat(production).Select(p => "Assets/" + p)
                : sourceEntries.Skip(1).Select(entry => entry.Path);
            return roles.Append("Assets/" + config).Append("Assets/" + startup).ToArray();
        }

        internal static void Install(EmberSceneMigrationJournal journal,bool replace=false, string firstSource=null,
            TemplateInfo target=null)
        {
            journal.VerifyBefore();
            EmberEditorMetadataCache.ValidateNow();
            var record = EmberProjectSetup.GetActiveDeployedTemplate();
            if (record?.sceneSchema != 1) throw new InvalidOperationException("部署记录没有场景接入凭据");
            if (EmberProjectSetup.IsEmbeddedPackage()) throw new InvalidOperationException("框架开发仓库不能执行迁移");
            var store = EmberBuildSceneDeclarations.instance;
            if (!replace && !string.IsNullOrEmpty(store.modeProject))
            {
                EmberSceneModeService.Resolve().Check();
                return;
            }
            var plan = JsonUtility.FromJson<EmberSceneMigration>(File.ReadAllText("Assets/" + Manifest));
            if (plan.project != record.sceneProject || record.templateId != plan.template)
                throw new InvalidOperationException("待迁移：部署身份不符");
            var path = "Assets/" + plan.config;
            var installPaths = plan.InstallAssetPaths("Assets", record.sceneUpgrade);
            var imports = firstSource == null ? null : StartupImports.Prepare(firstSource, "Assets", plan.startup,
                (asset, guid) =>
                {
                    AssetDatabase.ImportAsset(asset, ImportAssetOptions.ForceSynchronousImport);
                    if (AssetDatabase.GUIDToAssetPath(guid) != asset || !AssetDatabase.LoadAssetAtPath<GameObject>(asset))
                        throw new InvalidDataException("启动预制体导入失败：" + asset);
                }, guid =>
                {
                    string asset = AssetDatabase.GUIDToAssetPath(guid);
                    return !string.IsNullOrEmpty(asset) && AssetDatabase.LoadAssetAtPath<GameObject>(asset);
                }, target);
            foreach (var asset in installPaths)
                AssetDatabase.ImportAsset(asset, ImportAssetOptions.ForceSynchronousImport);
            var config = AssetDatabase.LoadAssetAtPath<EmberSceneModeConfig>(path);
            plan.ValidateInstall(config,record.sceneUpgrade);
            CheckIdentity(record,config);
            if (record.sceneUpgrade && record.sceneLegacyId != plan.LegacyId)
                throw new InvalidOperationException("待迁移：工厂身份与已核对的来源不一致");
            var configGuid=AssetDatabase.AssetPathToGUID(path);
            var startupGuid=AssetDatabase.AssetPathToGUID("Assets/" + plan.startup);
            journal.VerifyBefore();
            plan.RegisterTarget(store,configGuid,startupGuid,replace);

            journal.RegistryChanged();
            var r = EmberSceneModeService.Read(null, null, false, imports);
            r.Check();
            if (!record.sceneUpgrade && !r.Proof.Entries.SequenceEqual(plan.sourceEntries))
                throw new InvalidOperationException("已导入场景的角色、GUID 或路径与配置不符：" + path);
            if (!r.Proof.Entries.Skip(1).Take(6).Select(x=>x.Path).SequenceEqual(
                plan.example.Concat(plan.production).Select(p=>"Assets/"+p)))
                throw new InvalidOperationException("角色直引不符");
            EmberBuildSceneRegistry.Synchronize(true,journal,replace, imports: imports);
        }
    }
}

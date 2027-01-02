using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using System.Text.RegularExpressions;

namespace Ember.Core.Editor
{
    public static partial class EmberProjectSetup
    {
        internal static void VerifyMaintenanceDeclaration(TemplateInfo item)
        {
            var declaration = item.migrations?.SingleOrDefault(EmberSceneMigration.IsHandler);
            if (declaration == null || declaration.version != 1 || declaration.templateId != item.id ||
                !IsForwardTemplatePatch(declaration.fromVersion,declaration.introducedIn) ||
                !Regex.IsMatch(declaration.fromSealHash ?? "", "^[a-f0-9]{32}$") ||
                !Regex.IsMatch(declaration.targetContentHash ?? "", "^[a-f0-9]{32}$") ||
                !Regex.IsMatch(declaration.structureSha256 ?? "", "^[A-F0-9]{64}$") ||
                !Regex.IsMatch(declaration.manifestSha256 ?? "", "^[A-F0-9]{64}$") ||
                !Regex.IsMatch(declaration.factorySha256 ?? "", "^[A-F0-9]{64}$") ||
                declaration.introducedIn == item.version && declaration.targetContentHash != item.versionedContentHash)
                throw new InvalidDataException("缺失或无效的迁移封存凭据，请恢复原声明：" + item.id);
        }

        // 维护允许非契约内容修改和原目录内的纯新增。旧 seal 始终独立核对。
        internal static void VerifyMaintenanceContent(TemplateInfo child, EmberTemplateBaselineManifest seal,
            EmberTemplateBaselineManifest actual, EmberSceneMigration roles)
        {
            var declaration = child.migrations?.SingleOrDefault(EmberSceneMigration.IsHandler);
            if (declaration == null || declaration.templateId != child.id || roles.project != child.id ||
                roles.template != child.id || seal == null || seal.templateId != child.id ||
                seal.templateVersion != child.version || seal.treeHash != child.versionedContentHash ||
                seal.hashVersion != EmberContentHash.CurrentVersion || seal.hashVersion != actual.hashVersion ||
                EmberTemplateBaseline.ComputeManifestTree(seal,seal.hashVersion) != seal.treeHash ||
                declaration.introducedIn == child.version && declaration.targetContentHash != seal.treeHash)
                throw new InvalidDataException("缺少子级独立封存或声明不匹配，请恢复原件：" + child.id);
            var locked = new HashSet<string>(roles.production.Concat(roles.example).Concat(roles.states)
                .Append(roles.config).Append(roles.startup).Append(roles.factory).Append(EmberSceneMigration.Manifest),StringComparer.Ordinal);
            var files = actual.files.ToDictionary(f => f.path,StringComparer.Ordinal);
            foreach (var prior in seal.files)
            {
                if (!files.TryGetValue(prior.path,out var current) || prior.guid != current.guid ||
                    (prior.path.EndsWith(".meta",StringComparison.OrdinalIgnoreCase) || locked.Contains(prior.path))
                    && prior.hash != current.hash)
                    throw new InvalidDataException("兼容维护不能删除、换 GUID 或修改场景契约，请恢复：" + prior.path);
                files.Remove(prior.path);
            }
            var directories = new HashSet<string>(seal.directories,StringComparer.Ordinal);
            directories.SymmetricExceptWith(actual.directories);
            if (directories.Count > 0)
                throw new InvalidDataException("目录变化须另定结构迁移：" + directories.First());
            if (files.Count == 0) return;
            var existing = new HashSet<string>(seal.directories, StringComparer.Ordinal);
            var used = new HashSet<string>(seal.files.Select(f => f.guid), StringComparer.OrdinalIgnoreCase);
            foreach (var file in files.Values)
            {
                bool meta = file.path.EndsWith(".meta", StringComparison.OrdinalIgnoreCase);
                string asset = meta ? file.path.Substring(0, file.path.Length - 5) : file.path;
                int slash = asset.LastIndexOf('/');
                if (slash <= 0 || !existing.Contains(asset.Substring(0, slash)) ||
                    !files.TryGetValue(meta ? asset : asset + ".meta", out var pair) ||
                    file.guid != pair.guid || !Guid.TryParseExact(file.guid, "N", out var guid) ||
                    guid == Guid.Empty || !meta && !used.Add(file.guid))
                    throw new InvalidDataException("仅允许在已有目录内新增配对且 GUID 唯一的资源：" + file.path);
            }
        }

        internal static void VerifyMaintenanceEdge(TemplateInfo child,TemplateInfo parent,
            EmberTemplateBaselineManifest snapshot,bool pointerOnly = false)
        {
            if (child.parentId != parent.id || snapshot.templateId != parent.id ||
                child.parentContentHash != snapshot.treeHash || snapshot.treeHash != parent.contentHash ||
                parent.versionedContentHash != parent.contentHash || !pointerOnly &&
                (child.parentVersion != parent.version || child.frameworkVersion != parent.frameworkVersion))
                throw new InvalidDataException("父快照、封存或指针不同步，保护草稿后核对父变化：" + child.id);
        }

        internal static void CheckParentIdentity(TemplateInfo item,string assets)
        {
            if (item == null) throw new InvalidDataException("缺少模板身份");
            string snapshot = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(assets)), "ParentSnapshot~");
            if (string.IsNullOrEmpty(item.parentId))
            {
                if (!string.IsNullOrEmpty(item.parentVersion) || !string.IsNullOrEmpty(item.parentContentHash) ||
                    Directory.Exists(snapshot) || File.Exists(snapshot))
                    throw new InvalidDataException("父身份缺失，请恢复父指针和快照：" + item.id);
            }
            else if (string.IsNullOrEmpty(item.parentVersion) || string.IsNullOrEmpty(item.parentContentHash) ||
                !Directory.Exists(Path.Combine(snapshot,"Assets")))
                throw new InvalidDataException("派生身份不完整，请恢复父指针和快照：" + item.id);
        }

        internal static IEnumerable<TemplateInfo> MaintenanceChain(TemplateInfo child)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var package = GetResolvedPath(PACKAGE);
            for (var item = child; item != null;)
            {
                ValidateNewTemplateId(item.id);
                if (GetTemplates().Count(t => t.id == item.id) != 1) throw new InvalidDataException("模板缺失或重复：" + item.id);
                if (!seen.Add(item.id)) throw new InvalidDataException("父链循环：" + item.id);
                var disk = ReadTemplateJson(package,item.id);
                if (disk == null || disk.id != item.id || JsonUtility.ToJson(disk) != JsonUtility.ToJson(item))
                    throw new InvalidDataException("模板身份或预览后元数据变化：" + item.id);
                CheckParentIdentity(disk,GetTemplateAssetsPath(disk.id));
                yield return disk;
                if (string.IsNullOrEmpty(disk.parentId)) yield break;
                ValidateNewTemplateId(disk.parentId);
                item = ReadTemplateJson(package,disk.parentId);
                if (item == null || item.id != disk.parentId) throw new InvalidDataException("缺失或冒用父模板：" + disk.parentId);
            }
        }

        static string SnapshotRoot(TemplateInfo info) =>
            Path.Combine(Path.GetDirectoryName(GetTemplateAssetsPath(info.id)), "ParentSnapshot~", "Assets");

        static void VerifyMaintenanceSource(TemplateInfo child, EmberTemplateBaselineManifest seal,
            EmberTemplateBaselineManifest actual,string source)
        {
            if (!File.Exists(Path.Combine(source,EmberSceneMigration.Manifest)))
                throw new InvalidDataException("缺少适配清单，请恢复原件或使用 derived_adapt");
            EmberSceneMigration.CheckRetainedSource(source,child,child);
            var roles = JsonUtility.FromJson<EmberSceneMigration>(File.ReadAllText(Path.Combine(source,EmberSceneMigration.Manifest)));
            VerifyMaintenanceContent(child,seal,actual,roles);
            CheckDerivedSource(source,child);
        }

        internal static EmberTemplateBaselineManifest GuardDerivedStored(TemplateInfo child,
            bool includeLive = false,bool pointerOnly = false)
        {
            var assets = GetTemplateAssetsPath(child.id);
            CheckParentIdentity(child,assets);
            if (string.IsNullOrEmpty(child.parentId))
                return IsStructureDraft(child) ? ReadStructureDraft(child,assets) : null;
            return GuardDerivedStored(MaintenanceChain(child).ToArray(),assets,includeLive ? Application.dataPath : null,pointerOnly);
        }

        internal static EmberTemplateBaselineManifest GuardDerivedStored(TemplateInfo[] chain,string assets,
            string live = null,bool pointerOnly = false)
        {
            var child = chain[0];
            var templates = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(assets)));
            string Source(TemplateInfo t) => Path.Combine(templates,t.id,"Assets");
            string Snapshot(TemplateInfo t) => Path.Combine(templates,t.id,"ParentSnapshot~","Assets");
            foreach (var item in chain)
            {
                ValidateNewTemplateId(item.id);
                CheckParentIdentity(item,Source(item));
            }
            if (!string.IsNullOrEmpty(chain.Last().parentId) || chain.Select(t=>t.id).Distinct().Count() != chain.Length)
                throw new InvalidDataException("父链不完整或存在重复身份");
            if (string.IsNullOrEmpty(child.parentId)) return null;
            var seal = EmberTemplateBaseline.ReadSeal(Path.GetDirectoryName(assets),out var error);
            if (!(live != null && EmberSceneMigration.Involved(live,null)) &&
                !chain.Any(item => EmberSceneMigration.Involved(Source(item),item) ||
                    !string.IsNullOrEmpty(item.parentId) && EmberSceneMigration.Involved(Snapshot(item),null)) &&
                seal?.files.Any(f => f.path == EmberSceneMigration.Manifest) != true) return null;
            if (seal == null || child.migrations?.Count(EmberSceneMigration.IsHandler) != 1)
                throw new InvalidDataException("EMB-2113 首次适配请使用 derived_adapt，缺失原件请恢复。" + error);
            foreach (var item in chain) VerifyMaintenanceDeclaration(item);
            if (pointerOnly && child.contentHash != child.versionedContentHash)
                throw new InvalidDataException("父指针更新不得夹带草稿");
            for (int i = 1; i < chain.Length; i++)
            {
                var parent = chain[i];
                var item = chain[i-1];
                var parentAssets = Source(parent);
                var incoming = EmberTemplateBaseline.Capture(parentAssets,parent);
                var parentSeal = EmberTemplateBaseline.ReadSeal(Path.GetDirectoryName(parentAssets),out var parentError);
                // 已验证的结构草稿不推进父指针，子模板仍以旧封存及独立快照为准。
                if (!pointerOnly && IsStructureDraft(parent))
                {
                    if (incoming.treeHash != parent.contentHash)
                        throw new InvalidDataException("父结构草稿与实树不匹配。");
                    VerifyStructure(parent, parentSeal, incoming, parentAssets);
                    parent = EmberTemplateInheritanceEngine.Clone(parent);
                    parent.contentHash = parent.versionedContentHash;
                }
                RequireDerivedSeal(parent,parentSeal,incoming,parentError);
                var snapshot = EmberTemplateBaseline.Capture(Snapshot(item),parent);
                VerifyMaintenanceEdge(item,parent,snapshot,pointerOnly && i == 1);
                RequireDerivedSeal(parent,incoming,snapshot,null);
                EmberSceneMigration.CheckRetainedSource(parentAssets,parent,parent);
                CheckDerivedSource(parentAssets,parent);
            }
            if (!EmberTemplateInheritanceEngine.TryValidateTemplateAssets(assets,out var diskHash,out var issue) ||
                diskHash != child.contentHash) throw new InvalidDataException("派生存储树或 GUID 无效：" + issue);
            var stored = EmberTemplateBaseline.Capture(assets,child);
            if (IsStructureDraft(child)) VerifyStructure(child, seal, stored, assets);
            else VerifyMaintenanceSource(child,seal,stored,assets);
            return seal;
        }

        internal static string GuardDerivedSave(TemplateInfo child)
        {
            var seal = GuardDerivedStored(child,true);
            if (seal == null) return null;
            EnsureEditingCopyCanSave(child);
            return GuardDerivedSave(child,seal,DerivedProjection(child),Application.dataPath,ToFullPath(EditingRecordPath));
        }

        internal static string GuardDerivedSave(TemplateInfo child,EmberTemplateBaselineManifest seal,
            EmberTemplateBaselineManifest live,string source,string editingPath)
        {
            var record = JsonUtility.FromJson<EditingTemplateRecord>(File.ReadAllText(editingPath));
            if (record.templateId != child.id || record.templateVersion != child.version || record.contentHash != child.contentHash)
                throw new InvalidDataException("作者身份漂移，请保护草稿并重新核对编辑记录");
            VerifyMaintenanceSource(child,seal,live,source);
            return live.treeHash;
        }

        internal static void VerifyMaintenanceVersion(TemplateInfo original,TemplateInfo updated)
        {
            if (original.contentHash == original.versionedContentHash ||
                updated.version != EmberTemplateInheritanceEngine.BuildBumpedMetadata(original,2).version ||
                updated.contentHash != original.contentHash || updated.versionedContentHash != original.contentHash ||
                updated.parentId != original.parentId || updated.parentVersion != original.parentVersion ||
                updated.parentContentHash != original.parentContentHash ||
                !original.migrations.Select(m=>JsonUtility.ToJson(m)).SequenceEqual(updated.migrations.Select(m=>JsonUtility.ToJson(m))))
                throw new InvalidDataException("派生维护只封存已保存的变化，限下一补丁，保留父指针和原声明。");
        }

        internal static void GuardDerivedVersion(TemplateInfo original,TemplateInfo updated,string assets)
        {
            CheckParentIdentity(original,assets);
            if (string.IsNullOrEmpty(original.parentId)) return;
            var templates = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(assets)));
            var lineage = new List<TemplateInfo> { original };
            while (!string.IsNullOrEmpty(lineage.Last().parentId))
            {
                var id = lineage.Last().parentId;
                ValidateNewTemplateId(id);
                var parent = JsonUtility.FromJson<TemplateInfo>(File.ReadAllText(Path.Combine(templates,id,"template.json")));
                if (parent.id != id || lineage.Any(t=>t.id == id))
                    throw new InvalidDataException("父身份不一致或循环");
                lineage.Add(parent);
            }
            if (GuardDerivedStored(lineage.ToArray(),assets) == null)
                throw new InvalidDataException("必须核验派生模板自身已适配的正式原件");
            VerifyMaintenanceVersion(original,updated);
        }

        internal static void GuardDerivedConsumption(TemplateInfo target,string source)
        {
            if (target == null || !EmberSceneMigration.Involved(source,target)) return;
            CheckParentIdentity(target,source);
            if (IsStructureDraft(target)) throw new InvalidDataException("结构草稿封存前不得消费。");
            if (!string.IsNullOrEmpty(target.parentId) && target.contentHash != target.versionedContentHash &&
                EmberSceneMigration.Involved(source,target))
                throw new InvalidDataException("派生场景模板草稿不得消费，请先核验并封存子级版本。");
            if (!string.IsNullOrEmpty(target.parentId) && target.migrations.Any(EmberSceneMigration.IsHandler) &&
                Path.GetFullPath(source)==Path.GetFullPath(GetTemplateAssetsPath(target.id)))
            {
                var seal=GuardDerivedStored(target);
                if (seal==null || seal.treeHash!=target.contentHash)
                    throw new InvalidDataException("消费端缺少已验证派生来源");
            }
        }

        internal static Action GuardPointerWrite(TemplateInfo child,TemplateInfo parent)
        {
            if (GuardDerivedStored(child,pointerOnly:true) == null) return null;
            if (parent.id != child.parentId || parent.contentHash != child.parentContentHash ||
                JsonUtility.ToJson(parent) != JsonUtility.ToJson(MaintenanceChain(child).Skip(1).First()))
                throw new InvalidDataException("纯指针更新的目标父级不匹配");
            var verify = FreezeMaintenance(child);
            return () => { verify(); GuardDerivedStored(child,pointerOnly:true); };
        }

        internal static void CommitAuthorSave(string stagedAssets,string stagedMetadata,string stagedEditing,
            string templateRoot,string editingPath,EmberTemplateCommitOptions options,Action beforeWrite,Action<int> fault = null)
        {
            EmberTemplateTransaction.CommitPreparedTargets(new[]
            {
                new TemplateTransactionTarget(stagedAssets,Path.Combine(templateRoot,"Assets")),
                new TemplateTransactionTarget(stagedMetadata,Path.Combine(templateRoot,"template.json")),
                new TemplateTransactionTarget(stagedEditing,editingPath)
            },fault,options,beforeWrite);
        }

        static Action FreezeMaintenance(TemplateInfo child)
        {
            var snapshots = MaintenanceChain(child).Select(item => Path.GetDirectoryName(GetTemplateAssetsPath(item.id)))
                .Append(ToFullPath(EditingRecordPath)).ToDictionary(path=>path,EmberTemplateRawTree.Capture);
            return () =>
            {
                foreach (var pair in snapshots) pair.Value.Verify(pair.Key);
            };
        }
    }
}

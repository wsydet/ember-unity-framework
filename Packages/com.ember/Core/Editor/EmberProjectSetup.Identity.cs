// Copyright (c) 2026 Ember Unity Framework. All rights reserved.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Ember.Basic.LitJson;
using Ember.UPMManager.Editor;
using UnityEditor;

namespace Ember.Core.Editor
{
    public static partial class EmberProjectSetup
    {
        #region 内部参数
        internal sealed class TemplateIdentity
        {
            internal string Id, Version;
            internal readonly HashSet<string> Ancestors = new(StringComparer.Ordinal);
        }
        internal static TemplateIdentity CurrentIdentity => EmberEditorMetadataCache.Get("formal-identity", BuildIdentity);
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static TemplateIdentity BuildIdentity()
        {
            bool embedded = IsEmbeddedPackage();
            var editing = embedded ? GetEditingTemplate() : null;
            var deployed = embedded ? null : GetActiveDeployedTemplate();
            if (editing == null && deployed == null) return new TemplateIdentity();
            return BuildIdentity(embedded, editing, deployed, CachedTemplates);
        }

        internal static TemplateIdentity BuildIdentity(bool embedded, EditingTemplateRecord editing,
            DeployedTemplateRecord deployed, IReadOnlyList<TemplateInfo> templates)
        {
            var identity = new TemplateIdentity();
            string id = embedded ? editing?.templateId : deployed?.templateId;
            string version = embedded ? editing?.templateVersion : deployed?.version;
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(version)
                || string.IsNullOrWhiteSpace(embedded ? editing?.contentHash : deployed?.contentHash)) return identity;
            if (!IsTemplateActiveForIdentity(id, embedded, editing?.templateId, deployed?.templateId, templates)) return identity;
            identity.Id = id; identity.Version = version;
            while (!string.IsNullOrEmpty(id))
            {
                var template = templates.Single(t => t.id == id);
                if (string.IsNullOrWhiteSpace(template.version) || string.IsNullOrWhiteSpace(template.contentHash))
                    return new TemplateIdentity();
                identity.Ancestors.Add(id);
                id = template.parentId;
            }
            return identity;
        }
        #endregion
        // --------------------------------------------------------
        #region 旧部署记录认定

        // 测试只替换认定入口的两个输入根，不改变项目正式身份或其他事务的目录。
        [ThreadStatic] private static string _legacyFixtureRoot;

        internal static string LegacyFixtureRoot
        {
            get => _legacyFixtureRoot;
            set
            {
                if (value != null)
                {
                    var temp = Path.GetFullPath(UnityEngine.Application.temporaryCachePath);
                    value = Path.GetFullPath(value);
                    if (Path.GetDirectoryName(value) != temp || !Path.GetFileName(value).StartsWith("ember-legacy-", StringComparison.Ordinal))
                        throw new ArgumentException("认定夹具必须使用独立临时目录。");
                    EmberTemplateTransaction.ValidatePathLinks(value);
                }
                _legacyFixtureRoot = value;
            }
        }

        internal sealed class LegacyCandidate
        {
            internal readonly string Id, Version, Reason;

            internal LegacyCandidate(DeployedTemplateRecord record, string reason)
            {
                Id = record.templateId;
                Version = record.version;
                Reason = reason;
            }
        }

        /// <summary>一次认定审阅。每次从磁盘解析，确认绑定原始字节和包内身份输入。</summary>
        internal sealed class LegacyReview
        {
            private readonly string _path;
            private readonly string _inputs;
            private readonly JsonData _document;
            private readonly List<LegacyCandidate> _candidates = new();
            internal IReadOnlyList<LegacyCandidate> Candidates => _candidates;

            internal LegacyReview()
            {
                string root = LegacyFixtureRoot ?? Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, ".."));
                string catalog = LegacyFixtureRoot == null
                    ? Path.Combine(EmberEditorMetadataCache.Package.resolvedPath, "Templates~")
                    : Path.Combine(root, "Catalog");
                if (LegacyFixtureRoot == null && IsEmbeddedPackage())
                    throw new InvalidOperationException("仅消费项目可以认定旧部署记录。");

                _path = Path.Combine(root, DeployedRecordsPath);
                EmberTemplateTransaction.ValidatePathLinks(_path);
                byte[] original = File.ReadAllBytes(_path);
                string json = Decode(original);
                _document = ReadDocument(json);
                var data = UnityEngine.JsonUtility.FromJson<DeployedTemplatesData>(json);
                if (data?.records == null || !EmberProjectCenterReader.ValidRecords(data.records)
                    || data.records.Count != _document["records"].Count)
                    throw new InvalidOperationException("部署记录损坏或身份重复。");
                if (data.records.Count < 2 || !string.IsNullOrEmpty(data.activeTemplateId))
                    throw new InvalidOperationException("仅未指定活动模板的多条旧记录可认定。");

                bool owned = EmberAISkillInstaller.HasTemplateSkillOwnership(root);
                var inputs = new StringBuilder(_path).AppendLine().AppendLine(catalog).AppendLine(Digest(original)).AppendLine(owned.ToString());
                var templates = ReadCatalog(catalog, inputs);
                _inputs = inputs.ToString();
                foreach (var record in data.records)
                {
                    string reason = CandidateProblem(record, templates);
                    if (owned) reason = (reason == null ? "" : reason + "；") + "已有模板或项目 Skill 所有权，不能仅修改活动身份";
                    _candidates.Add(new LegacyCandidate(record, reason));
                }
            }

            private static string Decode(byte[] bytes) =>
                new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF');

            private static string Digest(byte[] bytes)
            {
                using var sha = System.Security.Cryptography.SHA256.Create();
                return Convert.ToBase64String(sha.ComputeHash(bytes));
            }

            private static JsonData ReadDocument(string json)
            {
                try
                {
                    // 两种解析器对重复字段的覆盖顺序可能不同，先拒绝歧义输入。
                    var keys = new Stack<HashSet<string>>();
                    var scan = new JsonReader(json) { AllowComments = false, AllowSingleQuotedStrings = false };
                    while (scan.Read())
                    {
                        if (scan.Token == JsonToken.ObjectStart) keys.Push(new HashSet<string>(StringComparer.Ordinal));
                        if (scan.Token == JsonToken.ObjectEnd) keys.Pop();
                        if (scan.Token == JsonToken.PropertyName && !keys.Peek().Add((string)scan.Value))
                            throw new InvalidDataException();
                    }
                    var reader = new JsonReader(json) { AllowComments = false, AllowSingleQuotedStrings = false };
                    var doc = JsonMapper.ToObject(reader);
                    if (doc == null || !doc.IsObject || !doc.ContainsKey("records") || doc["records"]?.IsArray != true
                        || reader.Read() || doc.ContainsKey("activeTemplateId") && doc["activeTemplateId"] != null
                            && (!doc["activeTemplateId"].IsString || !string.IsNullOrEmpty((string)doc["activeTemplateId"])))
                        throw new InvalidDataException();
                    for (int i = 0; i < doc["records"].Count; i++)
                    {
                        var row = doc["records"][i];
                        if (row?.IsObject != true || !row.ContainsKey("templateId") || row["templateId"]?.IsString != true)
                            throw new InvalidDataException();
                        foreach (string key in new[] { "version", "contentHash" })
                            if (row.ContainsKey(key) && row[key] != null && !row[key].IsString)
                                throw new InvalidDataException();
                    }
                    return doc;
                }
                catch (Exception error)
                {
                    throw new InvalidOperationException("旧部署记录损坏或已有活动身份，请重新核对。", error);
                }
            }

            private static List<TemplateInfo> ReadCatalog(string root, StringBuilder inputs)
            {
                EmberTemplateTransaction.ValidatePathLinks(root);
                var templates = new List<TemplateInfo>();
                if (!Directory.Exists(root)) return templates;
                var invalid = new HashSet<string>(StringComparer.Ordinal);
                foreach (string dir in Directory.GetDirectories(root).OrderBy(p => p, StringComparer.Ordinal))
                {
                    string name = Path.GetFileName(dir);
                    if (name.StartsWith(".", StringComparison.Ordinal) || name.EndsWith("~", StringComparison.Ordinal)) continue;
                    inputs.AppendLine(name);
                    try
                    {
                        string metadata = Path.Combine(dir, "template.json");
                        EmberTemplateTransaction.ValidatePathLinks(metadata);
                        byte[] bytes = File.ReadAllBytes(metadata);
                        inputs.AppendLine(Digest(bytes));
                        var template = UnityEngine.JsonUtility.FromJson<TemplateInfo>(Decode(bytes));
                        if (template == null) throw new InvalidDataException();
                        if (template.id != name)
                        {
                            invalid.Add(template.id);
                            throw new InvalidDataException();
                        }
                        ValidateNewTemplateId(name);
                        string assets = Path.Combine(dir, "Assets");
                        EmberTemplateTransaction.ValidatePathLinks(assets);
                        if (!Directory.Exists(assets)) throw new InvalidDataException();
                        templates.Add(template);
                        inputs.AppendLine("ok");
                    }
                    catch (Exception ex) when (ex is IOException || ex is ArgumentException
                        || ex is InvalidDataException || ex is UnauthorizedAccessException)
                    {
                        inputs.AppendLine("invalid");
                        invalid.Add(name);
                    }
                }
                templates.RemoveAll(t => invalid.Contains(t.id));
                return templates;
            }

            private static string CandidateProblem(DeployedTemplateRecord record, List<TemplateInfo> templates)
            {
                if (string.IsNullOrWhiteSpace(record.version)) return "缺少历史版本";
                if (string.IsNullOrWhiteSpace(record.contentHash)) return "缺少历史 contentHash";
                if (!templates.Any(t => t.id == record.templateId)) return "模板目录缺失或元数据无效";
                // 历史 hash 只作为历史凭据，不能用当前包的内容补齐或要求两者一致。
                return BuildIdentity(false, null, record, templates).Id == record.templateId
                    ? null : "父链缺失、循环或模板身份不完整";
            }

            private void Require(string id)
            {
                var candidate = _candidates.Find(item => item.Id == id);
                if (candidate == null || candidate.Reason != null)
                    throw new InvalidOperationException(candidate?.Reason ?? "候选不存在，请重新核对。");
            }

            internal void Confirm(string id)
            {
                Require(id);
                var current = Recheck(id, "");
                EmberProjectOperationGate.EnsureAvailable();
                string owner = "legacy-" + Guid.NewGuid().ToString("N");
                EmberProjectOperationGate.Reserve(owner);
                bool entered = false;
                try
                {
                    EmberProjectOperationGate.Enter(owner);
                    entered = true;
                    current._document["activeTemplateId"] = id;
                    string updated = current._document.ToJson();
                    var proposed = UnityEngine.JsonUtility.FromJson<DeployedTemplatesData>(updated);
                    if (ResolveActiveDeployment(proposed)?.templateId != id)
                        throw new InvalidOperationException("拟认定的活动身份无法解析。");
                    // 在暂存之前及原事务真正替换记录之前分别重读，所有权只覆盖本次同步调用。
                    Recheck(id, owner);
                    EmberProjectOperationGate.ConfigureWriteGuard(() => Recheck(id, owner));
                    WriteDeploymentData(_path, updated);
                }
                finally
                {
                    if (entered) EmberProjectOperationGate.Exit();
                    EmberProjectOperationGate.Release(owner);
                }
            }

            private LegacyReview Recheck(string id, string expectedOwner)
            {
                string owner = EmberProjectOperationGate.Owner;
                string blocked = EmberProjectCommandPolicy.Block(false, owner == expectedOwner ? null : owner,
                    EditorApplication.isCompiling, EditorApplication.isUpdating,
                    EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode);
                if (blocked != null || owner != expectedOwner)
                    throw new InvalidOperationException(blocked ?? "认定操作占用已变化。");
                EmberEditorMetadataCache.ValidateNow();
                var current = new LegacyReview();
                if (current._inputs != _inputs)
                    throw new InvalidOperationException("部署记录、目录或所有权已变化，请刷新后重新核对。");
                current.Require(id);
                return current;
            }
        }

        #endregion

        #region 外部方法

        /// <summary>当前正式编辑/部署模板是否为指定模板或其派生模板。只读，不回退到另一环境的记录。</summary>
        public static bool IsTemplateActive(string templateId)
        {
            try
            {
                return templateId != null && CurrentIdentity.Ancestors.Contains(templateId);
            }
            catch (Exception) { return false; }
        }

        internal static bool IsTemplateActiveForIdentity(string templateId, bool embedded,
            string editingId, string deployedId, IReadOnlyList<TemplateInfo> templates)
        {
            if (string.IsNullOrEmpty(templateId) || templates == null) return false;
            string id = embedded ? editingId : deployedId;
            var visited = new HashSet<string>(StringComparer.Ordinal);
            bool matches = false;
            while (!string.IsNullOrEmpty(id) && visited.Add(id))
            {
                TemplateInfo current = null;
                foreach (var candidate in templates)
                {
                    if (candidate == null || !string.Equals(candidate.id, id, StringComparison.Ordinal)) continue;
                    if (current != null) return false;
                    current = candidate;
                }
                if (current == null) return false;
                if (string.Equals(id, templateId, StringComparison.Ordinal)) matches = true;
                id = current.parentId;
            }
            // 命中当前节点后仍校验到根，不能授权断链或循环中的模板。
            return string.IsNullOrEmpty(id) && matches;
        }

        #endregion
    }
}

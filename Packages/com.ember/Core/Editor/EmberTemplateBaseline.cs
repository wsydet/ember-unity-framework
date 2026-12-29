// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
// Package: com.ember

using System;
using System.Collections.Generic;
using System.IO;
using File = Ember.UPMManager.Editor.EmberTemplateFileSystem.File;
using Directory = Ember.UPMManager.Editor.EmberTemplateFileSystem.Directory;
using System.Linq;
using System.Text;
using Ember.Basic;
using UnityEngine;

namespace Ember.Core.Editor
{
    /// <summary>baseline.json 的读取状态；Stale 表示"过期缓存"，可据基线副本与部署记录重建。</summary>
    internal static class EmberTemplateBaselineStates
    {
        /// <summary>没有 baseline.json：legacy 基线，沿用整份副本校验。</summary>
        internal const string Missing = "Missing";

        /// <summary>身份与自洽校验均通过。</summary>
        internal const string Fresh = "Fresh";

        /// <summary>自洽但与部署记录身份不一致：按缓存重建。</summary>
        internal const string Stale = "Stale";

        /// <summary>逐文件清单与自己的 treeHash 不符：视为被篡改，拒绝使用。</summary>
        internal const string Inconsistent = "Inconsistent";

        /// <summary>无法解析或 formatVersion 不支持：拒绝使用。</summary>
        internal const string Corrupt = "Corrupt";

        /// <summary>hashVersion 超出当前框架支持范围。</summary>
        internal const string UnsupportedVersion = "UnsupportedVersion";
    }

    /// <summary>清单来源：写入时的包版本与封存内容 hash；仅用于追溯，不参与校验。</summary>
    [Serializable]
    public sealed class EmberTemplateBaselineSource
    {
        #region 编辑器面板参数

        public string packageVersion;
        public string packageContentHash;

        #endregion
    }

    /// <summary>清单中的单个文件：hash 为该文件在声明 hashVersion 下的内容 hash（v1 含文本行尾归一化）。</summary>
    [Serializable]
    public sealed class EmberTemplateBaselineFile
    {
        #region 编辑器面板参数

        public string path;
        public string hash;
        public string guid;
        public long size;

        #endregion
    }

    /// <summary>声明的用户文件原件条目；0.32 只落结构，原件写入随用户文件合并切片启用。</summary>
    [Serializable]
    public sealed class EmberTemplateBaselineUserFile
    {
        #region 编辑器面板参数

        public string path;
        public string hash;
        public string stored;

        #endregion
    }

    /// <summary>
    /// ProjectSettings/EmberTemplateBaseline~/baseline.json 的模型。
    /// manifest 是"可重建的缓存"：它只是记录基线内容哈希的输入，不能取代部署记录与基线副本的权威性。
    /// </summary>
    [Serializable]
    public sealed class EmberTemplateBaselineManifest
    {
        #region 编辑器面板参数

        public int formatVersion;
        public string templateId;
        public string templateVersion;
        public string frameworkVersion;
        public int hashVersion;
        public string treeHash;
        public EmberTemplateBaselineSource source;
        public string createdAt;
        public List<string> directories = new();
        public List<EmberTemplateBaselineFile> files = new();
        public List<EmberTemplateBaselineUserFile> userFiles = new();

        #endregion
    }

    /// <summary>baseline.json 的读取结果；不包含写入授权。</summary>
    internal sealed class EmberTemplateBaselineState
    {
        #region 内部参数

        internal string Status = EmberTemplateBaselineStates.Missing;
        internal string Error;
        internal EmberTemplateBaselineManifest Manifest;

        internal bool Fresh => Status == EmberTemplateBaselineStates.Fresh;
        internal bool Missing => Status == EmberTemplateBaselineStates.Missing;

        #endregion
    }

    /// <summary>baseline.json 的创建、读写、自洽校验、逐文件比对与重建。</summary>
    internal static class EmberTemplateBaseline
    {
        #region 内部参数

        /// <summary>当前 manifest 格式版本；格式变化时递增，与 hashVersion 相互独立。</summary>
        internal const int CurrentFormatVersion = 1;

        internal const string ManifestFileName = "baseline.json";
        internal const string SealManifestFileName = "seal-manifest.json";
        internal const string GitAttributesFileName = ".gitattributes";

        /// <summary>基线目录自包含的 Git 规则：基线是原稿字节，不能被检出转换。</summary>
        internal const string GitAttributesRule = "* -text";

        #endregion

        // --------------------------------------------------------

        #region 内部方法

        private static string RelativePath(string root, string path)
            => path.Substring(root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Length)
                .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Replace('\\', '/');

        private static string FullPath(string root, string relative)
            => Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));

        /// <summary>读取文件对应资产的 GUID：.meta 读自身，普通文件读同名 .meta。</summary>
        private static string ReadGuid(string assetsRoot, string relativePath)
        {
            string metaPath = relativePath.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)
                ? FullPath(assetsRoot, relativePath)
                : FullPath(assetsRoot, relativePath + ".meta");
            if (!File.Exists(metaPath)) return null;
            try { return EmberProjectSetup.ReadAssetGuid(metaPath); }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        /// <summary>
        /// 把 .meta 中 "guid: " 行的 32 位 GUID 原位替换为期望值，其余字节与长度不变。
        /// 用于精确区分"仅身份差异"与"内容变化"：替换后 hash 等于清单值即可证明只差 GUID。
        /// </summary>
        private static bool TryReplaceGuid(byte[] bytes, string expectedGuid, out byte[] replaced)
            => EmberContentHash.TryReplaceMetaGuid(bytes, expectedGuid, out replaced);

        private static bool IsGuidOnlyChange(string relativePath, byte[] bytes, EmberTemplateBaselineFile expected)
        {
            if (!relativePath.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) return false;
            if (string.IsNullOrEmpty(expected?.guid)) return false;
            if (!TryReplaceGuid(bytes, expected.guid, out byte[] replaced)) return false;
            return string.Equals(
                EmberContentHash.ComputeFile(relativePath, replaced, EmberContentHash.CurrentVersion),
                expected.hash,
                StringComparison.Ordinal);
        }

        private static string DescribeCounts(IReadOnlyList<TemplateTreeDiff> diffs)
        {
            int lineEnding = diffs.Count(d => d.kind == EmberTemplateDiffKinds.LineEndingOnly);
            int identity = diffs.Count(d => d.kind == EmberTemplateDiffKinds.IdentityOnly);
            int missing = diffs.Count(d => d.kind == EmberTemplateDiffKinds.Missing);
            int extra = diffs.Count(d => d.kind == EmberTemplateDiffKinds.Extra);
            int content = diffs.Count(d => d.kind == EmberTemplateDiffKinds.Content);
            return $"仅行尾 {lineEnding} / 仅身份 {identity} / 缺失 {missing} / 多余 {extra} / 内容变化 {content}";
        }

        /// <summary>先写临时文件再替换，避免中断留下半份清单。</summary>
        private static string WriteFileAtomically(string path, EmberTemplateBaselineManifest manifest)
        {
            if (manifest == null) throw new ArgumentNullException(nameof(manifest));
            string temp = path + ".tmp-" + Guid.NewGuid().ToString("N") + "~";
            try
            {
                EmberTemplateTransaction.WriteJson(temp, manifest);
                if (File.Exists(path)) File.Delete(path);
                File.Move(temp, path);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
            return path;
        }

        #endregion

        // --------------------------------------------------------

        #region 外部方法

        /// <summary>Git/UPM 仅交付文件。按与继承计划及暂存复制相同的规则补齐逻辑空目录，绝不写回包。</summary>
        internal static void CompleteDirectories(string root, EmberTemplateBaselineManifest manifest)
        {
            var directories = new HashSet<string>(manifest.directories, StringComparer.Ordinal);
            var files = new HashSet<string>(manifest.files.Select(file => file.path), StringComparer.Ordinal);
            foreach (var path in files)
            {
                if (!path.EndsWith(".meta", StringComparison.Ordinal)) continue;
                string target = path.Substring(0, path.Length - ".meta".Length);
                if (directories.Contains(target) || files.Contains(target)) continue;
                if (File.ReadLines(FullPath(root, path)).Any(EmberTemplateInheritanceEngine.IsFolderMetadataLine))
                    directories.Add(target);
            }
            EmberTemplateInheritanceEngine.ValidateCaseInsensitivePathUniqueness(directories.Concat(files));
            manifest.directories = directories.OrderBy(path => path, StringComparer.Ordinal).ToList();
        }

        /// <summary>按模板 metadata 盘点一个内容目录（通常是部署暂存的基线 Assets），生成 manifest。</summary>
        internal static EmberTemplateBaselineManifest Capture(string assetsRoot, TemplateInfo template, string sourceVersion = null,
            string sourceContentHash = null)
        {
            if (template == null) throw new ArgumentNullException(nameof(template));
            string root = Path.GetFullPath(assetsRoot);
            if (!Directory.Exists(root)) throw new DirectoryNotFoundException("基线内容目录不存在：" + assetsRoot);

            var manifest = new EmberTemplateBaselineManifest
            {
                formatVersion = CurrentFormatVersion,
                templateId = template.id,
                templateVersion = template.version,
                frameworkVersion = template.frameworkVersion,
                hashVersion = EmberContentHash.CurrentVersion,
                source = new EmberTemplateBaselineSource
                {
                    packageVersion = string.IsNullOrEmpty(sourceVersion)
                        ? EmberProjectSetup.GetFrameworkVersion()
                        : sourceVersion,
                    packageContentHash = string.IsNullOrEmpty(sourceContentHash)
                        ? template.contentHash
                        : sourceContentHash
                },
                createdAt = DateTime.UtcNow.ToString("o")
            };

            manifest.directories = Directory.GetDirectories(root, "*", SearchOption.AllDirectories)
                .Select(path => RelativePath(root, path))
                .ToList();

            foreach (string path in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
            {
                string relative = RelativePath(root, path);
                byte[] bytes = File.ReadAllBytes(path);
                manifest.files.Add(new EmberTemplateBaselineFile
                {
                    path = relative,
                    hash = EmberContentHash.ComputeFile(relative, bytes, manifest.hashVersion),
                    guid = ReadGuid(root, relative),
                    size = bytes.Length
                });
            }
            manifest.files.Sort((left, right) => StringComparer.Ordinal.Compare(left.path, right.path));
            CompleteDirectories(root, manifest);

            manifest.treeHash = ComputeManifestTree(manifest, manifest.hashVersion);
            if (!string.IsNullOrEmpty(template.contentHash)
                && !string.Equals(manifest.treeHash, template.contentHash, StringComparison.Ordinal))
                throw new InvalidDataException(EmberTemplateDiagnostics.Build(
                    EmberTemplateDiagnosticCodes.DeploymentBaselineMismatch,
                    $"基线内容清单与模板 contentHash 不一致：清单 {manifest.treeHash}，模板 {template.contentHash}；"
                    + "拒绝写入 baseline.json。"));
            return manifest;
        }

        /// <summary>按部署记录盘点基线副本（用于过期缓存重建）。</summary>
        internal static EmberTemplateBaselineManifest Capture(string assetsRoot, DeployedTemplateRecord active)
        {
            if (active == null) throw new ArgumentNullException(nameof(active));
            var template = new TemplateInfo
            {
                schemaVersion = EmberTemplateInheritanceEngine.CurrentSchemaVersion,
                id = active.templateId,
                version = active.version,
                frameworkVersion = active.frameworkVersion,
                contentHash = active.contentHash,
                versionedContentHash = active.contentHash
            };
            return Capture(assetsRoot, template, active.frameworkVersion, active.contentHash);
        }

        /// <summary>由清单逐文件 hash 重算整树 hash（与 EmberContentHash 的 v1 序列化一致）。</summary>
        internal static string ComputeManifestTree(EmberTemplateBaselineManifest manifest, int hashVersion)
        {
            if (manifest == null) throw new ArgumentNullException(nameof(manifest));
            var files = (manifest.files ?? new List<EmberTemplateBaselineFile>())
                .Where(file => file != null && !string.IsNullOrEmpty(file.path))
                .Select(file => new KeyValuePair<string, string>(file.path, file.hash));
            return EmberContentHash.ComputeTree(files, hashVersion);
        }

        /// <summary>确保基线目录的自包含 .gitattributes 存在且含 "* -text"；返回是否发生写入。</summary>
        internal static bool EnsureGitAttributes(string baselineRoot)
        {
            if (string.IsNullOrEmpty(baselineRoot)) throw new ArgumentNullException(nameof(baselineRoot));
            Directory.CreateDirectory(baselineRoot);
            string path = Path.Combine(baselineRoot, GitAttributesFileName);
            if (!File.Exists(path))
            {
                File.WriteAllText(path, GitAttributesRule + "\n", new UTF8Encoding(false));
                return true;
            }
            string[] lines = File.ReadAllLines(path);
            if (lines.Any(line => string.Equals(line.Trim(), GitAttributesRule, StringComparison.Ordinal))) return false;
            string existing = File.ReadAllText(path);
            if (existing.Length > 0 && !existing.EndsWith("\n", StringComparison.Ordinal)) existing += "\n";
            File.WriteAllText(path, existing + GitAttributesRule + "\n", new UTF8Encoding(false));
            return true;
        }

        /// <summary>写入 baseline.json（先写临时文件再替换）并确保 .gitattributes 存在。</summary>
        internal static string Write(string baselineRoot, EmberTemplateBaselineManifest manifest)
        {
            if (manifest == null) throw new ArgumentNullException(nameof(manifest));
            string path = WriteFileAtomically(Path.Combine(baselineRoot, ManifestFileName), manifest);
            EnsureGitAttributes(baselineRoot);
            return path;
        }

        /// <summary>封存清单在模板目录中的位置（Templates~/《模板 id》/seal-manifest.json）。</summary>
        internal static string SealManifestPath(string templateRoot)
            => Path.Combine(templateRoot, SealManifestFileName);

        /// <summary>写入模板封存结构清单（直接落盘，仅用于写入最终目标）。</summary>
        internal static string WriteSeal(string templateRoot, EmberTemplateBaselineManifest manifest)
        {
            if (string.IsNullOrEmpty(templateRoot)) throw new ArgumentNullException(nameof(templateRoot));
            Directory.CreateDirectory(templateRoot);
            return WriteFileAtomically(SealManifestPath(templateRoot), manifest);
        }

        /// <summary>写入指定路径的封存结构清单（用于事务暂存区）。</summary>
        internal static string WriteSealFile(string manifestPath, EmberTemplateBaselineManifest manifest)
            => WriteFileAtomically(manifestPath, manifest);

        /// <summary>
        /// 读取封存结构清单：缺失返回 null 且无错误（首次封存）；损坏/不自洽返回 null 并给出原因，
        /// 调用方只重建、不据此阻断（避免用不可信历史误拦发布）。
        /// </summary>
        internal static EmberTemplateBaselineManifest ReadSeal(string templateRoot, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(templateRoot)) return null;
            string path = SealManifestPath(templateRoot);
            if (!File.Exists(path)) return null;

            EmberTemplateBaselineManifest manifest;
            try
            {
                manifest = JsonUtility.FromJson<EmberTemplateBaselineManifest>(File.ReadAllText(path));
            }
            catch (Exception exception)
            {
                error = "seal-manifest.json 无法解析：" + exception.Message;
                return null;
            }
            if (manifest == null)
            {
                error = "seal-manifest.json 内容为空。";
                return null;
            }
            if (manifest.formatVersion != CurrentFormatVersion)
            {
                error = $"不支持的 seal-manifest.json formatVersion {manifest.formatVersion}；当前支持 {CurrentFormatVersion}。";
                return null;
            }

            int hashVersion = EmberContentHash.ResolveVersion(manifest.hashVersion, out string versionError);
            if (!string.IsNullOrEmpty(versionError))
            {
                error = versionError;
                return null;
            }
            manifest.files ??= new List<EmberTemplateBaselineFile>();
            string computed = ComputeManifestTree(manifest, hashVersion);
            if (!string.Equals(computed, manifest.treeHash, StringComparison.Ordinal))
            {
                error = $"seal-manifest.json 逐文件 hash 重算 {computed} 与 treeHash {manifest.treeHash} 不一致。";
                return null;
            }
            return manifest;
        }

        /// <summary>读取并校验 baseline.json：格式、hashVersion、自洽性、与部署记录的身份一致性。</summary>
        internal static EmberTemplateBaselineState Read(string baselineRoot, DeployedTemplateRecord active)
        {
            var state = new EmberTemplateBaselineState();
            string path = Path.Combine(baselineRoot, ManifestFileName);
            if (!File.Exists(path))
            {
                state.Status = EmberTemplateBaselineStates.Missing;
                state.Error = "baseline.json 不存在（legacy 基线，可转写 manifest）。";
                return state;
            }

            EmberTemplateBaselineManifest manifest;
            try
            {
                manifest = JsonUtility.FromJson<EmberTemplateBaselineManifest>(File.ReadAllText(path));
            }
            catch (Exception error)
            {
                state.Status = EmberTemplateBaselineStates.Corrupt;
                state.Error = "baseline.json 无法解析：" + error.Message;
                return state;
            }
            if (manifest == null)
            {
                state.Status = EmberTemplateBaselineStates.Corrupt;
                state.Error = "baseline.json 内容为空。";
                return state;
            }
            state.Manifest = manifest;
            if (manifest.formatVersion != CurrentFormatVersion)
            {
                state.Status = EmberTemplateBaselineStates.Corrupt;
                state.Error = $"不支持的 baseline.json formatVersion {manifest.formatVersion}；当前支持 {CurrentFormatVersion}。";
                return state;
            }

            int hashVersion = EmberContentHash.ResolveVersion(manifest.hashVersion, out string versionError);
            if (!string.IsNullOrEmpty(versionError))
            {
                state.Status = EmberTemplateBaselineStates.UnsupportedVersion;
                state.Error = versionError;
                return state;
            }

            manifest.files ??= new List<EmberTemplateBaselineFile>();
            var duplicates = new HashSet<string>(StringComparer.Ordinal);
            foreach (var file in manifest.files)
            {
                if (file == null || string.IsNullOrEmpty(file.path) || !duplicates.Add(file.path))
                {
                    state.Status = EmberTemplateBaselineStates.Corrupt;
                    state.Error = "baseline.json 逐文件清单含空项或重复路径。";
                    return state;
                }
            }

            string computed = ComputeManifestTree(manifest, hashVersion);
            if (!string.Equals(computed, manifest.treeHash, StringComparison.Ordinal))
            {
                state.Status = EmberTemplateBaselineStates.Inconsistent;
                state.Error = $"baseline.json 逐文件清单重算 hash {computed} 与 treeHash {manifest.treeHash} 不一致（可能被篡改）";
                return state;
            }

            bool identity = active != null
                && string.Equals(manifest.templateId, active.templateId, StringComparison.Ordinal)
                && string.Equals(manifest.templateVersion, active.version, StringComparison.Ordinal)
                && hashVersion == EmberContentHash.CurrentVersion
                && string.Equals(manifest.treeHash, active.contentHash, StringComparison.Ordinal);
            if (!identity)
            {
                state.Status = EmberTemplateBaselineStates.Stale;
                state.Error = $"manifest 身份与部署记录不一致：清单 [{manifest.templateId} {manifest.templateVersion} "
                    + $"hashVersion {hashVersion} treeHash {manifest.treeHash}]，记录 "
                    + $"[{active?.templateId} {active?.version} hashVersion {EmberContentHash.CurrentVersion} treeHash {active?.contentHash}]";
                return state;
            }

            state.Status = EmberTemplateBaselineStates.Fresh;
            return state;
        }

        /// <summary>
        /// 部署/预览前的清单守门：缺失时保持 legacy 行为（返回 null）；过期时按基线副本与记录重建并告警 EMB-2103；
        /// 篡改/损坏时拒绝，要求重新导入旧原稿或改走完整部署。
        /// </summary>
        internal static EmberTemplateBaselineManifest EnsureForDeployment(string baselineRoot, DeployedTemplateRecord active)
        {
            var state = Read(baselineRoot, active);
            switch (state.Status)
            {
                case EmberTemplateBaselineStates.Fresh:
                    return state.Manifest;
                case EmberTemplateBaselineStates.Missing:
                    return null;
                case EmberTemplateBaselineStates.Stale:
                {
                    string assets = Path.Combine(baselineRoot, "Assets");
                    if (!Directory.Exists(assets))
                        throw new InvalidDataException(EmberTemplateDiagnostics.Build(
                            EmberTemplateDiagnosticCodes.DeploymentBaselineMissing,
                            "部署基线副本缺失，无法按记录重建 baseline.json：" + assets
                            + "。请重新导入部署时的旧原稿（恢复基线），或改走完整部署。"));
                    var manifest = Capture(assets, active);
                    Write(baselineRoot, manifest);
                    EmberDebug.LogWarning(LogTags.CoreEditor, EmberTemplateDiagnostics.Build(
                        EmberTemplateDiagnosticCodes.DeploymentBaselineMismatch,
                        "部署基线的 baseline.json 已过期或不匹配，已按基线副本与部署记录重建（manifest 是可重建的缓存）："
                        + state.Error));
                    return manifest;
                }
                case EmberTemplateBaselineStates.UnsupportedVersion:
                    throw new InvalidOperationException(state.Error);
                default:
                    throw new InvalidDataException(EmberTemplateDiagnostics.Build(
                        EmberTemplateDiagnosticCodes.DeploymentBaselineMismatch,
                        "部署基线的 baseline.json 不可信：" + state.Error
                        + "。已拒绝使用该清单；请重新导入部署时的旧原稿，或改走完整部署。"));
            }
        }

        /// <summary>
        /// 逐文件比对基线副本与清单，输出差异（按路径排序，首个差异即 Diffs[0]）。
        /// 分类：仅行尾 / 仅身份 / 缺失 / 多余 / 内容变化；actualTreeHash 为副本当前整树 hash。
        /// </summary>
        internal static List<TemplateTreeDiff> CompareToAssets(EmberTemplateBaselineManifest manifest, string assetsRoot,
            out string actualTreeHash)
        {
            if (manifest == null) throw new ArgumentNullException(nameof(manifest));
            string root = Path.GetFullPath(assetsRoot);
            if (!Directory.Exists(root)) throw new DirectoryNotFoundException("基线内容目录不存在：" + assetsRoot);

            var expected = new Dictionary<string, EmberTemplateBaselineFile>(StringComparer.Ordinal);
            foreach (var file in manifest.files)
                if (file != null && !string.IsNullOrEmpty(file.path)) expected[file.path] = file;

            var diffs = new List<TemplateTreeDiff>();
            var scanned = new List<KeyValuePair<string, string>>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string path in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
            {
                string relative = RelativePath(root, path);
                byte[] bytes = File.ReadAllBytes(path);
                string hash = EmberContentHash.ComputeFile(relative, bytes, EmberContentHash.CurrentVersion);
                scanned.Add(new KeyValuePair<string, string>(relative, hash));
                seen.Add(relative);

                if (!expected.TryGetValue(relative, out var entry))
                {
                    diffs.Add(new TemplateTreeDiff
                    {
                        path = relative,
                        kind = EmberTemplateDiffKinds.Extra,
                        actualHash = hash,
                        size = bytes.Length
                    });
                    continue;
                }
                if (string.Equals(hash, entry.hash, StringComparison.Ordinal)) continue;

                if (IsGuidOnlyChange(relative, bytes, entry))
                {
                    diffs.Add(new TemplateTreeDiff
                    {
                        path = relative,
                        kind = EmberTemplateDiffKinds.IdentityOnly,
                        expectedHash = entry.hash,
                        actualHash = hash,
                        expectedGuid = entry.guid,
                        actualGuid = ReadGuid(root, relative),
                        size = bytes.Length
                    });
                    continue;
                }

                bool lineEnding = EmberContentHash.TryNormalizeText(bytes, out byte[] normalized)
                    && string.Equals(
                        EmberContentHash.ComputeFile(relative, normalized, EmberContentHash.CurrentVersion),
                        entry.hash,
                        StringComparison.Ordinal);
                diffs.Add(new TemplateTreeDiff
                {
                    path = relative,
                    kind = lineEnding ? EmberTemplateDiffKinds.LineEndingOnly : EmberTemplateDiffKinds.Content,
                    expectedHash = entry.hash,
                    actualHash = hash,
                    size = bytes.Length
                });
            }

            foreach (var entry in manifest.files.Where(file => !seen.Contains(file.path)))
                diffs.Add(new TemplateTreeDiff
                {
                    path = entry.path,
                    kind = EmberTemplateDiffKinds.Missing,
                    expectedHash = entry.hash,
                    expectedGuid = entry.guid
                });

            diffs.Sort((left, right) => StringComparer.Ordinal.Compare(left.path, right.path));
            actualTreeHash = EmberContentHash.ComputeTree(scanned, EmberContentHash.CurrentVersion);
            return diffs;
        }

        /// <summary>差异分类计数摘要，供诊断消息与回执复用。</summary>
        internal static string Summarize(IReadOnlyList<TemplateTreeDiff> diffs)
            => DescribeCounts(diffs ?? Array.Empty<TemplateTreeDiff>());

        #endregion
    }
}

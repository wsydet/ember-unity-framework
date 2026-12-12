// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
// Package: com.ember

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Ember.Basic;

namespace Ember.Core.Editor
{
    /// <summary>
    /// 模板内容 hash 的唯一实现。v1 冻结为历史封存值与部署记录的校验算法：
    /// 任何算法升级都只能新增版本并由元数据声明，不能就地改变已有版本的取值。
    /// </summary>
    internal static class EmberContentHash
    {
        #region 内部参数

        /// <summary>当前写入使用的算法版本；0.32 只提供 v1，v2 内容探测在后续版本引入。</summary>
        internal const int CurrentVersion = 1;

        /// <summary>本发行版支持校验的最低版本。</summary>
        internal const int MinSupportedVersion = 1;

        /// <summary>.meta 中 GUID 行的前缀；身份差异证明与忽略 GUID 的 hash 共用。</summary>
        private const string GuidPrefix = "guid: ";

        /// <summary>
        /// v1 的文本扩展名白名单。Git URL 包安装可能在缺少仓库根 .gitattributes 的包缓存中
        /// 把文本文件从 LF 检出为 CRLF；v1 只能按扩展名归一化，因此白名单属于 v1 的算法定义，
        /// 不得增删（否则会改变历史 hash）。新格式请使用新版本实现。
        /// </summary>
        private static readonly HashSet<string> V1LineEndingNormalizedExtensions = new(
            new[]
            {
                ".anim", ".asmdef", ".asmref", ".asset", ".bak", ".cginc", ".compute",
                ".controller", ".cs", ".hlsl", ".inputactions", ".json", ".lighting",
                ".mat", ".md", ".meta", ".mixer", ".overrideController", ".playable",
                ".prefab", ".preset", ".renderTexture", ".scenetemplate", ".shader",
                ".shadergraph", ".shadersubgraph", ".signal", ".spriteatlas",
                ".spriteatlasv2", ".terrainlayer", ".tss", ".txt", ".unity", ".uss",
                ".uxml", ".yaml", ".yml"
            },
            StringComparer.OrdinalIgnoreCase);

        #endregion

        // --------------------------------------------------------

        #region 内部方法

        private static void EnsureVersionSupported(int hashVersion)
        {
            if (hashVersion >= MinSupportedVersion && hashVersion <= CurrentVersion) return;
            throw new InvalidOperationException(
                $"[{EmberTemplateDiagnosticCodes.HashVersionUnsupported}] 不支持的模板 hashVersion {hashVersion}；"
                + $"当前框架支持 {MinSupportedVersion}..{CurrentVersion}。请升级框架后再校验该模板。");
        }

        private static bool ContainsNullByte(byte[] bytes)
        {
            for (int i = 0; i < bytes.Length; i++)
                if (bytes[i] == 0) return true;
            return false;
        }

        private static int CountCrlf(byte[] bytes)
        {
            int count = 0;
            for (int i = 0; i + 1 < bytes.Length; i++)
                if (bytes[i] == '\r' && bytes[i + 1] == '\n') count++;
            return count;
        }

        /// <summary>严格 UTF-8 校验（拒绝过长编码、代理区与超出 U+10FFFF）；不分配字符串。</summary>
        private static bool IsValidUtf8(byte[] bytes)
        {
            int i = 0;
            while (i < bytes.Length)
            {
                byte lead = bytes[i];
                if (lead < 0x80) { i++; continue; }

                int continuation, codePoint, minimum;
                if ((lead & 0xE0) == 0xC0) { continuation = 1; codePoint = lead & 0x1F; minimum = 0x80; }
                else if ((lead & 0xF0) == 0xE0) { continuation = 2; codePoint = lead & 0x0F; minimum = 0x800; }
                else if ((lead & 0xF8) == 0xF0) { continuation = 3; codePoint = lead & 0x07; minimum = 0x10000; }
                else return false;

                if (i + continuation >= bytes.Length) return false;
                for (int k = 1; k <= continuation; k++)
                {
                    byte next = bytes[i + k];
                    if ((next & 0xC0) != 0x80) return false;
                    codePoint = (codePoint << 6) | (next & 0x3F);
                }

                if (codePoint < minimum || codePoint > 0x10FFFF) return false;
                if (codePoint >= 0xD800 && codePoint <= 0xDFFF) return false;
                i += continuation + 1;
            }
            return true;
        }

        private static byte[] NormalizeCrlf(byte[] bytes, int crlfCount)
        {
            var normalized = new byte[bytes.Length - crlfCount];
            int write = 0;
            for (int read = 0; read < bytes.Length; read++)
            {
                if (bytes[read] == '\r' && read + 1 < bytes.Length && bytes[read + 1] == '\n')
                    continue;
                normalized[write++] = bytes[read];
            }
            return normalized;
        }

        private static bool MatchesAscii(byte[] bytes, int offset, string text)
        {
            for (int i = 0; i < text.Length; i++)
            {
                if (offset + i >= bytes.Length || bytes[offset + i] != (byte)text[i]) return false;
            }
            return true;
        }

        private static bool IsHex32(byte[] bytes, int offset)
        {
            if (offset + 32 > bytes.Length) return false;
            for (int i = 0; i < 32; i++)
            {
                byte value = bytes[offset + i];
                bool hex = value >= '0' && value <= '9'
                    || value >= 'a' && value <= 'f'
                    || value >= 'A' && value <= 'F';
                if (!hex) return false;
            }
            return true;
        }

        /// <summary>定位 .meta 中 "guid: " 行后的 32 位 GUID 起始偏移。</summary>
        private static bool TryFindMetaGuidOffset(byte[] bytes, out int offset)
        {
            offset = -1;
            if (bytes == null) return false;
            for (int index = 0; index + GuidPrefix.Length + 32 <= bytes.Length; index++)
            {
                if (!MatchesAscii(bytes, index, GuidPrefix)) continue;
                if (!IsHex32(bytes, index + GuidPrefix.Length)) continue;
                offset = index + GuidPrefix.Length;
                return true;
            }
            return false;
        }

        #endregion

        // --------------------------------------------------------

        #region 外部方法

        /// <summary>解析声明的 hashVersion：缺省或非正数按 v1；超出支持范围时返回错误说明而不抛异常。</summary>
        internal static int ResolveVersion(int? declared, out string error)
        {
            error = null;
            if (!declared.HasValue || declared.Value <= 0) return 1;
            int version = declared.Value;
            if (version < MinSupportedVersion || version > CurrentVersion)
            {
                error = $"[{EmberTemplateDiagnosticCodes.HashVersionUnsupported}] 不支持的模板 hashVersion {version}；"
                    + $"当前框架支持 {MinSupportedVersion}..{CurrentVersion}。请升级框架后再校验该模板。";
            }
            return version;
        }

        /// <summary>计算单文件内容 hash；v1 对白名单扩展名先把 CRLF 归一化为 LF。</summary>
        internal static string ComputeFile(string relativePath, byte[] bytes, int hashVersion)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            EnsureVersionSupported(hashVersion);

            if (!V1LineEndingNormalizedExtensions.Contains(Path.GetExtension(relativePath)))
                return CryptographyUtils.GetMD5(bytes);

            int crlfCount = CountCrlf(bytes);
            return crlfCount == 0
                ? CryptographyUtils.GetMD5(bytes)
                : CryptographyUtils.GetMD5(NormalizeCrlf(bytes, crlfCount));
        }

        /// <summary>计算整树 hash：路径统一为 /、按 ordinal 排序、长度前缀避免边界歧义。</summary>
        internal static string ComputeTree(IEnumerable<KeyValuePair<string, string>> files, int hashVersion)
        {
            if (files == null) throw new ArgumentNullException(nameof(files));
            EnsureVersionSupported(hashVersion);

            var sorted = new List<KeyValuePair<string, string>>(files);
            sorted.Sort((left, right) => StringComparer.Ordinal.Compare(left.Key, right.Key));

            var sequence = new StringBuilder();
            foreach (var file in sorted)
            {
                sequence.Append(file.Key.Length.ToString(CultureInfo.InvariantCulture));
                sequence.Append(':');
                sequence.Append(file.Key);
                sequence.Append(':');
                sequence.Append(file.Value);
                sequence.Append('\n');
            }
            return CryptographyUtils.GetMD5(sequence.ToString());
        }

        /// <summary>判断内容是否按文本处理：无 NUL 且是严格合法 UTF-8。</summary>
        internal static bool TryClassifyText(byte[] bytes, out string reason)
        {
            if (bytes == null)
            {
                reason = "内容为空引用";
                return false;
            }
            if (ContainsNullByte(bytes))
            {
                reason = "含 NUL 字节，按二进制处理";
                return false;
            }
            if (!IsValidUtf8(bytes))
            {
                reason = "不是严格合法的 UTF-8，按二进制处理";
                return false;
            }
            reason = "无 NUL 且为严格合法 UTF-8，按文本处理";
            return true;
        }

        /// <summary>文本且确实含 CRLF 时返回归一化字节；否则返回 false（二进制、无 CRLF 或非法 UTF-8）。</summary>
        internal static bool TryNormalizeText(byte[] bytes, out byte[] normalized)
        {
            normalized = null;
            if (!TryClassifyText(bytes, out _)) return false;
            int crlfCount = CountCrlf(bytes);
            if (crlfCount == 0) return false;
            normalized = NormalizeCrlf(bytes, crlfCount);
            return true;
        }

        /// <summary>把 CRLF 统一为 LF；不判断文本类型，调用方负责先做内容探测。</summary>
        internal static byte[] NormalizeLineEndings(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            int crlfCount = CountCrlf(bytes);
            return crlfCount == 0 ? (byte[])bytes.Clone() : NormalizeCrlf(bytes, crlfCount);
        }

        /// <summary>v1 白名单查询；仅用于诊断说明与回归断言，不参与新算法决策。</summary>
        internal static bool IsV1LineEndingNormalizedExtension(string path)
            => V1LineEndingNormalizedExtensions.Contains(Path.GetExtension(path));

        /// <summary>
        /// 把 .meta 中 "guid: " 行的 32 位 GUID 原位替换为给定值，其余字节与长度不变。
        /// 用于证明"仅身份差异"：替换后 hash 与对侧一致即说明只有 GUID 不同。
        /// </summary>
        internal static bool TryReplaceMetaGuid(byte[] bytes, string replacementGuid, out byte[] replaced)
        {
            replaced = null;
            if (bytes == null || string.IsNullOrEmpty(replacementGuid) || replacementGuid.Length != 32) return false;
            if (!TryFindMetaGuidOffset(bytes, out int offset)) return false;
            replaced = (byte[])bytes.Clone();
            byte[] guid = Encoding.ASCII.GetBytes(replacementGuid.ToLowerInvariant());
            Array.Copy(guid, 0, replaced, offset, 32);
            return true;
        }

        /// <summary>
        /// 计算 .meta"忽略 GUID"后的内容 hash：把 GUID 换成固定占位值再走同一版本算法。
        /// 两侧该值相等即表示差异只在 GUID；找不到 guid 行时返回 null（不做猜测）。
        /// </summary>
        internal static string ComputeMetaHashIgnoringGuid(string relativePath, byte[] bytes, int hashVersion)
        {
            if (!TryReplaceMetaGuid(bytes, new string('0', 32), out byte[] replaced)) return null;
            return ComputeFile(relativePath, replaced, hashVersion);
        }

        #endregion
    }
}

// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Ember.UPMManager.Editor;
using File = Ember.UPMManager.Editor.EmberTemplateFileSystem.File;
using Directory = Ember.UPMManager.Editor.EmberTemplateFileSystem.Directory;

namespace Ember.Core.Editor
{
    public static partial class EmberProjectSetup
    {
        #region 内部参数
        private const string BACKDROP_INSTALLATION = "GameResource/Resources/Config/UIFoundation/EUIBackdropInstallation.asset";
        private const string TAG_MANAGER = "ProjectSettings/TagManager.asset";
        #endregion

        #region 内部方法
        // Read the staged projection: repair/patch must respect the consumer's retained installation and cameras.
        private static Action PrepareRenderingLayers(List<TemplateTransactionTarget> targets,
            string stageRoot, string projectRoot, string assets)
        {
            string installation = Path.Combine(assets, BACKDROP_INSTALLATION);
            if (!File.Exists(installation)) return () => { };
            string text = File.ReadAllText(installation);
            var pool = Regex.Match(text, @"(?m)^  _reservedLayers:\r?\n(?<items>(?:  -[^\r\n]*\r?\n)+)");
            if (!pool.Success)
            {
                if (Regex.IsMatch(text, @"(?m)^  _reservedLayers: \[\]\r?$")) return () => { };
                throw new InvalidDataException("背景模糊图层配置无法识别：" + installation);
            }
            var names = Regex.Matches(pool.Groups["items"].Value, @"(?m)^  - (?<name>[A-Za-z0-9_][A-Za-z0-9_ ]*)\r?$")
                .Cast<Match>().Select(m => m.Groups["name"].Value).ToArray();
            if (names.Length != pool.Groups["items"].Value.Count(c => c == '\n')
                || names.Length != names.Distinct(StringComparer.Ordinal).Count())
                throw new InvalidDataException("背景模糊图层名称必须唯一且为普通 YAML 名称：" + installation);

            string path = Path.Combine(projectRoot, TAG_MANAGER);
            EmberTemplateTransaction.ValidatePathLinks(path);
            var original = EmberTemplateRawTree.Capture(path);
            if (!File.Exists(path)) throw new InvalidDataException("配置背景模糊图层需要有效的 " + path);
            byte[] bytes = File.ReadAllBytes(path);
            // Round-trip UTF-8 including an optional BOM; all text outside the layer entries stays byte-identical.
            var encoding = new UTF8Encoding(false, true);
            string tagManager = encoding.GetString(bytes);
            string updated = AddRenderingLayerNames(tagManager, names, ReadBackdropCameraMask(assets));
            if (updated != tagManager)
            {
                string staged = Path.Combine(stageRoot, TAG_MANAGER);
                Directory.CreateDirectory(Path.GetDirectoryName(staged));
                File.WriteAllBytes(staged, encoding.GetBytes(updated));
                targets.Add(new TemplateTransactionTarget(staged, path));
            }
            return () => original.Verify(path);
        }

        private static uint ReadBackdropCameraMask(string assets)
        {
            string path = Path.Combine(assets, "Game/Scenes/FrameworkScene.unity");
            if (!File.Exists(path)) return 0;
            uint mask = 0;
            foreach (Match camera in Regex.Matches(File.ReadAllText(path), @"(?ms)^--- !u!20 &[^\r\n]+\r?\n.*?(?=^--- |\z)"))
            {
                var bits = Regex.Match(camera.Value, @"m_CullingMask:\s*serializedVersion: \d+\s*m_Bits: (?<mask>\d+)");
                if (!bits.Success || !uint.TryParse(bits.Groups["mask"].Value, out uint value))
                    throw new InvalidDataException("无法核对背景模糊所需相机掩码：" + path);
                mask |= value;
            }
            return mask;
        }
        #endregion

        #region 外部方法
        /// <summary>只补空闲用户层；保留内建层、现有层索引、相机掩码和其余项目设置。</summary>
        internal static string AddRenderingLayerNames(string tagManager, string[] names, uint cameraMask)
        {
            var block = Regex.Match(tagManager, @"(?m)^  layers:\r?\n(?<items>(?:  -[^\r\n]*(?:\r?\n|$))+)");
            var entries = Regex.Matches(block.Groups["items"].Value, @"(?m)^  -(?<value>[^\r\n]*)(?:\r?\n|$)");
            if (!block.Success || entries.Count != 32)
                throw new InvalidDataException("TagManager 的 layers 必须包含 32 个槽位；项目设置未修改。");
            var values = entries.Cast<Match>().Select(m => m.Groups["value"].Value.Trim()).ToArray();
            var missing = new List<string>();
            foreach (string name in names)
            {
                var indices = Enumerable.Range(0, 32).Where(i => values[i] == name).ToArray();
                if (indices.Length == 0) missing.Add(name);
                else if (indices.Length != 1 || indices[0] < 8 || (cameraMask & (1u << indices[0])) != 0)
                    throw new InvalidOperationException("背景模糊图层冲突：" + name
                        + "。同名层必须唯一、位于用户层且不被 FrameworkScene 相机渲染；项目设置未修改。");
            }
            var free = Enumerable.Range(8, 24).Where(i => values[i].Length == 0 && (cameraMask & (1u << i)) == 0)
                .Reverse().Take(missing.Count).OrderBy(i => i).ToArray();
            if (free.Length != missing.Count)
                throw new InvalidOperationException("背景模糊专用渲染图层空闲槽位不足：需要 " + missing.Count
                    + " 个未被 FrameworkScene 相机渲染的用户层，仅找到 " + free.Length + " 个；请调整图层或相机掩码后重试。项目设置未修改。");
            string items = block.Groups["items"].Value;
            for (int n = free.Length - 1; n >= 0; n--)
            {
                Group value = entries[free[n]].Groups["value"];
                items = items.Remove(value.Index, value.Length).Insert(value.Index, " " + missing[n]);
            }
            Group original = block.Groups["items"];
            return tagManager.Remove(original.Index, original.Length).Insert(original.Index, items);
        }
        #endregion
    }
}

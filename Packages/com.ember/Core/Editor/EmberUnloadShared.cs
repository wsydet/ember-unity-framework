// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using F = Ember.UPMManager.Editor.EmberTemplateFileSystem.File;
using D = Ember.UPMManager.Editor.EmberTemplateFileSystem.Directory;

namespace Ember.Core.Editor
{
    internal static class EmberUnloadShared
    {
        internal static string FileValue(string path)
        {
            if (!System.IO.File.Exists(path)) throw new System.IO.FileNotFoundException("卸载校验缺少文件", path);
            return EmberTemplateRawTree.Capture(path).Nodes[string.Empty];
        }

        internal const string PIPELINE = "Assets/Settings/PC_RPAsset.asset";
        internal const string FONT_ROOT = "Assets/GameResource/Resources/UI/Common/Fonts";
        internal const string FONT_META = FONT_ROOT + ".meta";
        private static readonly string[] Fonts =
        {
            "DefaultLight/LiberationSans.ttf", "EmberGenerated/AlibabaPuHuiTi3-Regular SDF.asset",
            "EmberGenerated/AlibabaPuHuiTi3-RegularL3 Supplement SDF.asset",
            "EmberGenerated/AlibabaPuHuiTi3-SemiBold SDF.asset", "EmberGenerated/AlimamaDongFangDaKai SDF.asset",
            "EmberGenerated/DefaultLightSans.asset", "EmberGenerated/DingTalk-JinBuTi SDF.asset",
            "EmberGenerated/NotoSansSymbols2-Regular SDF.asset", "EmberGenerated/NovelSerif SDF.asset"
        };
        internal static bool IsSharedFont(string path) => Fonts.Any(s => path == FONT_ROOT + "/" + s);

        private static string[] Sources(string project)
        {
            string catalog = Path.Combine(project, "Packages/com.ember/Templates~");
            EmberTemplateTransaction.ValidatePathLinks(catalog);
            var roots = D.GetDirectories(catalog).Where(d => F.Exists(Path.Combine(d, "template.json"))).ToArray();
            foreach (string name in new[] { "base", "hidden-object", "lane-defense-2d", "platformer-2d",
                "source3d-2p5d", "topdown-2d", "ui-game", "visual-novel" })
                if (!roots.Any(p => Path.GetFileName(p) == name)) throw new IOException("公共资源缺少模板依据 " + name);
            return roots;
        }

        private static string Raw(string root, string path)
        {
            string full = EmberTemplateRawTree.At(root, path);
            EmberTemplateTransaction.ValidatePathLinks(full);
            return EmberUnloadShared.FileValue(full);
        }

        internal static bool HasLiberationSet(bool font, bool fontMeta, bool license, bool licenseMeta)
        {
            if (!font && !fontMeta && !license && !licenseMeta) return false;
            if (font && fontMeta && license && licenseMeta) return true;
            throw new IOException("公共字体、随附许可或元数据不完整 " + FONT_ROOT + "/DefaultLight/LiberationSans.ttf、OFL.txt");
        }

        internal static void IncludeFonts(string project, HashSet<string> retained)
        {
            var sources = Sources(project);
            var paths = new HashSet<string>(StringComparer.Ordinal);
            // Liberation 随附许可与字体一并核对，不纳入字体纹理 dirty 例外。
            const string license = FONT_ROOT + "/DefaultLight/OFL.txt";
            const string liberation = FONT_ROOT + "/DefaultLight/LiberationSans.ttf";
            bool Present(string path)
            {
                string full = EmberTemplateRawTree.At(project, path);
                EmberTemplateTransaction.ValidatePathLinks(full);
                if (D.Exists(full)) throw new IOException("公共字体文件路径为目录 " + path);
                return F.Exists(full);
            }
            bool paired = HasLiberationSet(Present(liberation), Present(liberation + ".meta"),
                Present(license), Present(license + ".meta"));
            paths.Add(license);
            paths.Add(license + ".meta");
            foreach (string font in Fonts)
            {
                string path = FONT_ROOT + "/" + font;
                while (path != "Assets/GameResource")
                {
                    paths.Add(path);
                    paths.Add(path + ".meta");
                    path = path.Substring(0, path.LastIndexOf('/'));
                }
            }
            foreach (string path in paths)
            {
                string full = EmberTemplateRawTree.At(project, path);
                EmberTemplateTransaction.ValidatePathLinks(full);
                if ((path == license || path == license + ".meta" || path == liberation || path == liberation + ".meta")
                    && (D.Exists(full) || F.Exists(full) != paired))
                    throw new IOException("公共字体或许可在核对期间变化 " + path);
                if (!F.Exists(full) && !D.Exists(full)) continue;
                if (IsSharedFont(path) && !F.Exists(full + ".meta"))
                    throw new IOException("公共字体缺少配对 meta " + path);
                if (F.Exists(full))
                {
                    string expected = Raw(project, path);
                    var values = sources.Select(s => Raw(s, path));
                    if (path == FONT_META ? !values.Contains(expected) : values.Any(hash => hash != expected))
                        throw new IOException("公共字体或路径元数据不一致 " + path);
                }
                retained.Add(path);
            }
        }

        // 只在空态首次加载时记原字节。切换及普通保存始终沿用最初前值。
        internal static Action Capture(string project, EditingTemplateRecord record)
        {
            string recordPath = Path.Combine(project, EmberProjectSetup.EditingRecordPath);
            if (F.Exists(recordPath)) return () => { };
            var sources = Sources(project);
            var proof = new Dictionary<string, string>();
            string Read(string path)
            {
                string full = EmberTemplateRawTree.At(project, path);
                if (!F.Exists(full)) return "";
                string hash = Raw(project, path);
                if (!sources.Any(s => Raw(s, path) == hash)) throw new IOException("未证明的公共资源，禁止覆盖 " + path);
                string data = Convert.ToBase64String(F.ReadAllBytes(full));
                if (Raw(project, path) != hash) throw new IOException("加载前公共资源变化 " + path);
                proof.Add(path, data);
                return data;
            }
            record.pipelineBefore = Read(PIPELINE);
            record.fontFolderBefore = Read(FONT_META);
            return () =>
            {
                foreach (var pair in proof)
                {
                    string full = EmberTemplateRawTree.At(project, pair.Key);
                    EmberTemplateTransaction.ValidatePathLinks(full);
                    if (Convert.ToBase64String(F.ReadAllBytes(full)) != pair.Value)
                        throw new IOException("公共资源前像变化 " + pair.Key);
                }
            };
        }

        internal static byte[] RestoreBytes(string project, string path, string encoded)
        {
            if (string.IsNullOrEmpty(encoded)) return null;
            if (path != PIPELINE && path != FONT_META) throw new InvalidDataException(path);
            byte[] bytes = Convert.FromBase64String(encoded);
            if (!Sources(project).Any(s =>
            {
                string file = EmberTemplateRawTree.At(s, path);
                EmberTemplateTransaction.ValidatePathLinks(file);
                return F.ReadAllBytes(file).SequenceEqual(bytes);
            })) throw new InvalidDataException("缺少公共资源前像来源 " + path);
            return bytes;
        }
    }
}

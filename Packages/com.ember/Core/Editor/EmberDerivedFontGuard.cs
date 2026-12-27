// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TextCore;
using UnityEngine.TextCore.LowLevel;

namespace Ember.Core.Editor
{
    /// <summary>派生事务只读证明。字体的作者文件、子级来源、原件与候选必须是不同路径的同一份字节。</summary>
    internal static class EmberDerivedFontGuard
    {
        #region 内部方法
        private static void Require(bool valid, string reason)
        {
            if (!valid) throw new InvalidDataException(reason);
        }

        private static string Digest(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
        }

        private static string Full(string path)
        {
            EmberTemplateTransaction.ValidatePathLinks(path);
            return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        private static bool Inside(string path, string root) =>
            path.Equals(root, StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

        private static byte[] Read(string path)
        {
            var full = Full(path);
            Require(File.Exists(full), "缺少文件 " + path);
            return File.ReadAllBytes(full);
        }

        private static int Number(SerializedProperty obj, string name) => obj.FindPropertyRelative(name).intValue;

        private static List<GlyphRect> Layout(string yaml, string name, int width, int height)
        {
            int start = yaml.IndexOf("\n  " + name + ":\n", StringComparison.Ordinal);
            Require(start >= 0, "缺少图集布局");
            int end = yaml.IndexOf("\n  m_", start + 1, StringComparison.Ordinal);
            Require(end > start, "图集布局无结束标记");
            var entries = yaml.Substring(start, end - start);
            var matches = Regex.Matches(entries, @"- m_X: (\d+)\n +m_Y: (\d+)\n +m_Width: (\d+)\n +m_Height: (\d+)");
            Require(matches.Count > 0 && matches.Count == Regex.Matches(entries, "\n  - ").Count, "无法解析旧图集布局");
            var rects = new List<GlyphRect>();
            foreach (Match item in matches)
            {
                int Field(int n) => int.Parse(item.Groups[n].Value);
                Require((long)Field(1) + Field(3) <= width && (long)Field(2) + Field(4) <= height, "旧布局越界");
                rects.Add(new GlyphRect(Field(1), Field(2), Field(3), Field(4)));
            }
            return rects;
        }

        private static byte[] Render(Glyph glyph, int padding, int mode, int width, int height)
            => Render(new List<Glyph> { glyph }, padding, mode, width, height);

        private static byte[] Render(List<Glyph> glyphs, int padding, int mode, int width, int height)
        {
            var method = typeof(FontEngine).GetMethod("RenderGlyphsToTexture", BindingFlags.Static | BindingFlags.NonPublic,
                null, new[] { typeof(List<Glyph>), typeof(int), typeof(GlyphRenderMode), typeof(byte[]), typeof(int), typeof(int) }, null);
            var pixels = new byte[checked(width * height)];
            Require(method != null && (FontEngineError)method.Invoke(null, new object[] { glyphs, padding,
                (GlyphRenderMode)mode, pixels, width, height }) == FontEngineError.Success, "无法独立复绘字形");
            return pixels;
        }

        // 窗口关闭可能重置绑定但保留纹理。只认原始空闲布局能唯一排出、全图逐像素命中的单字形。
        private static (int unicode, int index, RectInt rect) Reconstruct(string yaml, byte[] expected, byte[] observed,
            int width, int height, int padding, int mode, MatchCollection old, MatchCollection bindings)
        {
            var free = Layout(yaml, "m_FreeGlyphRects", width, height);
            var used = Layout(yaml, "m_UsedGlyphRects", width, height);
            var wanted = ChangedGlyphBounds(expected, observed, width, padding);
            var existing = new HashSet<uint>(old.Cast<Match>().Select(m => uint.Parse(m.Groups[1].Value)));
            var chars = new HashSet<int>(bindings.Cast<Match>().Select(m => int.Parse(m.Groups[1].Value)));
            var pack = typeof(FontEngine).GetMethod("TryPackGlyphInAtlas", BindingFlags.Static | BindingFlags.NonPublic);
            Require(pack != null && pack.GetParameters().Length == 8, "缺少 TextCore 排版证据");
            var policy = Enum.Parse(pack.GetParameters()[2].ParameterType, "BestShortSideFit");
            var candidates = new List<(int, int, RectInt)>();
            for (int code = 0x21; code <= 0x7e; code++)
            {
                if (chars.Contains(code) || !FontEngine.TryGetGlyphIndex((uint)code, out var index) ||
                    index == 0 || existing.Contains(index)) continue;
                Require(FontEngine.TryGetGlyphWithIndexValue(index, GlyphLoadFlags.LOAD_NO_HINTING, out var glyph),
                    "候选字形无法读取");
                if (!(bool)pack.Invoke(null, new object[] { glyph, padding, policy, (GlyphRenderMode)mode, width, height,
                        new List<GlyphRect>(free), new List<GlyphRect>(used) })) continue;
                var rect = glyph.glyphRect;
                if (!wanted.Equals(new RectInt(rect.x, rect.y, rect.width, rect.height))) continue;
                var added = Render(glyph, padding, mode, width, height);
                if (MatchesAddition(expected, observed, added)) candidates.Add((code, checked((int)index), wanted));
            }
            Require(candidates.Count == 1, "无唯一可证明的动态字形");
            return candidates[0];
        }

        // Unity 6 的 TextCore 字节缓冲接口。只在临时内存复绘，不把任何 Texture2D 交给光栅器。
        private static string ProveDynamicGlyph(SerializedObject font, string yaml, byte[] expected, byte[] observed, Texture2D texture,
            string[] roots)
        {
            var glyphs = font.FindProperty("m_GlyphTable");
            var chars = font.FindProperty("m_CharacterTable");
            int padding = font.FindProperty("m_AtlasPadding").intValue;
            int mode = font.FindProperty("m_AtlasRenderMode").intValue;
            var old = Regex.Matches(yaml, @"- m_Index: (\d+)\n(?: +m_\w+: [^\n]*\n| +m_Metrics:\n)+? +m_GlyphRect:\n +m_X: (\d+)\n +m_Y: (\d+)\n +m_Width: (\d+)\n +m_Height: (\d+)");
            var bindings = Regex.Matches(yaml, @"m_Unicode: (\d+)\n +m_GlyphIndex: (\d+)");
            Require(old.Count > 0 && (glyphs.arraySize == old.Count || glyphs.arraySize == old.Count + 1) &&
                glyphs.arraySize - old.Count == chars.arraySize - bindings.Count &&
                font.FindProperty("m_AtlasPopulationMode").intValue == 1 && texture.updateCount == 0 &&
                padding >= 0 && padding <= 64 && yaml.Contains("\n  m_AtlasPadding: " + padding + "\n") &&
                yaml.Contains("\n  m_AtlasRenderMode: " + mode + "\n") && Enum.IsDefined(typeof(GlyphRenderMode), mode),
                "无法证明单个动态字形增量");
            for (int i = 0; i < bindings.Count; i++)
            {
                var ch = chars.GetArrayElementAtIndex(i);
                Require(Number(ch, "m_Unicode") == int.Parse(bindings[i].Groups[1].Value) &&
                    Number(ch, "m_GlyphIndex") == int.Parse(bindings[i].Groups[2].Value), "旧字符映射漂移");
            }

            RectInt Bounds(SerializedProperty glyph)
            {
                var rect = glyph.FindPropertyRelative("m_GlyphRect");
                return new RectInt(Number(rect, "m_X"), Number(rect, "m_Y"), Number(rect, "m_Width"), Number(rect, "m_Height"));
            }
            var source = font.FindProperty("m_SourceFontFile").objectReferenceValue as Font;
            Require(source && !EditorUtility.IsDirty(source) && AssetDatabase.IsMainAsset(source) &&
                yaml.Contains("m_SourceFontFileGUID: " + AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source)) + "\n"),
                "动态字形来源无法确认");
            string backing = VerifyFiles(AssetDatabase.GetAssetPath(source), roots);
            var face = font.FindProperty("m_FaceInfo");
            int size = (int)face.FindPropertyRelative("m_PointSize").floatValue;
            Require(size > 0 && Number(face, "m_FaceIndex") == 0 && yaml.Contains("m_PointSize: " + size + "\n") &&
                FontEngine.LoadFontFace(source, size) == FontEngineError.Success, "字形字体不可用");
            bool reset = glyphs.arraySize == old.Count;
            int unicode, index;
            RectInt box;
            if (reset)
                (unicode, index, box) = Reconstruct(yaml, expected, observed, texture.width, texture.height, padding, mode, old, bindings);
            else
            {
                var added = glyphs.GetArrayElementAtIndex(old.Count);
                index = Number(added, "m_Index");
                var binding = chars.GetArrayElementAtIndex(bindings.Count);
                unicode = Number(binding, "m_Unicode");
                Require(Number(binding, "m_GlyphIndex") == index && Number(added, "m_AtlasIndex") == 0 &&
                    !bindings.Cast<Match>().Any(m => int.Parse(m.Groups[1].Value) == unicode), "新增字形未绑定");
                box = Bounds(added);
            }
            Require(box.width > 0 && box.height > 0 && box.x >= padding && box.y >= padding &&
                (long)box.x + box.width + padding <= texture.width && (long)box.y + box.height + padding <= texture.height,
                "字形越界");
            var area = new RectInt(box.x - padding, box.y - padding, box.width + 2 * padding, box.height + 2 * padding);
            for (int i = 0; i < old.Count; i++)
            {
                var row = glyphs.GetArrayElementAtIndex(i);
                int Field(int n) => int.Parse(old[i].Groups[n].Value);
                var rect = new RectInt(Field(2), Field(3), Field(4), Field(5));
                Require(Number(row, "m_Index") == Field(1) && Field(1) != index && Bounds(row).Equals(rect) &&
                    !area.Overlaps(new RectInt(rect.x - padding, rect.y - padding, rect.width + padding * 2,
                        rect.height + padding * 2)), "旧字形或边距漂移");
            }

            Require(FontEngine.TryGetGlyphIndex((uint)unicode, out var actual) && actual == index, "字形编码不匹配");
            Require(FontEngine.TryGetGlyphWithIndexValue(actual, GlyphLoadFlags.LOAD_NO_HINTING | GlyphLoadFlags.LOAD_NO_SCALE,
                out var glyph), "字形读取失败");
            glyph.glyphRect = new GlyphRect(box.x, box.y, box.width, box.height);
            var pixels = Render(glyph, padding, mode, texture.width, texture.height);
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i] == 0) continue;
                Require(expected[i] == 0 && area.Contains(new Vector2Int(i % texture.width, i / texture.width)), "动态字形覆盖旧像素");
                expected[i] = pixels[i];
            }
            return (reset ? "reconstructed:" : "dynamic:") + unicode + ":" + index + ":" + backing;
        }

        // 多页仅认 embedded 共享源与单基页的组合。磁盘 YAML 是旧表和原始像素的唯一基线。
        internal static void VerifySource(string path, string meta, string guid, long local, string yaml)
        {
            Require(path.StartsWith("Packages/com.ember/SharedAssets/Fonts/", StringComparison.Ordinal) &&
                path.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase) &&
                !path.Split('/').Any(s => s == "" || s == "." || s == ".." || s.Contains('\\') || s.Contains(':')) &&
                Regex.IsMatch(guid, "^[a-f0-9]{32}$") && local != 0 &&
                Regex.Matches(meta, @"(?m)^guid:.*$").Count == 1 && meta.Contains("\nguid: " + guid + "\n") &&
                yaml.Contains("\n  m_SourceFontFileGUID: " + guid + "\n") &&
                yaml.Contains("\n  m_SourceFontFile: {fileID: " + local + ", guid: " + guid + ", type: 3}\n"),
                "embedded 源字体路径、引用或 meta 不符");
        }

        private static long Identity(UnityEngine.Object value, string path)
        {
            Require(value && EditorUtility.IsPersistent(value) && AssetDatabase.GetAssetPath(value) == path, "同址对象缺失");
            var id = GlobalObjectId.GetGlobalObjectIdSlow(value);
            bool found = AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value, out string guid, out long local);
            Require(found && local != 0 && guid == AssetDatabase.AssetPathToGUID(path) &&
                AssetDatabase.GUIDToAssetPath(guid) == path && GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) == value,
                "同址 GUID/localID 无法回查");
            return local;
        }

        private static string SourceProof(Font source, string yaml, string[] roots)
        {
            string path = AssetDatabase.GetAssetPath(source);
            long local = Identity(source, path);
            var importer = AssetImporter.GetAtPath(path);
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(path);
            Require(package != null && package.source == UnityEditor.PackageManager.PackageSource.Embedded &&
                Full(package.resolvedPath) == Full("Packages/com.ember") && AssetDatabase.IsMainAsset(source) &&
                AssetDatabase.LoadMainAssetAtPath(path) == source && !EditorUtility.IsDirty(source) &&
                importer is TrueTypeFontImporter && !EditorUtility.IsDirty(importer), "源字体或导入器异常");
            var meta = Read(path + ".meta");
            VerifySource(path, System.Text.Encoding.UTF8.GetString(meta).Replace("\r\n", "\n"),
                AssetDatabase.AssetPathToGUID(path), local, yaml);
            foreach (string target in roots.Select(Full))
                Require(!Inside(Full(path), target) && !Inside(Full(path + ".meta"), target), "目标与共享字体交叠");
            return path + ":" + local + ":" + Digest(Read(path)) + ":" + Digest(meta) + ":" +
                AssetDatabase.GetAssetDependencyHash(path) + ":" + EditorUtility.GetDirtyCount(importer) + ":" +
                EditorUtility.GetDirtyCount(source) + ":" + source.GetEntityId();
        }

        private static bool ValidPageCount(int length, int last, bool singlePage) =>
            singlePage ? length == 1 && last == 0 : last > 0 && last < length;

        internal static void VerifySlots(long[] slots, int last, long[] children, long original, long bound, long target,
            bool singlePage = false)
        {
            int count = last + 1;
            Require(ValidPageCount(slots.Length, last, singlePage) && children.Length == count &&
                (!singlePage || original == bound) &&
                slots.Take(count).All(x => x != 0) && slots.Skip(count).All(x => x == 0) &&
                slots.Take(count).Distinct().Count() == count && children.All(x => slots.Take(count).Contains(x)) &&
                children.Distinct().Count() == count && slots[0] == bound && original != 0 &&
                !slots.Skip(1).Contains(original) && target != 0 && slots.Contains(target), "多页槽、绑定或归属不唯一");
        }

        private static byte[] DiskPage(string yaml, out long original, out string name, long material, int width, int height)
        {
            var atlas = Regex.Match(yaml, @"\n  m_AtlasTextures:\n  - \{fileID: (-?\d+)\}\n  m_AtlasTextureIndex: 0\n");
            Require(atlas.Success && Regex.Matches(yaml, "\n--- !u!28 ").Count == 1 &&
                Regex.Matches(yaml, "\n--- !u!21 ").Count == 1 && Regex.Matches(yaml, "--- !u!114 ").Count == 1 &&
                yaml.Contains("\n  m_Material: {fileID: " + material + "}\n"), "磁盘基页或材质不唯一");
            original = long.Parse(atlas.Groups[1].Value);
            string Section(string header)
            {
                int start = yaml.IndexOf("\n--- " + header + "\n", StringComparison.Ordinal);
                Require(start >= 0, "缺少磁盘对象 " + header);
                int end = yaml.IndexOf("\n--- ", start + 1, StringComparison.Ordinal);
                return end == -1 ? yaml.Substring(start) : yaml.Substring(start, end - start);
            }
            var tex = Section("!u!28 &" + original);
            name = Regex.Match(tex, @"\n  m_Name: ([^\n]+)\n").Groups[1].Value;
            Require(Section("!u!21 &" + material).Contains("\n    - _MainTex:\n        m_Texture: {fileID: " + original + "}\n") &&
                name.Length > 0 && tex.Contains("\n  m_ObjectHideFlags: 0\n") &&
                tex.Contains("\n  m_AlphaIsTransparency: 0\n  m_ImageCount: 1\n  m_TextureDimension: 2\n") &&
                tex.Contains("\n    m_FilterMode: 1\n    m_Aniso: 1\n    m_MipBias: 0\n    m_WrapU: 0\n    m_WrapV: 0\n    m_WrapW: 0\n") &&
                tex.Contains("\n  m_ColorSpace: 1\n") &&
                tex.Contains("\n  m_Width: " + width + "\n  m_Height: " + height + "\n") &&
                tex.Contains("\n  m_TextureFormat: 1\n  m_MipCount: 1\n  m_IsReadable: 1\n"), "磁盘材质或纹理配置不符");
            var data = Regex.Matches(tex, @"\n  _typelessdata: ([a-fA-F0-9]+)\n");
            Require(data.Count == 1 && data[0].Groups[1].Length == checked(width * height * 2), "磁盘基页数据异常");
            var hex = data[0].Groups[1].Value;
            int Digit(char c) => c <= '9' ? c - '0' : (c | 32) - 'a' + 10;
            var expected = new byte[width * height];
            for (int i = 0; i < expected.Length; i++) expected[i] = (byte)(Digit(hex[i * 2]) * 16 + Digit(hex[i * 2 + 1]));
            return expected;
        }

        internal static void Reserve(List<RectInt> areas, RectInt box, int pad, int width, int height, string label)
        {
            Require(box.width > 0 && box.height > 0 && box.x >= pad && box.y >= pad &&
                (long)box.x + box.width + pad <= width && (long)box.y + box.height + pad <= height, label + " 字形越界");
            var area = new RectInt(box.x - pad, box.y - pad, box.width + 2 * pad, box.height + 2 * pad);
            Require(!areas.Any(a => a.Overlaps(area)), label + " 字形边距重叠");
            areas.Add(area);
        }

        internal static void VerifyPage(int page, int width, List<RectInt> areas, byte[] basis, byte[] draw,
            byte[] cpu, byte[] gpu, int padding = 0)
        {
            Require(basis.Length == draw.Length && draw.Length == cpu.Length && cpu.Length == gpu.Length &&
                areas.Count > 0, "图集页缺失 " + page);
            var owners = new bool[draw.Length];
            foreach (var area in areas)
            {
                bool ink = false;
                for (int y = area.y; y < area.yMax; y++)
                for (int x = area.x; x < area.xMax; x++)
                {
                    int i = y * width + x;
                    if (basis[i] != 0 || owners[i]) throw new InvalidDataException($"页 {page} 覆盖旧区 {i}");
                    owners[i] = true;
                    ink |= draw[i] != 0 && x >= area.x + padding && x < area.xMax - padding &&
                        y >= area.y + padding && y < area.yMax - padding;
                }
                Require(ink, $"页 {page} 空复绘 {area}");
            }
            for (int i = 0; i < draw.Length; i++)
            {
                if (cpu[i] != gpu[i]) throw new InvalidDataException($"页 {page} CPU/GPU 不同 {i}");
                if ((draw[i] != 0 && !owners[i]) || (basis[i] | draw[i]) != cpu[i])
                    throw new InvalidDataException($"页 {page} 复绘首差 {i}");
            }
        }

        internal static void VerifyBindings(int[] indices, int[] characters, int[] bindings, int[] oldChars, int[] oldBindings)
        {
            Require(indices.Length == characters.Length && bindings.Length == indices.Length &&
                indices.All(i => i > 0) && characters.Distinct().Count() == characters.Length &&
                bindings.Distinct().Count() == indices.Length && indices.OrderBy(i => i).SequenceEqual(bindings.OrderBy(i => i)) &&
                oldChars.Length == oldBindings.Length && oldChars.SequenceEqual(characters.Take(oldChars.Length)) &&
                oldBindings.SequenceEqual(bindings.Take(oldBindings.Length)), "孤立字形、重复绑定或旧字符映射漂移");
        }

        private static void DrawPages(SerializedObject font, string yaml, byte[] basis, byte[][] cpu, byte[][] gpu,
            int width, int height, int pad, int mode)
        {
            var glyphs = font.FindProperty("m_GlyphTable");
            var chars = font.FindProperty("m_CharacterTable");
            int first = yaml.IndexOf("\n  m_GlyphTable:\n", StringComparison.Ordinal);
            int second = yaml.IndexOf("\n  m_CharacterTable:\n", StringComparison.Ordinal);
            int end = yaml.IndexOf("\n  m_AtlasTextures:\n", StringComparison.Ordinal);
            Require(first >= 0 && second > first && end > second, "缺少旧表");
            var old = yaml.Substring(first, second - first).Split(new[] { "\n  - m_Index: " }, StringSplitOptions.None).Skip(1).ToArray();
            var mapping = yaml.Substring(second, end - second);
            var pairs = Regex.Matches(mapping, @"\n  - m_ElementType: 1\n    m_Unicode: (\d+)\n    m_GlyphIndex: (\d+)\n    m_Scale: 1(?=\n|$)");
            Require(old.Length > 0 && old.Length == pairs.Count && pairs.Count == Regex.Matches(mapping, "\n  - ").Count &&
                old.Length < glyphs.arraySize && glyphs.arraySize == chars.arraySize, "旧表长度不符");
            int[] Column(SerializedProperty table, string key) => Enumerable.Range(0, table.arraySize)
                .Select(i => Number(table.GetArrayElementAtIndex(i), key)).ToArray();
            var indices = Column(glyphs, "m_Index");
            var unicode = Column(chars, "m_Unicode");
            var bindings = Column(chars, "m_GlyphIndex");
            VerifyBindings(indices, unicode, bindings, pairs.Cast<Match>().Select(x => int.Parse(x.Groups[1].Value)).ToArray(),
                pairs.Cast<Match>().Select(x => int.Parse(x.Groups[2].Value)).ToArray());
            Require(indices.Take(old.Length).OrderBy(i => i).SequenceEqual(bindings.Take(old.Length).OrderBy(i => i)), "旧表孤立字形");
            for (int i = 0; i < chars.arraySize; i++)
            {
                var ch = chars.GetArrayElementAtIndex(i);
                Require(Number(ch, "m_ElementType") == 1 && ch.FindPropertyRelative("m_Scale").floatValue == 1 &&
                    FontEngine.TryGetGlyphIndex((uint)unicode[i], out var actual) && actual == bindings[i],
                    $"字符 U+{unicode[i]:X4} 来源不符");
            }
            var areas = cpu.Select(_ => new List<RectInt>()).ToArray();
            var groups = cpu.Select(_ => new List<Glyph>()).ToArray();
            int previous = 0, retained = 0;
            for (int i = 0; i < indices.Length; i++)
            {
                var row = glyphs.GetArrayElementAtIndex(i);
                int page = Number(row, "m_AtlasIndex");
                string label = $"页 {page} 字形 {indices[i]}";
                Require(page >= previous && page < cpu.Length && row.FindPropertyRelative("m_Scale").floatValue == 1 &&
                    Number(row, "m_ClassDefinitionType") == 0, label + " 顺序或属性不符");
                previous = page;
                Require(FontEngine.TryGetGlyphWithIndexValue((uint)indices[i], GlyphLoadFlags.LOAD_NO_HINTING, out var gl),
                    label + " 无法读取");
                var r = row.FindPropertyRelative("m_GlyphRect");
                var rect = new RectInt(Number(r, "m_X"), Number(r, "m_Y"), Number(r, "m_Width"), Number(r, "m_Height"));
                float Metric(string key) => row.FindPropertyRelative("m_Metrics.m_" + key).floatValue;
                var values = new[] { Metric("Width"), Metric("Height"), Metric("HorizontalBearingX"),
                    Metric("HorizontalBearingY"), Metric("HorizontalAdvance") };
                var m = gl.metrics;
                Require(gl.glyphRect.width == rect.width && gl.glyphRect.height == rect.height &&
                    values.SequenceEqual(new[] { m.width, m.height, m.horizontalBearingX, m.horizontalBearingY, m.horizontalAdvance }),
                    label + " 尺寸或度量不符");
                if (i < old.Length)
                {
                    var lines = old[i].Split('\n');
                    Require(page == 0 && lines.Length == 15 && lines[0] == indices[i].ToString() &&
                        lines[1] == "    m_Metrics:" && lines[7] == "    m_GlyphRect:" &&
                        lines[8] == "      m_X: " + rect.x && lines[9] == "      m_Y: " + rect.y &&
                        lines[10] == "      m_Width: " + rect.width && lines[11] == "      m_Height: " + rect.height &&
                        lines[12] == "    m_Scale: 1" && lines[13] == "    m_AtlasIndex: 0" &&
                        lines[14] == "    m_ClassDefinitionType: 0", label + " 旧字形漂移");
                    var names = new[] { "Width", "Height", "HorizontalBearingX", "HorizontalBearingY", "HorizontalAdvance" };
                    for (int j = 0; j < names.Length; j++)
                    {
                        var prefix = "      m_" + names[j] + ": ";
                        Require(lines[2 + j].StartsWith(prefix, StringComparison.Ordinal) &&
                            float.Parse(lines[2 + j].Substring(prefix.Length), System.Globalization.CultureInfo.InvariantCulture)
                            == values[j], label + " 旧度量漂移");
                    }
                    Reserve(areas[0], rect, pad, width, height, label);
                    retained++;
                    continue;
                }
                // TMP 空格只记录 advance，无墨迹或占位，仍要求来源、度量和唯一映射完全匹配。
                if (rect.Equals(default(RectInt)) && page == 0 && unicode[Array.IndexOf(bindings, indices[i])] == 32 &&
                    m.width == 0 && m.height == 0 && m.horizontalAdvance > 0) continue;
                Reserve(areas[page], rect, pad, width, height, label);
                gl.glyphRect = new GlyphRect(rect.x, rect.y, rect.width, rect.height);
                groups[page].Add(gl);
            }
            areas[0].RemoveRange(0, retained);
            for (int n = 0; n < groups.Length; n++)
            {
                var draw = Render(groups[n], pad, mode, width, height);
                VerifyPage(n, width, areas[n], n == 0 ? basis : new byte[basis.Length], draw, cpu[n], gpu[n], pad);
            }
        }

        private static string ProveDynamicPages(Texture2D texture, UnityEngine.Object main, string path, byte[] initial, string[] roots,
            string[] targets, bool singlePage)
        {
            Require(main.GetType().FullName == "TMPro.TMP_FontAsset" && AssetDatabase.IsMainAsset(main), "非 TMP 字体");
            string yaml = File.ReadAllText(path).Replace("\r\n", "\n");
            using var font = new SerializedObject(main);
            int Config(string key)
            {
                int value = font.FindProperty(key).intValue;
                Require(yaml.Contains("\n  " + key + ": " + value + "\n"), key + " 配置漂移");
                return value;
            }
            int width = Config("m_AtlasWidth"), height = Config("m_AtlasHeight"), pad = Config("m_AtlasPadding");
            int mode = Config("m_AtlasRenderMode");
            Require(width == texture.width && height == texture.height && pad >= 0 && pad <= 64 &&
                mode == (int)GlyphRenderMode.SDFAA && Config("m_AtlasPopulationMode") == 1 &&
                font.FindProperty("m_IsMultiAtlasTexturesEnabled").boolValue &&
                yaml.Contains("\n  m_IsMultiAtlasTexturesEnabled: 1\n"), "非受支持的动态多页配置");
            var material = font.FindProperty("m_Material").objectReferenceValue as Material;
            var source = font.FindProperty("m_SourceFontFile").objectReferenceValue as Font;
            byte[] basis = DiskPage(yaml, out long original, out var name, Identity(material, path), width, height);
            var face = font.FindProperty("m_FaceInfo");
            var fields = Regex.Match(yaml, @"\n  m_FaceInfo:\n((?:    m_\w+: [^\n]*\n)+)  m_Material:").Groups[1].Value;
            Require(fields.Length > 0, "磁盘 face 配置缺失");
            foreach (var line in fields.TrimEnd('\n').Split('\n'))
            {
                int split = line.IndexOf(": ", StringComparison.Ordinal);
                var field = face.FindPropertyRelative(line.Substring(4, split - 4));
                string text = line.Substring(split + 2);
                Require(field != null && field.propertyType switch
                {
                    SerializedPropertyType.String => field.stringValue == text,
                    SerializedPropertyType.Integer => field.intValue.ToString() == text,
                    SerializedPropertyType.Float => field.floatValue == float.Parse(text, System.Globalization.CultureInfo.InvariantCulture),
                    _ => false
                }, "字体 face 参数漂移 " + line);
            }
            float size = face.FindPropertyRelative("m_PointSize").floatValue;
            Require(size > 0 && size == (int)size && Number(face, "m_FaceIndex") == 0 &&
                yaml.Contains("\n  m_FaceInfo:\n    m_FaceIndex: 0\n") && yaml.Contains("\n    m_PointSize: " + (int)size + "\n"),
                "字体 face 配置异常");
            var all = targets.Concat(roots).ToArray();
            var before = VerifyFiles(path, roots);
            string Snapshot(out byte[][] cpu, out byte[][] gpu)
            {
                using var current = new SerializedObject(main);
                var pages = current.FindProperty("m_AtlasTextures");
                int last = current.FindProperty("m_AtlasTextureIndex").intValue;
                Require(ValidPageCount(pages.arraySize, last, singlePage) && !EditorUtility.IsDirty(main) && !EditorUtility.IsDirty(material) &&
                    !EditorUtility.IsDirty(AssetImporter.GetAtPath(path)) && material.HasProperty("_MainTex") &&
                    material.GetTexture("_MainTex") == material.mainTexture, "主资产或材质异常");
                var slots = new long[pages.arraySize];
                var proof = new System.Text.StringBuilder(SourceProof(source, yaml, all));
                proof.Append(':').Append(Identity(main, path)).Append(':').Append(main.GetEntityId().ToString()).Append(':')
                    .Append(EditorUtility.GetDirtyCount(main)).Append(':').Append(AssetDatabase.GetAssetDependencyHash(path))
                    .Append(':').Append(material.GetEntityId().ToString()).Append(':').Append(EditorUtility.GetDirtyCount(material))
                    .Append(':').Append(EditorJsonUtility.ToJson(main)).Append(':').Append(EditorJsonUtility.ToJson(material));
                cpu = new byte[last + 1][];
                gpu = new byte[last + 1][];
                for (int i = 0; i < pages.arraySize; i++)
                {
                    var slot = pages.GetArrayElementAtIndex(i);
                    if (i > last)
                    {
                        Require(!slot.objectReferenceValue && slot.objectReferenceEntityIdValue.Equals(default(EntityId)), "尾部非空");
                        continue;
                    }
                    var t = slot.objectReferenceValue as Texture2D;
                    slots[i] = Identity(t, path);
                    Require(AssetDatabase.IsSubAsset(t) && t.isReadable && t.width == width && t.height == height &&
                        t.hideFlags == HideFlags.None && t.name == (i == 0 ? name : name + " " + i) &&
                        t.filterMode == FilterMode.Bilinear && t.anisoLevel == 1 && t.mipMapBias == 0 &&
                        t.wrapModeU == TextureWrapMode.Repeat && t.wrapModeV == TextureWrapMode.Repeat &&
                        t.wrapModeW == TextureWrapMode.Repeat && !t.alphaIsTransparency && t.isDataSRGB &&
                        t.dimension == TextureDimension.Tex2D &&
                        t.format == TextureFormat.Alpha8 && t.mipmapCount == 1 && t.imageContentsHash.isValid &&
                        t.updateCount == 0, "页属性异常 " + i);
                    cpu[i] = t.GetRawTextureData();
                    var request = AsyncGPUReadback.Request(t, 0);
                    request.WaitForCompletion();
                    Require(!request.hasError && cpu[i].Length == basis.Length, "页回读异常 " + i);
                    gpu[i] = request.GetData<byte>().ToArray();
                    Require(cpu[i].SequenceEqual(gpu[i]) && (t != texture || initial.SequenceEqual(gpu[i])), "页回读漂移 " + i);
                    proof.Append(':').Append(slots[i]).Append(':').Append(t.GetEntityId().ToString()).Append(':')
                        .Append(EditorUtility.IsDirty(t)).Append(':').Append(EditorUtility.GetDirtyCount(t)).Append(':')
                        .Append(t.imageContentsHash).Append(':').Append(t.updateCount).Append(':').Append(Digest(cpu[i]));
                }
                var children = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Texture2D>().Select(t => Identity(t, path)).ToArray();
                VerifySlots(slots, last, children, original, Identity(material.mainTexture, path), Identity(texture, path), singlePage);
                return Digest(System.Text.Encoding.UTF8.GetBytes(proof.ToString()));
            }
            var stamp = Snapshot(out var observed, out var readback);
            Require(FontEngine.LoadFontFace(source, (int)size) == FontEngineError.Success, "无法载入共享源字体");
            DrawPages(font, yaml, basis, observed, readback, width, height, pad, mode);
            Require(stamp == Snapshot(out _, out _) && before == VerifyFiles(path, roots), "多页证据漂移");
            return (singlePage ? "single-page:" : "multi:") + observed.Length + ":" + stamp;
        }

        // 先判定表增量。盘底像素未变也可能是有映射但没有墨迹的动态页。
        internal static int GlyphDelta(string yaml, int glyphs, int characters)
        {
            int first = yaml.IndexOf("\n  m_GlyphTable:\n", StringComparison.Ordinal);
            int second = yaml.IndexOf("\n  m_CharacterTable:\n", StringComparison.Ordinal);
            int end = yaml.IndexOf("\n  m_AtlasTextures:\n", StringComparison.Ordinal);
            Require(first >= 0 && second > first && end > second, "缺少图集表");
            int oldGlyphs = Regex.Matches(yaml.Substring(first, second - first), @"\n  - m_Index: \d+(?=\n|$)").Count;
            int oldCharacters = Regex.Matches(yaml.Substring(second, end - second), @"\n  - m_ElementType: \d+(?=\n|$)").Count;
            int delta = glyphs - oldGlyphs;
            Require(oldGlyphs > 0 && oldCharacters > 0 && delta >= 0 && characters - oldCharacters == delta,
                "字形和字符表增量不一致");
            return delta;
        }

        private static string Atlas(Texture2D texture, UnityEngine.Object main, string path, byte[] gpu, string[] roots,
            string[] targets)
        {
            using var font = new SerializedObject(main);
            var atlases = font.FindProperty("m_AtlasTextures");
            if (atlases.arraySize > 1) return ProveDynamicPages(texture, main, path, gpu, roots, targets, singlePage: false);
            Require(texture.isReadable && atlases.arraySize == 1 && atlases.GetArrayElementAtIndex(0).objectReferenceValue == texture,
                "非单图集纹理");
            var cpu = texture.GetRawTextureData();
            Require(cpu.SequenceEqual(gpu), "CPU/GPU 像素不同");
            string yaml = File.ReadAllText(path).Replace("\r\n", "\n");
            Require(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(texture, out string _, out long local) &&
                yaml.Contains("--- !u!28 &" + local + "\nTexture2D:") && yaml.Contains("m_AtlasTextures:\n  - {fileID: " + local + "}") &&
                yaml.Contains("m_AtlasWidth: " + texture.width + "\n") && yaml.Contains("m_AtlasHeight: " + texture.height + "\n"),
                "磁盘图集身份不符");
            int delta = GlyphDelta(yaml, font.FindProperty("m_GlyphTable").arraySize, font.FindProperty("m_CharacterTable").arraySize);
            if (delta > 1) return ProveDynamicPages(texture, main, path, gpu, roots, targets, singlePage: true);
            var data = Regex.Matches(yaml, @"\n  _typelessdata: ([a-fA-F0-9]+)\n");
            Require(data.Count == 1 && data[0].Groups[1].Length == cpu.Length * 2, "缺少唯一图集数据");
            var hex = data[0].Groups[1].Value;
            int Digit(char c) => c <= '9' ? c - '0' : (c | 32) - 'a' + 10;
            var expected = new byte[cpu.Length];
            for (int i = 0; i < expected.Length; i++) expected[i] = (byte)(Digit(hex[i * 2]) * 16 + Digit(hex[i * 2 + 1]));
            string proof = delta == 0 && expected.SequenceEqual(cpu) ? "serialized" : ProveDynamicGlyph(font, yaml, expected, cpu, texture, roots);
            VerifyPixels(expected, cpu);
            return proof + ":cpu:" + Digest(cpu);
        }
        #endregion

        #region 外部方法
        internal static RectInt ChangedGlyphBounds(byte[] expected, byte[] observed, int width, int padding)
        {
            Require(width > 0 && expected.Length == observed.Length && expected.Length % width == 0 && padding >= 0,
                "图集尺寸无效");
            int x0 = width, y0 = expected.Length / width, x1 = -1, y1 = -1;
            for (int i = 0; i < expected.Length; i++)
            {
                if (expected[i] == observed[i]) continue;
                Require(expected[i] == 0, "旧图集像素被改写");
                x0 = Math.Min(x0, i % width);
                y0 = Math.Min(y0, i / width);
                x1 = Math.Max(x1, i % width);
                y1 = Math.Max(y1, i / width);
            }
            Require(x1 - x0 >= padding * 2 && y1 - y0 >= padding * 2, "像素增量无法证明单个字形");
            return new RectInt(x0 + padding, y0 + padding, x1 - x0 + 1 - padding * 2, y1 - y0 + 1 - padding * 2);
        }

        internal static bool MatchesAddition(byte[] expected, byte[] observed, byte[] added)
        {
            if (expected.Length != observed.Length || expected.Length != added.Length) return false;
            bool changed = false;
            for (int i = 0; i < expected.Length; i++)
            {
                if (added[i] != 0 && expected[i] != 0) return false;
                if ((expected[i] | added[i]) != observed[i]) return false;
                changed |= added[i] != 0;
            }
            return changed;
        }

        internal static bool Owned(bool mainDirty, bool persistent, bool subAsset, bool isMain) =>
            !mainDirty && persistent && subAsset && !isMain;

        internal static void VerifyPixels(byte[] expected, byte[] observed)
        {
            Require(expected.Length > 0 && expected.SequenceEqual(observed), "像素与可证明的导入内容不一致");
        }

        internal static string VerifyFiles(string path, params string[] roots)
        {
            Require(path.StartsWith("Assets/", StringComparison.Ordinal) &&
                EmberProjectSetup.BusinessDirectories.Any(d => path.StartsWith("Assets/" + d + "/", StringComparison.Ordinal)) &&
                !path.Split('/').Any(x => x == ".." || x == "." || x == "" || x.Contains('\\') || x.Contains(':')), "非受管路径");
            string relative = path.Substring(7);
            var all = new[] { Application.dataPath }.Concat(roots).Select(Full).ToArray();
            for (int i = 0; i < all.Length; i++)
                for (int j = 0; j < i; j++)
                    Require(!Inside(all[i], all[j]) && !Inside(all[j], all[i]), "来源或副本别名");
            var bytes = Read(path);
            var meta = Read(path + ".meta");
            Require(bytes.Length > 0 && meta.Length > 0 && roots.Length > 0, "缺少字体原件");
            foreach (string root in roots)
            {
                var copy = Path.Combine(root, relative);
                Require(bytes.SequenceEqual(Read(copy)) && meta.SequenceEqual(Read(copy + ".meta")), "字体或 meta 与原件/暂存不一致");
            }
            return relative + ":" + Digest(bytes) + ":" + Digest(meta);
        }

        internal static void VerifyTargets(string[] targets, params string[] scratch)
        {
            Require(targets.Length == 5, "派生写入目标不完整");
            var paths = targets.Concat(scratch).Select(Full).ToArray();
            for (int i = 0; i < paths.Length; i++)
            {
                foreach (string dir in EmberProjectSetup.BusinessDirectories)
                {
                    var root = Full(Path.Combine(Application.dataPath, dir));
                    Require(!Inside(paths[i], root) && !Inside(root, paths[i]), "事务可能写入作者文件");
                }
                for (int j = 0; j < i; j++)
                    Require(!Inside(paths[i], paths[j]) && !Inside(paths[j], paths[i]), "事务目标交叠");
            }
        }

        // 动态字体释放图集后，逻辑尺寸可为零，GPU 仍持有单个全透明的 Alpha8 占位像素。
        internal static bool EmptyFontPlaceholder(bool trueType, int width, int height, int gpuWidth, int gpuHeight,
            int layers, int layerSize, byte[] gpu) =>
            trueType && width == 0 && height == 0 && gpuWidth == 1 && gpuHeight == 1 &&
            layers == 1 && layerSize == 1 && gpu.Length == 1 && gpu[0] == 0;

        internal static bool Inspect(UnityEngine.Object asset, string id, out string evidence, params string[] copies)
        {
            try
            {
                Require(asset && EditorUtility.IsPersistent(asset) && EditorUtility.IsDirty(asset) &&
                    EmberProjectDirtyAssets.ImportedFontTexture(asset) && AssetDatabase.IsSubAsset(asset), "不属于干净字体的导入子纹理");
                var texture = (Texture2D)asset;
                string path = AssetDatabase.GetAssetPath(asset);
                var targets = EmberProjectSetup.DerivedTargets(id);
                VerifyTargets(targets);
                var roots = new[] { targets[0] }.Concat(copies).ToArray();
                string backing = VerifyFiles(path, roots);
                var main = AssetDatabase.LoadMainAssetAtPath(path);
                Require(File.ReadLines(path + ".meta").Count(line => line.Trim() == "guid: " + AssetDatabase.AssetPathToGUID(path)) == 1,
                    "导入 GUID 与磁盘 meta 不符");
                var importer = AssetImporter.GetAtPath(path);
                Require(Owned(EditorUtility.IsDirty(main), EditorUtility.IsPersistent(asset), AssetDatabase.IsSubAsset(asset),
                    AssetDatabase.IsMainAsset(asset)), "主资产或纹理身份漂移");
                Require(importer && !EditorUtility.IsDirty(importer) && texture.format == TextureFormat.Alpha8 &&
                    texture.mipmapCount == 1 && texture.imageContentsHash.isValid && SystemInfo.supportsAsyncGPUReadback,
                    "缺少稳定导入或纹理证据");
                var request = AsyncGPUReadback.Request(texture, 0);
                request.WaitForCompletion();
                Require(!request.hasError, "GPU 回读失败");
                byte[] gpu = request.GetData<byte>().ToArray();
                bool placeholder = EmptyFontPlaceholder(main is Font && importer is TrueTypeFontImporter,
                    texture.width, texture.height, request.width, request.height, request.layerCount, request.layerDataSize, gpu);
                Require(placeholder || (texture.width > 0 && texture.height > 0 &&
                    gpu.Length == (long)texture.width * texture.height), "图集布局不支持");
                string proof;
                if (main is Font font)
                {
                    Require(importer is TrueTypeFontImporter && font.dynamic && font.material &&
                        font.material.mainTexture == texture && !texture.isReadable, "无法证明动态字体纹理归属");
                    VerifyPixels(new byte[gpu.Length], gpu);
                    proof = placeholder ? "empty-dynamic-font:placeholder-1x1" : "empty-dynamic-font";
                }
                else proof = Atlas(texture, main, path, gpu, roots, targets);
                evidence = ":derived:" + id + ":" + GlobalObjectId.GetGlobalObjectIdSlow(main) + ":" +
                    EditorUtility.GetDirtyCount(main) + ":" + AssetDatabase.GetAssetDependencyHash(path) + ":" +
                    texture.width + "x" + texture.height + ":" + texture.format + ":" + texture.updateCount +
                    ":gpu:" + Digest(gpu) + ":" + proof + ":" + backing;
                return true;
            }
            catch (Exception error)
            {
                evidence = ":derived-rejected:" + error.GetBaseException().Message;
                return false;
            }
        }
        #endregion
    }
}

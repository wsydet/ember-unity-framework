using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Ember.Core.Editor
{
    /// <summary>仅接受能定位到唯一特性参数的声明子集。相对路径以 Assets 为根。</summary>
    internal sealed class ModuleDeclarationReader
    {
        #region 内部参数
        internal sealed class Declaration
        {
            internal string Assembly, Type, Path, Guid, Reason, Owner, Text, Raw;
            internal int Phase, Offset, Length, Line;
            internal bool Enabled, Known;
            internal string Key => Assembly + "/" + Type;
            internal string Change(bool value) => Length == 0 ? ", Enabled = false" : value ? "true" : "false";
            internal string Diff(bool value) => $"{Path}:{Line}   {(Length == 0 ? "缺省 true" : Text.Substring(Offset, Length))} → {Change(value)}";
        }

#pragma warning disable CS0649
        [Serializable] private sealed class Definition
        {
            public string name, reference;
            public string[] includePlatforms, excludePlatforms, defineConstraints, optionalUnityReferences;
        }
#pragma warning restore CS0649
        private static readonly UTF8Encoding Utf = new(false, true);
        internal readonly Dictionary<string, Declaration> Rows = new();
        internal readonly List<string> Issues = new();
        internal readonly string Digest, OutsideDigest;

        // P 仍然只覆盖受管五根。另行绑定其余本地编译输入，包含缺失后新增的文件。
        internal string FirstChange(ModuleDeclarationReader other)
        {
            return _files.Keys.Union(other._files.Keys).OrderBy(p => p, StringComparer.Ordinal)
                .FirstOrDefault(p => !_files.TryGetValue(p, out var left) || !other._files.TryGetValue(p, out var right)
                    || !left.SequenceEqual(right));
        }
        private readonly Dictionary<string, List<(string path, string header, string error)>> _parts = new();
        private readonly Dictionary<string, Definition> _folders = new(), _references = new();
        private readonly HashSet<string> _shadowed = new();
        private readonly Dictionary<string, byte[]> _files;
        private readonly TemplateInfo _template;
        #endregion

        #region 外部方法
        internal static string Hash(byte[] raw)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(raw)).Replace("-", "");
        }

        internal static ModuleDeclarationReader Disk(string assets, TemplateInfo template)
        {
            IEnumerable<string> Walk(string folder)
            {
                EmberTemplateTransaction.ValidatePathLinks(folder);
                foreach (string file in Directory.EnumerateFiles(folder))
                    yield return Path.GetRelativePath(assets, file).Replace('\\', '/');
                foreach (string child in Directory.EnumerateDirectories(folder))
                    if (!Path.GetFileName(child).EndsWith("~") && !Path.GetFileName(child).StartsWith("."))
                        foreach (string item in Walk(child)) yield return item;
            }
            return new ModuleDeclarationReader(Walk(assets), path =>
            {
                string file = Path.Combine(assets, path);
                EmberTemplateTransaction.ValidatePathLinks(file);
                return File.ReadAllBytes(file);
            }, template);
        }

        internal ModuleDeclarationReader(IEnumerable<string> paths, Func<string, byte[]> read, TemplateInfo template)
        {
            _template = template;
            string[] suffix = { ".asmdef", ".asmref", ".cs", ".rsp", ".dll" };
            _files = paths.Where(p => suffix.Any(s => p.EndsWith(s, StringComparison.OrdinalIgnoreCase)
                || p.EndsWith(s + ".meta", StringComparison.OrdinalIgnoreCase))).ToDictionary(p => p, read);
            Digest = Fingerprint(null);
            OutsideDigest = Fingerprint(null, true);
            foreach (string p in _files.Keys.Where(p => p.EndsWith(".asmdef") || p.EndsWith(".asmref")))
            {
                try
                {
                    var def = JsonUtility.FromJson<Definition>(Utf.GetString(_files[p]).TrimStart('\uFEFF'));
                    var dir = Folder(p);
                    if (!_folders.TryAdd(dir, def)) _folders[dir] = null;
                    if (p.EndsWith(".asmdef") && def != null)
                        foreach (var id in new[] { def.name, "GUID:" + GuidOf(p) })
                            if (!string.IsNullOrEmpty(id) && !_references.TryAdd(id, def)) _references[id] = null;
                }
                catch (Exception ex) { _folders[Folder(p)] = null; Issues.Add(p + " " + ex.Message); }
            }
            foreach (var p in _files.Keys.Where(p => p.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    string source = Utf.GetString(_files[p]);
                    if (source.Contains("EmberModule") || source.Contains("partial") || source.Contains("ModuleBase") || source.Contains("class ModulePhase"))
                        Parse(p, source);
                }
                catch (Exception ex) { Issues.Add(p + " · 无法解析 " + ex.Message); }
            }
            foreach (var row in Rows.Values)
            {
                var parts = _parts[row.Key];
                if (_shadowed.Contains(row.Assembly)) row.Reason = "同程序集存在同名特性或阶段类型";
                string header = string.Join(" ", parts.Select(x => x.header));
                if (parts.Count > 1 && parts.Any(x => !x.header.Contains("partial"))) row.Reason = "重复类型";
                row.Reason ??= parts.Select(x => x.error).FirstOrDefault(x => x != null);
                if (!(header.Contains("EmberSingleton<" + Short(row.Type) + ">") && header.Contains("IEmberModule"))
                    && !header.Contains("EmberTableModuleBase<" + Short(row.Type) + ">")
                    && !header.Contains("EmberSceneUIModuleBase<" + Short(row.Type) + ">"))
                    row.Reason ??= "继承或单例形状待核";
                if (header.Contains("abstract") || row.Phase == 0) row.Reason ??= "抽象类型或保留阶段";
            }
            foreach (var group in Rows.Values.Where(r => r.Guid != null).GroupBy(r => r.Guid))
                if (group.Select(r => r.Path).Distinct().Count() > 1)
                    foreach (var row in group) row.Reason = "重复 GUID";
        }

        internal string Fingerprint(Dictionary<string, byte[]> replacements, bool outside = false)
        {
            var lines = _files.Where(x => outside != EmberProjectSetup.BusinessDirectories.Any(d => x.Key.StartsWith(d + "/", StringComparison.Ordinal)))
                .OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + "\0" +
                    Hash(replacements != null && replacements.TryGetValue(x.Key, out var bytes) ? bytes : x.Value));
            return Hash(Utf.GetBytes(string.Join("\n", lines)));
        }

        internal Dictionary<string, byte[]> Patch(Dictionary<string, bool> delta)
        {
            var result = new Dictionary<string, byte[]>();
            foreach (var group in delta.Keys.Select(k => Rows[k]).GroupBy(x => x.Path))
            {
                string text = group.First().Text;
                int end = text.Length;
                foreach (var r in group.OrderByDescending(x => x.Offset))
                {
                    if (!r.Known || r.Reason != null || r.Enabled == delta[r.Key] || r.Offset + r.Length >= end)
                        throw new IOException(r.Key + " · 不可修改 " + r.Reason);
                    text = text.Remove(r.Offset, r.Length).Insert(r.Offset, r.Change(delta[r.Key]));
                    end = r.Offset;
                }
                result.Add(group.Key, Utf.GetBytes(text));
            }
            return result;
        }
        #endregion

        #region 内部方法
        private static string Short(string type) => type.Split('.').Last();
        private static string Folder(string path) => path.LastIndexOf('/') < 0 ? "" : path.Substring(0, path.LastIndexOf('/'));
        private string GuidOf(string p)
        {
            if (!_files.TryGetValue(p + ".meta", out var raw)) return null;
            var id = Utf.GetString(raw).Split('\n').SingleOrDefault(l => l.StartsWith("guid: "))?.Substring(6).Trim();
            return Guid.TryParseExact(id, "N", out _) ? id : null;
        }

        private string AssemblyOf(string path, out string problem)
        {
            problem = null;
            for (string dir = Folder(path); ; dir = Folder(dir))
            {
                if (_folders.TryGetValue(dir, out var def))
                {
                    if (def?.reference != null) _references.TryGetValue(def.reference, out def);
                    if (string.IsNullOrEmpty(def?.name) || !_references.TryGetValue(def.name, out var same) || same != def)
                        problem = "程序集或引用不唯一";
                    else if (new[] { def.includePlatforms, def.excludePlatforms, def.defineConstraints, def.optionalUnityReferences }
                        .Any(x => x?.Length > 0) || def.name.EndsWith(".Tests") || def.name.EndsWith(".Editor"))
                        problem = "平台、测试或条件程序集";
                    return def?.name ?? "?";
                }
                if (dir == "") break;
            }
            if (path.Split('/').Contains("Editor")) { problem = "Editor"; return "Assembly-CSharp-Editor"; }
            return "Assembly-CSharp";
        }

        // 词法位置使用 UTF-16 索引，严格 UTF-8 往返，BOM 保留在原文本中。
        private static List<(string value, int start)> Lex(string s)
        {
            var tokens = new List<(string, int)>();
            for (int i = 0; i < s.Length;)
            {
                int begin = i;
                char c = s[i++];
                if (char.IsWhiteSpace(c) || c == '\uFEFF') continue;
                if (c == '#' && (s.AsSpan(i).StartsWith("region".AsSpan()) || s.AsSpan(i).StartsWith("endregion".AsSpan())))
                {
                    int word = s[i] == 'r' ? 6 : 9;
                    if (i + word == s.Length || char.IsWhiteSpace(s[i + word]))
                    { while (i < s.Length && s[i] != '\n' && s[i] != '\r') i++; continue; }
                }
                if (c == '/' && i < s.Length && s[i] == '/') { while (i < s.Length && s[i] != '\n' && s[i] != '\r') i++; continue; }
                if (c == '/' && i < s.Length && s[i] == '*')
                {
                    i = s.IndexOf("*/", i + 1, StringComparison.Ordinal) + 2;
                    if (i == 1) throw new FormatException("未闭合注释");
                    continue;
                }
                if (c == '"' || c == '\'')
                {
                    bool verbatim = begin > 0 && s[begin - 1] == '@';
                    for (;;)
                    {
                        if (i >= s.Length) throw new FormatException("未闭合字符串");
                        char next = s[i++];
                        if (!verbatim && next == '\\') { i++; continue; }
                        if (next != c) continue;
                        if (verbatim && i < s.Length && s[i] == c) { i++; continue; }
                        break;
                    }
                    tokens.Add(("literal", begin));
                    continue;
                }
                if (char.IsLetterOrDigit(c) || c == '_')
                    while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++;
                tokens.Add((s.Substring(begin, i - begin), begin));
            }
            return tokens;
        }

        private void Parse(string path, string source)
        {
            var items = Lex(source);
            string[] t = items.Select(x => x.value).ToArray();
            string Join(int start, int count) => string.Concat(t.Skip(start).Take(count));
            string assembly = AssemblyOf(path, out string error);
            var owner = EmberTemplateOwnership.Classify(_template, path);
            string guid = GuidOf(path);
            if (!path.StartsWith("Game/", StringComparison.Ordinal) || guid == null) error ??= "非业务路径或缺 meta GUID";
            if (owner != TemplateFileOwnership.None || new[] { "Generated by", "EmberManaged", "全文件框架所有", "<auto-generated", "GeneratedCode", "EmberGenerated" }
                .Any(x => source.Contains(x)) || path.EndsWith(".Binding.cs") || path.EndsWith(".g.cs"))
                error = "生成或受管文件";
            if (t.Contains("#")
                || t.Contains("\\") || source.Contains("\"\"\"") ||
                t.Where((x, i) => x == "using" && i + 2 < t.Length && t[i + 2] == "=").Any())
                error ??= "预处理、别名或不支持的语法";
            string ns = "";
            int depth = 0, nsDepth = 0, start = 0;
            bool imported = false, found = false;
            for (int i = 0; i < t.Length; i++)
            {
                if (t[i] == "using" && Join(i, 5) == "usingEmber.Core;") imported = true;
                if (t[i] == "namespace")
                {
                    int stop = Array.FindIndex(t, i, x => x == "{" || x == ";");
                    if (stop < 0) throw new FormatException("namespace");
                    if (ns != "" || depth != 0) error ??= "多重命名空间";
                    ns = Join(i + 1, stop - i - 1) + ".";
                    nsDepth = t[stop] == "{" ? 1 : 0;
                }
                if (t[i] == "{") depth++;
                if (t[i] == "}") depth--;
                if (t[i] == "{" || t[i] == "}" || t[i] == ";") start = i + 1;
                if (t[i] != "class" || i + 1 >= t.Length || i > 0 && t[i - 1] == ":") continue;
                if (t[i + 1] is "EmberModule" or "EmberModuleAttribute" or "ModulePhase") _shadowed.Add(assembly);
                int end = Array.IndexOf(t, "{", i);
                if (end < 0) continue;
                string name = ns + t[i + 1], key = assembly + "/" + name;
                string issue = depth != nsDepth || t[i + 2] == "<" ? "嵌套或开放泛型" : error;
                if (!_parts.ContainsKey(key)) _parts.Add(key, new());
                _parts[key].Add((path, Join(start, end - start), issue));
                for (int a = start; a < i; a++)
                {
                    if (t[a] != "EmberModule" && t[a] != "EmberModuleAttribute") continue;
                    found = true;
                    var row = new Declaration { Type = name, Assembly = assembly, Path = path, Text = source, Guid = guid,
                        Owner = EmberTemplateOwnership.Describe(owner), Raw = Hash(_files[path]), Reason = issue,
                        Line = source.Take(items[a].start).Count(c => c == '\n') + 1 };
                    if (!Rows.TryAdd(key, row)) { Rows[key].Reason = "重复模块特性"; continue; }
                    int prefix = a >= 4 && Join(a - 4, 4) == "Ember.Core." ? a - 4 : a;
                    if (prefix == 0 || t[prefix - 1] != "[" && t[prefix - 1] != "," || prefix == a && !imported)
                        row.Reason ??= "特性来源不明";
                    int close = Array.IndexOf(t, ")", a);
                    if (t[a + 1] != "(" || close < 0 || close >= i || t[close + 1] != "]" && t[close + 1] != ",")
                    { row.Reason ??= "特性语法不明"; continue; }
                    int split = Array.IndexOf(t, ",", a + 2, close - a - 2);
                    string phase = Join(a + 2, (split < 0 ? close : split) - a - 2);
                    if (phase.StartsWith("Ember.Core.")) phase = phase.Substring(11);
                    var names = new[] { "ModulePhase.Framework", "ModulePhase.Global", "ModulePhase.Main", "ModulePhase.Gameplay" };
                    row.Phase = Array.IndexOf(names, phase);
                    if (row.Phase < 0 && !int.TryParse(phase, out row.Phase)) { row.Reason ??= "Phase 未知"; continue; }
                    row.Enabled = true;
                    row.Offset = items[close].start;
                    if (split >= 0)
                    {
                        if (close != split + 4 || t[split + 1] != "Enabled" || t[split + 2] != "=" ||
                            t[close - 1] != "true" && t[close - 1] != "false")
                        { row.Reason ??= "Enabled 非布尔字面量"; continue; }
                        row.Enabled = t[close - 1] == "true";
                        row.Offset = items[close - 1].start;
                        row.Length = t[close - 1].Length;
                    }
                    row.Known = true;
                }
            }
            if (!found && (t.Where((x, i) => (x == "EmberModule" || x == "EmberModuleAttribute") &&
                    i + 1 < t.Length && t[i + 1] == "(").Any() ||
                _parts.Any(p => p.Value.Any(v => v.path == path && v.header.Contains("IEmberModule")))))
                Issues.Add(path + " · 无法绑定唯一声明");
        }
        #endregion
    }
}

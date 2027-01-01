using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Ember.Core;
using Ember.Core.Editor;
using UnityEditor;
using UnityEngine;

namespace Ember.RuntimeBlueprint
{
    internal sealed class EmberCreationPlan
    {
        #region 内部参数
        [Serializable]
        internal struct Request
        {
            [SerializeField] internal bool Manager, Enabled, Shared;
            [SerializeField] internal string Name, Type, Space, Purpose;
            [SerializeField] internal int Order;
        }

        [Serializable]
        private class Definition
        {
            public string name = "";
            public string[] references = Array.Empty<string>();
        }

        internal readonly string DirectoryPath, Source, DefinitionText, Assembly, Script, Asmdef, Impact;
        private readonly Request _request;
        private readonly string _scope, _digest;
        private int _used;
        private static readonly string[] Phases = { "", "Global", "Main", "Gameplay" };
        private static readonly UTF8Encoding Utf = new(false, true);
        #endregion

        #region 内部方法
        private static void Require(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        private static IEnumerable<string> Inputs(string folder)
        {
            foreach (string path in Directory.EnumerateFileSystemEntries(folder))
            {
                string leaf = Path.GetFileName(path);
                if (leaf.StartsWith(".") || leaf.EndsWith("~")) continue;
                if (Path.GetExtension(path).ToLowerInvariant() == ".meta" &&
                    Path.GetExtension(Path.GetFileNameWithoutExtension(path)).ToLowerInvariant() is not (".asmdef" or ".cs" or ".asmref")) continue;
                var attrs = File.GetAttributes(path);
                Require((attrs & FileAttributes.ReparsePoint) == 0, "拒绝链接 " + path);
                if ((attrs & FileAttributes.Directory) != 0)
                {
                    foreach (string child in Inputs(path)) yield return child;
                }
                else if (Path.GetExtension(path).ToLowerInvariant() is ".cs" or ".asmdef" or ".asmref" or ".rsp" or ".dll" or ".meta")
                    yield return path;
            }
        }

        private static void Vacant(string path)
        {
            Require(Path.GetFullPath("Assets") == Path.GetFullPath(Application.dataPath), "工程根目录不匹配");
            EmberDevelopmentAccess.CheckPath(path);
            string parent = Path.GetDirectoryName(path);
            Require((File.GetAttributes(parent) & FileAttributes.ReadOnly) == 0, "目标只读");
            foreach (string sibling in Directory.EnumerateFileSystemEntries(parent))
            {
                string name = Path.GetFileName(sibling);
                Require(!name.Equals(Path.GetFileName(path), StringComparison.OrdinalIgnoreCase) &&
                    !name.Equals(Path.GetFileName(path) + ".meta", StringComparison.OrdinalIgnoreCase), "目录或 meta 已存在 " + sibling);
            }
            for (string p = parent; !string.IsNullOrEmpty(p); p = Path.GetDirectoryName(p))
                Require(!Directory.EnumerateFiles(p).Any(f => Path.GetExtension(f).ToLowerInvariant() is ".asmdef" or ".asmref"),
                    "目标已有上级程序集 " + p);
        }

        private string Scan(Request r)
        {
            Vacant(DirectoryPath);
            var comparison = StringComparison.OrdinalIgnoreCase;
            string full = r.Space + "." + r.Type;
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Require(!a.GetName().Name.Equals(Assembly, comparison), "程序集已存在");
                if (a.IsDynamic) continue;
                Require(a.GetType(full, false, true) == null && a.GetType(r.Space, false, true) == null, "类型或命名空间冲突");
            }
            if (r.Manager)
                foreach (var type in TypeCache.GetTypesDerivedFrom<IEmberManager>())
                    Require((type.GetCustomAttribute<EmberInitOrderAttribute>()?.Order ?? 1000) != r.Order,
                        "初始化顺序已占用 " + type.FullName);

            var conflict = new Regex(@"\b(class|record|struct|interface|enum|delegate)\s+(@?\w+\s+)?@?(" +
                r.Type + "|" + r.Name + @")\b|\bnamespace\s+(?:@?\w+\s*\.\s*)*@?" + r.Type + @"\b",
                RegexOptions.IgnoreCase);
            var lines = new StringBuilder();
            using var sha = SHA256.Create();
            foreach (string path in Inputs("Assets").Concat(Inputs("Packages")).OrderBy(p => p, StringComparer.Ordinal))
            {
                string ext = Path.GetExtension(path).ToLowerInvariant();
                if (ext == ".dll")
                {
                    Require(!Path.GetFileNameWithoutExtension(path).Equals(Assembly, comparison), "同名 DLL " + path);
                    lines.Append(path).AppendLine(File.GetLastWriteTimeUtc(path).Ticks.ToString());
                    continue;
                }
                byte[] bytes = File.ReadAllBytes(path);
                lines.Append(path).Append('|').AppendLine(BitConverter.ToString(sha.ComputeHash(bytes)));
                if (ext == ".cs")
                {
                    string text = bytes.Length > 1 && (bytes[0] == 255 || bytes[0] == 254)
                        ? File.ReadAllText(path) : Utf.GetString(bytes);
                    if (text.Contains("\\u") || text.Contains("\\U"))
                        text = Regex.Replace(text, @"\\u[0-9a-fA-F]{4}|\\U[0-9a-fA-F]{8}", m =>
                            int.TryParse(m.Value.Substring(2), System.Globalization.NumberStyles.HexNumber, null, out int code)
                            && code >= 0 && code < 128 ? ((char)code).ToString() : m.Value);
                    if (text.IndexOf(r.Type, comparison) >= 0 || text.IndexOf(r.Name, comparison) >= 0)
                    {
                        Require(!conflict.IsMatch(Regex.Replace(text, @"/\*[\s\S]*?\*/|//[^\r\n]*", " ")), "磁盘声明冲突 " + path);
                        if (text.IndexOf(r.Type, comparison) >= 0)
                            Require(!EmberDeclarations.Parse(text, Array.Empty<string>()).Any(d =>
                                d.name.Equals(full, comparison) || d.name.StartsWith(full + ".", comparison)),
                                "类型或命名空间已占用 " + path);
                    }
                }
                if (ext == ".asmdef")
                {
                    var def = JsonUtility.FromJson<Definition>(File.ReadAllText(path));
                    Require(!string.Equals(def.name, Assembly, comparison) &&
                        !(def.references ?? Array.Empty<string>()).Contains(Assembly, StringComparer.OrdinalIgnoreCase),
                        "同名程序集或已有反向引用 " + path);
                }
            }
            return BitConverter.ToString(sha.ComputeHash(Utf.GetBytes(lines.ToString())));
        }

        private EmberCreationPlan(Request r)
        {
            Validate(r);
            CheckRole(r.Manager, EmberDevelopmentAccess.SourceVisible);
            string parent = r.Manager ? "Packages/com.ember" : "Assets/Game/Module";
            DirectoryPath = parent + "/" + r.Name;
            Vacant(DirectoryPath);
            _scope = EmberDevelopmentAccess.Check(true, r.Manager);
            _request = r;
            Assembly = (r.Manager ? "Ember." : "Game.") + r.Name + ".Runtime";
            string prefix = r.Manager ? "Runtime/" : "";
            Script = prefix + r.Type + ".cs";
            Asmdef = prefix + Assembly + ".asmdef";
            DefinitionText = "{\n    \"name\": \"" + Assembly + "\",\n    \"rootNamespace\": \"" + r.Space +
                "\",\n    \"references\": [\"Ember.Core.Runtime\"]\n}\n";
            string attribute = r.Manager ? $"EmberInitOrder({r.Order})" :
                $"EmberModule(ModulePhase.{Phases[r.Order]}, Enabled = {r.Enabled.ToString().ToLowerInvariant()})";
            string contract = r.Manager ? "IEmberManager" : "IEmberModule";
            string[] methods = r.Manager ? new[] { "Init", "Destroy" } : new[] { "OnInit", "OnDestroy", "ResetModuleData" };
            Source = $"using Ember.Core;\n\nnamespace {r.Space}\n{{\n    // {r.Purpose}\n    [{attribute}]\n" +
                $"    public sealed class {r.Type} : EmberSingleton<{r.Type}>, {contract}\n    {{\n" +
                string.Join("\n", methods.Select(m => $"        void {contract}.{m}() {{ }}")) + "\n    }\n}\n";
            Impact = r.Manager ? $"所有模板下次启动由 Collector 通过 Instance 按 {r.Order} 升序初始化，退出逆序销毁。" :
                !r.Enabled ? "编译后仅发现声明。默认关闭，不构造实例。请在项目中心审阅启用。" :
                $"下次启动参与发现，进入 {Phases[r.Order]} 时初始化。请确认对应 InitPhase / DestroyPhase 驱动，向导不修改接线。";
            if (!r.Manager) EmberDevelopmentAccess.ValidateSkeleton(r.Name, Assembly, r.Type, r.Space + "." + r.Type,
                DefinitionText, Source, r.Order, r.Enabled);
            _digest = Scan(r);
        }
        #endregion

        #region 外部方法
        internal static void CheckRole(bool manager, bool source) =>
            Require(!manager || source, "仅真实 embedded 框架源码仓可创建管理器");

        internal static void Validate(Request r)
        {
            foreach (var s in new[] { r.Name, r.Type })
                Require(s != null && Regex.IsMatch(s, @"\A[A-Z][A-Za-z0-9_]{1,63}\z") &&
                    !Regex.IsMatch(s, @"^(CON|PRN|AUX|NUL|COM\d|LPT\d|Editor|Resources|Plugins|StreamingAssets|PackageCache|Generated)$",
                        RegexOptions.IgnoreCase), "请输入大写字母开头的合法标识符（2–64 个字符）");
            Require(r.Space == (r.Manager ? "Ember." : "Game.") + r.Name &&
                r.Type != r.Name && r.Name != "Ember" && r.Name != "Game" && r.Name != "Core",
                "命名空间与职责目录冲突");
            Require(!string.IsNullOrWhiteSpace(r.Purpose) && r.Purpose.Length <= 180 &&
                !r.Purpose.Any(c => char.IsControl(c) || c is '\u2028' or '\u2029'), "请填写单行职责（最多 180 字）");
            Require(r.Manager ? r.Shared && r.Order > 0 && r.Order < 1000 && r.Type == "Ember" + r.Name + "Manager"
                : r.Order is >= 1 and <= 3 && r.Type.EndsWith("Module") &&
                  r.Type is not ("EmberModule" or "IEmberModule"), "请核对类型后缀、公共职责和初始化策略");
        }

        internal static EmberCreationPlan Preview(Request request) => new(request);

        internal void Commit()
        {
            Require(Interlocked.Exchange(ref _used, 1) == 0, "计划已消费，请重新预览");
            var current = Preview(_request);
            Require(current._scope == _scope && current._digest == _digest &&
                current.Source == Source && current.DefinitionText == DefinitionText &&
                current.DirectoryPath == DirectoryPath && current.Script == Script && current.Asmdef == Asmdef,
                "磁盘或身份已变，请重新预览");
            string stage = "Library/EmberCreate-" + Guid.NewGuid().ToString("N");
            EmberDevelopmentAccess.CheckPath(stage);
            Require(!Directory.Exists(stage) && !File.Exists(stage), "暂存冲突");
            var owned = new Dictionary<string, byte[]>();
            try
            {
                Directory.CreateDirectory(Path.Combine(stage, Path.GetDirectoryName(Script)));
                foreach (var pair in new[] { (Asmdef, DefinitionText), (Script, Source) })
                {
                    string path = Path.Combine(stage, pair.Item1);
                    byte[] bytes = Utf.GetBytes(pair.Item1 == Script ? "\uFEFF" + pair.Item2 : pair.Item2);
                    using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    owned.Add(path, bytes);
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                Require(EmberDevelopmentAccess.Check(true, _request.Manager) == _scope, "权限已变化");
                Vacant(DirectoryPath);
                EmberDevelopmentAccess.CheckPath(stage);
                foreach (var file in owned.Keys) EmberDevelopmentAccess.CheckPath(file);
                string inner = Path.Combine(stage, Path.GetDirectoryName(Script));
                Require(owned.All(p => File.ReadAllBytes(p.Key).SequenceEqual(p.Value)) &&
                    Directory.GetFileSystemEntries(inner).Length == 2 &&
                    (!_request.Manager || Directory.GetFileSystemEntries(stage).Length == 1), "暂存内容变化");
                Directory.Move(stage, DirectoryPath);
            }
            catch (Exception ex)
            {
                Recover(stage, owned);
                throw new IOException("未提交，请核对暂存目录 " + stage + " · " + ex.Message);
            }
        }

        internal static void Recover(string stage, Dictionary<string, byte[]> owned)
        {
            Require(Regex.IsMatch(stage, @"\ALibrary/EmberCreate-[a-f0-9]{32}\z"), "暂存路径无效");
            foreach (var p in owned)
            {
                Require(Path.GetFullPath(p.Key).StartsWith(Path.GetFullPath(stage) + Path.DirectorySeparatorChar,
                    StringComparison.Ordinal), "暂存文件越界");
                EmberDevelopmentAccess.CheckPath(p.Key);
                if (File.Exists(p.Key) && File.ReadAllBytes(p.Key).SequenceEqual(p.Value)) File.Delete(p.Key);
            }
            EmberDevelopmentAccess.CheckPath(stage);
            foreach (var folder in new[] { Path.Combine(stage, "Runtime"), stage })
            {
                EmberDevelopmentAccess.CheckPath(folder);
                if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
            }
        }
        #endregion
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Ember.Core.Editor;
using UnityEditor;
using UnityEditor.Compilation;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace Ember.RuntimeBlueprint
{
    internal static class EmberSourceIndex
    {
        #region 内部参数
        internal readonly struct Location
        {
            internal readonly string Path, Guid, Signature, Digest, Scope;
            internal readonly int Line;
            internal Location(string path, string guid, string signature, string digest, string scope, int line)
            {
                Path = path;
                Guid = guid;
                Signature = signature;
                Digest = digest;
                Scope = scope;
                Line = line;
            }
        }

        private static readonly Dictionary<Guid, Dictionary<string,byte[]>> Symbols = new();
        private static readonly Dictionary<Type, Location[]> Index = new();
        static EmberSourceIndex()
        {
            EditorApplication.projectChanged += Clear;
            CompilationPipeline.compilationStarted += _ => Clear();
        }

        private static void Clear()
        {
            Index.Clear();
            Symbols.Clear();
        }
        #endregion

        #region 内部方法
        private static string Physical(string asset)
        {
            if (asset.Split('/').Any(x => x == ".." || x == ".")) throw new IOException("非法源码路径");
            if (asset.StartsWith("Assets/", StringComparison.Ordinal)) return Path.GetFullPath(asset);
            var pkg = PackageInfo.FindForAssetPath(asset);
            if (pkg == null || !asset.StartsWith(pkg.assetPath + "/", StringComparison.Ordinal))
                throw new IOException("包已卸载或无读取权限");
            return Path.Combine(pkg.resolvedPath, asset.Substring(pkg.assetPath.Length + 1));
        }

        private static void Open(EmberNode node, Location selected, Func<bool> valid)
        {
            if (!valid() || !Find(node).Contains(selected) || !valid())
                throw new IOException("代次、权限、签名或源码已变化，请重新定位");
            var script = AssetDatabase.LoadAssetAtPath<MonoScript>(selected.Path);
            if (!script || !AssetDatabase.OpenAsset(script, selected.Line)) throw new IOException("无法打开源码，请检查编辑器关联");
        }
        #endregion

        #region 外部方法
        internal static Location[] Find(EmberNode node)
        {
            string scope = EmberDevelopmentAccess.Check(false);
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorUtility.scriptCompilationFailed)
                throw new InvalidOperationException("编译或导入未完成，请等待有效符号");
            Type type = Resolve(node.Assembly, node.Type);
            var input = CompilationPipeline.GetAssemblies().SingleOrDefault(a => a.name == node.Assembly)
                ?? throw new IOException("DLL 或缺少脚本编译输入");
            if (Index.TryGetValue(type, out var cached) && cached[0].Scope == scope)
            {
                foreach (var hit in cached)
                {
                    string path = Physical(hit.Path);
                    EmberDevelopmentAccess.CheckPath(path);
                    using HashAlgorithm hash = hit.Digest.Length == 59 ? SHA1.Create() : SHA256.Create();
                    if (!input.sourceFiles.Any(f => f.Replace('\\','/') == hit.Path) ||
                        AssetDatabase.GUIDToAssetPath(hit.Guid) != hit.Path ||
                        AssetDatabase.AssetPathToGUID(hit.Path) != hit.Guid ||
                        BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))) != hit.Digest)
                    {
                        Index.Remove(type);
                        throw new IOException("脚本、GUID 或编译输入变化，请重新编译");
                    }
                }
                return cached.ToArray();
            }
            var hits = Locate(input, node, type, scope);
            Index[type] = hits;
            return hits.ToArray();
        }

        internal static Type Resolve(string assembly, string fullName)
        {
            var loaded = AppDomain.CurrentDomain.GetAssemblies().Where(a => !a.IsDynamic &&
                a.GetName().Name == assembly).ToArray();
            if (loaded.Length != 1 || fullName == null || loaded[0].GetType(fullName) is not Type type ||
                type.Assembly != loaded[0]) throw new IOException("类型已卸载或程序集身份不唯一");
            return type;
        }

        private static Location[] Locate(UnityEditor.Compilation.Assembly input, EmberNode node, Type type, string scope)
        {
            Guid id = type.Module.ModuleVersionId;
            if (!Symbols.TryGetValue(id, out var docs))
                Symbols[id] = docs = EmberDeclarations.Documents(input.outputPath);
            var hits = new List<Location>();
            string simple = type.Name.Split('\x60')[0];
            foreach (string file in input.sourceFiles)
            {
                string asset = file.Replace('\\','/');
                string path = Physical(asset);
                EmberDevelopmentAccess.CheckPath(path);
                string text = File.ReadAllText(path);
                if (!text.Contains(simple) && !text.Contains("\\u") && !text.Contains("\\U")) continue;
                if (asset.EndsWith(".g.cs") || asset.EndsWith(".Binding.cs") || asset.Contains("/Generated/") ||
                    text.Contains("<auto-generated")) continue;
                foreach (var declaration in EmberDeclarations.Parse(text, input.defines).Where(d => d.name == node.Type))
                {
                    var script = AssetDatabase.LoadAssetAtPath<MonoScript>(asset);
                    string guid = AssetDatabase.AssetPathToGUID(asset);
                    if (!script || string.IsNullOrEmpty(guid) || AssetDatabase.GUIDToAssetPath(guid) != asset)
                        throw new IOException("脚本或 GUID 不匹配 " + asset);
                    Type primary = script.GetClass();
                    if (primary != null && primary.FullName == node.Type && primary != type)
                        throw new IOException("MonoScript 程序集冲突");
                    if (!docs.TryGetValue(asset, out var expected) &&
                        !docs.TryGetValue(path.Replace('\\','/'), out expected))
                        throw new IOException("符号缺少文档 " + asset);
                    using HashAlgorithm hash = expected.Length == 20 ? SHA1.Create() : SHA256.Create();
                    if (!hash.ComputeHash(File.ReadAllBytes(path)).SequenceEqual(expected))
                        throw new IOException("源码与编译符号不符 " + asset);
                    int line = text.Take(declaration.offset).Count(c => c == '\n') + 1;
                    hits.Add(new Location(asset, guid, declaration.signature, BitConverter.ToString(expected), scope, line));
                }
            }
            if (hits.Count == 0) throw new IOException("没有可信声明，可能仅有生成代码或源码已缺失");
            return hits.ToArray();
        }

        // 两个追踪回调都显式转入 Record。不把页面逻辑误作事件处理函数。
        internal static Location TraceRecord()
        {
            var type = typeof(EmberSession);
            var method = type.GetMethod("Record", System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly);
            if (method == null || !method.GetParameters().Select(p => p.ParameterType).SequenceEqual(
                new[] { typeof(EmberTraceStore), typeof(string), typeof(string), typeof(long) }))
                throw new IOException("记录方法签名已变化");
            var input = CompilationPipeline.GetAssemblies().Single(a => a.name == type.Assembly.GetName().Name);
            var locations = new List<Location>();
            foreach (var hit in Find(new EmberNode(0, 0, type)))
            {
                string text = File.ReadAllText(Physical(hit.Path));
                foreach (var d in EmberDeclarations.Parse(text, input.defines, true))
                    if (d.name == type.FullName + "+" + method.Name)
                        locations.Add(new Location(hit.Path, hit.Guid, d.signature, hit.Digest, hit.Scope,
                            text.Take(d.offset).Count(c => c == '\n') + 1));
            }
            if (locations.Count != 1) throw new IOException("记录方法缺失或存在歧义");
            return locations[0];
        }

        internal static void Show(EmberNode node, Func<bool> valid, Action<string> report, bool trace)
        {
            void Run(Action action)
            {
                try
                {
                    if (!valid()) throw new InvalidOperationException("节点已失效，请重新选择");
                    action();
                }
                catch (Exception ex) { report(ex.GetBaseException().Message); }
            }
            var menu = new GenericMenu();
            if (trace)
                menu.AddItem(new UnityEngine.GUIContent("事件记录点 · EmberSession.Record"), false, () => Run(() =>
                {
                    var hit = TraceRecord();
                    if (!valid() || !AssetDatabase.OpenAsset(AssetDatabase.LoadAssetAtPath<MonoScript>(hit.Path), hit.Line))
                        throw new IOException("追踪代次或记录点失效");
                }));
            menu.AddItem(new UnityEngine.GUIContent("定位源码 · 类型定义  " + node.Type), false, () => Run(() =>
            {
                var hits = Find(node);
                if (hits.Length == 1) Open(node, hits[0], valid);
                else
                {
                    var choices = new GenericMenu();
                    foreach (var hit in hits)
                        choices.AddItem(new UnityEngine.GUIContent(hit.Path.Replace('/','／') + ":" + hit.Line +
                            "    " + hit.Signature.Replace('/','／')), false, () => Run(() => Open(node, hit, valid)));
                    choices.ShowAsContext();
                }
            }));
            menu.ShowAsContext();
        }
        #endregion
    }
}

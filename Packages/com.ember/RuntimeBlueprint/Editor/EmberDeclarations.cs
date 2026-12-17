using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;

namespace Ember.RuntimeBlueprint
{
    /// <summary>按需使用 Editor 自带的 Mono Roslyn，不向项目安装编译器或引入运行时依赖。</summary>
    internal static class EmberDeclarations
    {
        #region 内部参数
        private static readonly string Root = Path.Combine(EditorApplication.applicationContentsPath,
            "Tools/BuildPipeline/Unity.Analyzers.Common");
        private static readonly Lazy<Assembly> Compiler = new(() => Load("Microsoft.CodeAnalysis.CSharp"));
        #endregion

        #region 内部方法
        private static Assembly Load(string name) => Assembly.LoadFrom(Path.Combine(Root, name + ".dll"));
        private static object Get(object value, string key) => value.GetType().GetProperty(key)?.GetValue(value);
        private static object Call(object value, string name, params object[] args)
        {
            var method = (value as Type ?? value.GetType()).GetMethods().First(m =>
                m.Name == name && m.IsStatic == (value is Type) && m.GetParameters().Length >= args.Length &&
                m.GetParameters().Take(args.Length).Select((p,i) => p.ParameterType.IsInstanceOfType(args[i])).All(x => x) &&
                m.GetParameters().Skip(args.Length).All(p => p.IsOptional));
            return method.Invoke(value is Type ? null : value,
                args.Concat(Enumerable.Repeat(Type.Missing, method.GetParameters().Length - args.Length)).ToArray());
        }

        private static IEnumerable<(string name, int offset, string signature)> Walk(object root, string prefix, bool methods)
        {
            if (Get(root, "Members") is not IEnumerable members) yield break;
            foreach (object member in members)
            {
                if (member.GetType().Name is "NamespaceDeclarationSyntax" or "FileScopedNamespaceDeclarationSyntax")
                {
                    foreach (var child in Walk(member, prefix + Get(member,"Name") + ".", methods)) yield return child;
                    continue;
                }
                if (Get(member,"Identifier") is not object token) continue;
                if (methods && member.GetType().Name == "MethodDeclarationSyntax")
                {
                    string method = prefix + Get(token, "ValueText");
                    yield return (method, (int)Get(token, "SpanStart"), method + Get(member, "ParameterList"));
                    continue;
                }
                if (Get(member, "Keyword") == null) continue;
                string name = prefix + Get(token, "ValueText");
                if (Get(member, "Arity") is int arity && arity > 0) name += "\x60" + arity;
                yield return (name, (int)Get(token, "SpanStart"), Get(member,"Modifiers") + " " +
                    Get(member,"Keyword") + " " + name + " " + Get(member, "BaseList"));
                foreach (var child in Walk(member, name + "+", methods)) yield return child;
            }
        }
        #endregion

        #region 外部方法
        internal static IEnumerable<(string name, int offset, string signature)> Parse(string text, string[] defines, bool methods = false)
        {
            var cs = Compiler.Value;
            var options = cs.GetType("Microsoft.CodeAnalysis.CSharp.CSharpParseOptions")
                .GetProperty("Default").GetValue(null);
            options = Call(options, "WithPreprocessorSymbols", (object)defines);
            object unit = Call(cs.GetType("Microsoft.CodeAnalysis.CSharp.SyntaxFactory"), "ParseCompilationUnit", text, 0, options);
            if ((bool)Get(unit, "ContainsDiagnostics") && ((IEnumerable)Call(unit,"GetDiagnostics")).Cast<object>()
                .Any(d => Get(d, "Severity").ToString() == "Error"))
                throw new InvalidDataException("当前语法无法可靠解析，请检查编译与 Editor 解析器版本");
            return Walk(unit, "", methods);
        }

        // 使用可移植 PDB 的文档摘要，拒绝仅靠路径或时间戳推断符号。
        internal static Dictionary<string, byte[]> Documents(string dll)
        {
            var result = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            var metadata = Load("System.Reflection.Metadata");
            using var stream = File.OpenRead(Path.ChangeExtension(dll, ".pdb"));
            using var provider = (IDisposable)Call(metadata.GetType("System.Reflection.Metadata.MetadataReaderProvider"),
                "FromPortablePdbStream", stream);
            var reader = Call(provider, "GetMetadataReader");
            foreach (object handle in (IEnumerable)Get(reader, "Documents"))
            {
                var doc = Call(reader, "GetDocument", handle);
                string path = (string)Call(reader, "GetString", Get(doc, "Name"));
                path = path.Replace('\\','/');
                if (path.StartsWith("./", StringComparison.Ordinal)) path = path.Substring(2);
                result.Add(path, (byte[])Call(reader, "GetBlobBytes", Get(doc,"Hash")));
            }
            return result;
        }
        #endregion
    }
}

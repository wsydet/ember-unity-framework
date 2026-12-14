// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
// Package: com.ember

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

namespace Ember.Basic.Editor
{
    /// <summary>
    /// 编辑器工具归属校验器 —— 编译完成后扫描菜单注册，检查菜单根是否符合
    /// 包内《编辑器工具归属与临时工具规范》（Documentation~/maintenance/tool-placement.md）。
    ///
    /// 判定：
    /// - 模板工具顶栏使用正式显示名，其他归属根允许 Ember 或当前项目名。
    /// - 系统菜单（GameObject/Assets/Component/Window/File/Edit/Help）下一层必须是归属根；
    ///   `Assets/Create/...` 与 `CONTEXT/组件类型/...` 的归属层顺延到第三段。
    /// - `Tools/`、`Burner/`、裸 `Window/`、无归属层的 `CONTEXT/` 等给出 warning。
    ///
    /// 扫描 <c>[MenuItem(...)]</c> 与 <c>EmberConditionalMenu.Register(...)</c> 的路径参数：
    /// 字符串字面量直接判定；同名文件内 <c>const string</c> 会代入判定；其余表达式（跨文件常量、
    /// 拼接、nameof 等）无法静态解析，编译后汇总一条提示要求人工核对，避免静默漏检。
    /// 排除 <see cref="EmberExcludedFolders"/> 中的目录，以及模板 ParentSnapshot~、AISkills~ 等非维护源。
    /// </summary>
    [InitializeOnLoad]
    public static class EmberMenuPlacementValidator
    {
        #region 内部参数

        private const string TAG = LogTags.EmberBasic + "." + nameof(EmberMenuPlacementValidator);

        /// <summary>编译后自动校验开关；关闭后仅保留手动菜单入口。</summary>
        private const string AUTO_KEY = "Ember.MenuPlacement.ValidateOnCompile";

        private const string OWNER_ROOT = "Ember";

        private static readonly Regex MenuItemArgPattern = new(
            @"\[MenuItem\(\s*(""(?:[^""\\]|\\.)*""|[A-Za-z_][A-Za-z0-9_.]*)",
            RegexOptions.Compiled);

        private static readonly Regex ConditionalMenuArgPattern = new(
            @"EmberConditionalMenu\.Register\(\s*(""(?:[^""\\]|\\.)*""|[A-Za-z_][A-Za-z0-9_.]*)",
            RegexOptions.Compiled);

        private static readonly Regex ConstStringPattern = new(
            @"\bconst\s+string\s+([A-Za-z_][A-Za-z0-9_]*)\s*=\s*""([^""]*)""",
            RegexOptions.Compiled);

        private static readonly Regex IdentifierPattern = new(
            @"^[A-Za-z_][A-Za-z0-9_]*$",
            RegexOptions.Compiled);

        private static readonly string[] SystemRoots =
        {
            "GameObject", "Assets", "Component", "Window", "File", "Edit", "Help", "CONTEXT"
        };

        private static readonly string[] SkippedPathParts =
        {
            "/ParentSnapshot~/", "/AISkills~/", "/Documentation~/", "/Dependencies~/", "/Roslyn~/", "/obj/", "/Library/",
            "/Tests/", "/Tests.Editor/", "/PlayModeTests/"
        };

        private struct Violation
        {
            public string Path;
            public string File;
            public int Line;
            public string Reason;
        }

        #endregion

        // --------------------------------------------------------

        #region 内部方法

        static EmberMenuPlacementValidator()
        {
            CompilationPipeline.compilationFinished += OnCompilationFinished;
        }

        private static void OnCompilationFinished(object obj)
        {
            if (!EditorPrefs.GetBool(AUTO_KEY, true)) return;
            ValidateAll(interactive: false);
        }

        private static string ProjectRoot
        {
            get
            {
                string name = Application.productName;
                return string.IsNullOrWhiteSpace(name) ? null : name.Trim();
            }
        }

        private static bool IsOwner(string segment)
        {
            if (string.IsNullOrEmpty(segment)) return false;
            if (string.Equals(segment, OWNER_ROOT, StringComparison.Ordinal)) return true;
            string project = ProjectRoot;
            return project != null && string.Equals(segment, project, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsSystemRoot(string segment)
        {
            foreach (var root in SystemRoots)
            {
                if (string.Equals(segment, root, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        private static bool IsSkippedPath(string path)
        {
            foreach (var part in SkippedPathParts)
            {
                if (path.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        /// <summary>返回不合规原因；合规返回 null。</summary>
        private static string DescribeViolation(string menuPath)
        {
            if (string.IsNullOrWhiteSpace(menuPath)) return "菜单路径为空";

            var segments = menuPath.Split('/');
            string root = segments[0];

            if (IsOwner(root)) return null;
            if (!IsSystemRoot(root))
                return "根 \"" + root + "\" 不是归属根，应为 " + OWNER_ROOT + " 或当前项目名";

            // Unity 保留的第二层：Assets/Create 与 CONTEXT/组件类型，归属层顺延到第三段。
            if (string.Equals(root, "CONTEXT", StringComparison.Ordinal)
                || (string.Equals(root, "Assets", StringComparison.Ordinal)
                    && segments.Length > 1 && string.Equals(segments[1], "Create", StringComparison.Ordinal)))
            {
                if (segments.Length < 3)
                    return root + " 菜单缺少归属层，第三段应为 " + OWNER_ROOT + " 或当前项目名";
                return IsOwner(segments[2]) ? null
                    : root + "/" + segments[1] + " 之后应为 " + OWNER_ROOT + " 或当前项目名归属层";
            }

            if (segments.Length < 2) return "系统菜单不能直接挂工具，下一层应为归属根";
            return IsOwner(segments[1]) ? null
                : "系统菜单 " + root + " 的下一层应为 " + OWNER_ROOT + " 或当前项目名";
        }

        private static void ValidateAll(bool interactive)
        {
            var violations = new List<Violation>();
            var unresolved = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);

            foreach (var path in EnumerateScripts())
            {
                string[] lines;
                try { lines = File.ReadAllLines(path); }
                catch { continue; }

                var consts = ReadConstants(lines);

                for (int i = 0; i < lines.Length; i++)
                {
                    string trimmed = lines[i].TrimStart();
                    if (trimmed.StartsWith("//")) continue;

                    foreach (Match match in MenuItemArgPattern.Matches(lines[i]))
                        HandleArgument(path, i + 1, match.Groups[1].Value, consts, violations, unresolved, seen);
                    foreach (Match match in ConditionalMenuArgPattern.Matches(lines[i]))
                        HandleArgument(path, i + 1, match.Groups[1].Value, consts, violations, unresolved, seen);
                }
            }

            foreach (var violation in violations)
            {
                EmberDebug.LogWarning(TAG,
                    "菜单归属不合规：" + violation.Reason + "\n<b>" + violation.Path + "</b>\n"
                    + violation.File + ":" + violation.Line);
            }

            if (violations.Count > 0)
                EmberDebug.LogWarning(TAG, "菜单归属校验发现 " + violations.Count + " 处不合规。");

            if (unresolved.Count > 0) ReportUnresolved(unresolved);
            if (violations.Count > 0) return;

            if (!interactive) return;
            EditorUtility.DisplayDialog(
                EditorToolUtility.L10n(EmberEditorWindow.GlobalLang, "Menu Placement Validator", "菜单归属校验"),
                EditorToolUtility.L10n(EmberEditorWindow.GlobalLang,
                    "All menu roots follow the placement rules.\n\nAllowed roots:\n  • Ember\n  • " + (ProjectRoot ?? "<project name>")
                    + "\n  • <system menu>/Ember or <project name>\n  • Assets/Create/... and CONTEXT/<type>/..."
                    + (unresolved.Count > 0 ? "\n\n" + unresolved.Count + " path(s) could not be resolved statically; see Console." : ""),
                    "所有菜单根均符合归属规范。\n\n允许的根：\n  • Ember\n  • " + (ProjectRoot ?? "<项目名>")
                    + "\n  • <系统菜单>/Ember 或项目名\n  • Assets/Create/... 与 CONTEXT/<组件类型>/..."
                    + (unresolved.Count > 0 ? "\n\n有 " + unresolved.Count + " 处路径无法静态解析，详见 Console。" : "")),
                "OK");
            EmberDebug.LogSuccess(TAG, "菜单归属校验通过，0 处不合规。");
        }

        /// <summary>
        /// 解析本文件内的 <c>const string</c>；同名常量若取值不一致则视为无法判定，避免误报。
        /// </summary>
        private static Dictionary<string, string> ReadConstants(string[] lines)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            var ambiguous = new HashSet<string>(StringComparer.Ordinal);

            foreach (var line in lines)
            {
                string trimmed = line.TrimStart();
                if (trimmed.StartsWith("//")) continue;

                foreach (Match match in ConstStringPattern.Matches(line))
                {
                    string name = match.Groups[1].Value;
                    string value = match.Groups[2].Value;
                    if (map.TryGetValue(name, out var existing))
                    {
                        if (!string.Equals(existing, value, StringComparison.Ordinal)) ambiguous.Add(name);
                    }
                    else
                    {
                        map[name] = value;
                    }
                }
            }

            foreach (var name in ambiguous) map.Remove(name);
            return map;
        }

        private static bool TryResolve(string argument, Dictionary<string, string> consts, out string menuPath)
        {
            menuPath = null;
            if (argument.Length >= 2 && argument[0] == '"' && argument[argument.Length - 1] == '"')
            {
                menuPath = argument.Substring(1, argument.Length - 2);
                return true;
            }
            if (!IdentifierPattern.IsMatch(argument)) return false;
            return consts.TryGetValue(argument, out menuPath);
        }

        private static void HandleArgument(string file, int line, string argument, Dictionary<string, string> consts,
            List<Violation> violations, List<string> unresolved, HashSet<string> seen)
        {
            string arg = argument.Trim();
            if (arg.Length == 0 || !TryResolve(arg, consts, out var menuPath))
            {
                unresolved.Add(file + ":" + line + "  " + arg);
                return;
            }
            Collect(file, line, menuPath, violations, seen);
        }

        private static void ReportUnresolved(List<string> unresolved)
        {
            const int MAX_SHOWN = 10;
            int shown = Math.Min(MAX_SHOWN, unresolved.Count);
            string sample = string.Join("\n", unresolved.GetRange(0, shown));
            EmberDebug.LogWarning(TAG,
                "菜单归属校验：" + unresolved.Count + " 处菜单路径无法静态解析（不是字面量或同文件 const），请人工核对：\n"
                + sample + (unresolved.Count > shown ? "\n…" : ""));
        }

        private static void Collect(string file, int line, string menuPath, List<Violation> violations, HashSet<string> seen)
        {
            if (!menuPath.StartsWith("Ember/", StringComparison.Ordinal) &&
                file.Replace('\\', '/').StartsWith("Assets/Game/", StringComparison.Ordinal))
            {
                // Basic 不引用上层 Core。模板根只适用于业务顶栏，不放宽系统菜单。
                var adapter = Type.GetType("Ember.Core.Editor.EmberConditionalMenu, Ember.Core.Editor");
                string root = adapter?.GetProperty("ActiveTemplateRoot")?.GetValue(null) as string;
                if (!string.IsNullOrEmpty(root) && !IsSystemRoot(root) &&
                    menuPath.StartsWith(root + "/", StringComparison.Ordinal)) return;
            }
            string reason = DescribeViolation(menuPath);
            if (reason == null) return;
            string key = menuPath + "|" + file + "|" + line;
            if (!seen.Add(key)) return;
            violations.Add(new Violation { Path = menuPath, File = file, Line = line, Reason = reason });
        }

        private static List<string> EnumerateScripts()
        {
            var scripts = new List<string>();
            foreach (var guid in AssetDatabase.FindAssets("t:MonoScript"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrEmpty(path) || !path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)) continue;
                if (!path.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) && !IsFrameworkPath(path)) continue;
                if (IsSkippedPath(path) || EmberExcludedFolders.IsExcluded(path)) continue;
                if (!File.Exists(path)) continue;
                scripts.Add(path);
            }
            return scripts;
        }

        private static bool IsFrameworkPath(string path)
        {
            foreach (var root in EmberExcludedFolders.FrameworkPackageRoots)
            {
                if (path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        #endregion

        // --------------------------------------------------------

        #region 外部方法

        /// <summary>手动校验当前工程的菜单归属。</summary>
        [MenuItem("Ember/调试与诊断/校验菜单归属", false, 81)]
        public static void ManualValidate()
        {
            ValidateAll(interactive: true);
        }

        /// <summary>开关编译后的自动校验；关闭后手动入口仍可用。</summary>
        [MenuItem("Ember/调试与诊断/菜单归属自动校验开关", false, 81)]
        public static void ToggleAutoValidate()
        {
            bool next = !EditorPrefs.GetBool(AUTO_KEY, true);
            EditorPrefs.SetBool(AUTO_KEY, next);
            EmberDebug.LogState(TAG, next
                ? "编译后自动校验菜单归属：已开启。"
                : "编译后自动校验菜单归属：已关闭；仍可从 Ember/调试与诊断/校验菜单归属 手动运行。");
        }

        #endregion
    }
}
#endif

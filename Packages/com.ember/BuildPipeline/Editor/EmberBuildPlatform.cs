using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;

namespace Ember.BuildPipeline.Editor
{
    internal static class EmberBuildPlatform
    {
        internal const BuildOptions DEBUG_FLAGS = BuildOptions.Development | BuildOptions.AllowDebugging | BuildOptions.ConnectWithProfiler | BuildOptions.EnableDeepProfilingSupport | BuildOptions.WaitForPlayerConnection;

        internal static BuildOptions Options(EmberBuildSelection selection)
        {
            if (!Enum.IsDefined(typeof(EmberBuildType), selection.buildType)) throw new FormatException("未知 Build Type。");
            if (selection.buildType == EmberBuildType.Release && (selection.scriptDebugging || selection.profiler || selection.deepProfiling))
                throw new FormatException("Release 禁止脚本调试、Profiler 与 Deep Profiling。");
            if (selection.deepProfiling && !selection.profiler) throw new FormatException("Deep Profiling 需要 Profiler。");
            var options = selection.buildType == EmberBuildType.Dev ? BuildOptions.Development | BuildOptions.CompressWithLz4 : BuildOptions.CompressWithLz4HC;
            if (selection.scriptDebugging) options |= BuildOptions.AllowDebugging;
            if (selection.profiler) options |= BuildOptions.ConnectWithProfiler;
            if (selection.deepProfiling) options |= BuildOptions.EnableDeepProfilingSupport;
            return options;
        }

        internal static void ValidateActual(EmberBuildRequest request, BuildPlayerOptions actual)
        {
            RejectReservedDefines(string.Join(";", actual.extraScriptingDefines ?? Array.Empty<string>()));
            const BuildOptions allowedExtra = BuildOptions.DetailedBuildReport;
            if ((actual.options & ~allowedExtra) != request.options || actual.target != request.target || actual.subtarget != request.subtarget ||
                actual.locationPathName != request.playerPath || actual.scenes == null || !actual.scenes.SequenceEqual(request.scenes))
                throw new BuildFailedException("实际 Unity BuildPlayerOptions 与冻结请求不一致，拒绝矛盾开发位/Profile/场景/输出。");
        }

        internal static string OutputRoot(string input)
        {
            string root = Path.GetFullPath(Path.IsPathRooted(input) ? input : Path.Combine(EmberBuildStateStore.ProjectRoot, input)).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string project = EmberBuildStateStore.ProjectRoot.TrimEnd(Path.DirectorySeparatorChar);
            if (Within(project, root)) throw new IOException("输出根不可为项目根或项目的父目录。");
            foreach (string name in new[] { "Assets", "Packages", "ProjectSettings", "Library", "Temp", ".git" })
                if (Within(root, Path.Combine(project, name))) throw new IOException("输出根位于受保护目录：" + name);
            for (var current = new DirectoryInfo(root); current != null; current = current.Parent)
                if (current.Exists && (current.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("输出路径不得经过符号链接/junction：" + current.FullName);
            return root;
        }

        internal static bool Within(string path, string parent) => string.Equals(path, parent, StringComparison.OrdinalIgnoreCase) || path.StartsWith(parent.TrimEnd('\\', '/') + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

        internal static void ValidateAndroid(int buildNo, bool splitApks)
        {
            if (buildNo <= 0 || buildNo > EmberBuildStateStore.MAX_BUILD_NO || (splitApks && buildNo >= 100000))
                throw new FormatException("Android BuildNo 超出 versionCode/分架构限制。");
        }

        internal static void RejectReservedDefines(string defines)
        {
            foreach (string symbol in (defines ?? "").Split(new[] { ';', ',', ' ', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
                if (symbol == "UNITY_EDITOR" || symbol == "DEVELOPMENT_BUILD" || symbol.StartsWith("UNITY_", StringComparison.Ordinal))
                    throw new FormatException("不得手工声明 Unity 保留符号：" + symbol);
        }
    }
}

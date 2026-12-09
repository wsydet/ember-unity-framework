// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
// This file is part of Ember Unity Packages. Package: com.ember
#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEngine;

namespace Ember.Basic.Editor
{
    /// <summary>只对明确自有的项目脚本和工程内 Embedded 框架源码自动补齐 UTF-8 BOM。</summary>
    public class ScriptEncodingPostprocessor : AssetPostprocessor
    {
        #region 内部方法

        private static void OnPostprocessAllAssets(string[] importedAssets, string[] deletedAssets,
            string[] movedAssets, string[] movedFromAssetPaths)
        {
            string projectRoot = Path.GetDirectoryName(Application.dataPath);
            foreach (string path in importedAssets)
            {
                try
                {
                    string embeddedRoot = null;
                    if (path != null && path.StartsWith("Packages/com.ember/", StringComparison.Ordinal))
                    {
                        var package = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(path);
                        if (package != null && package.name == "com.ember" && package.source == PackageSource.Embedded)
                            embeddedRoot = package.resolvedPath;
                    }
                    if (!TryResolveOwnedScript(path, projectRoot, embeddedRoot, out string fullPath)) continue;
                    if (!FileEncodingUtility.HasBOM(fullPath))
                    {
                        FileEncodingUtility.ConvertToUTF8BOM(fullPath);
                        AssetDatabase.ImportAsset(path);
                    }
                }
                catch
                {
                    // 导入不应因编码检查失败中断；未知归属和不可读路径保持原字节。
                }
            }
        }

        #endregion
        // --------------------------------------------------------
        #region 外部方法

        /// <summary>embeddedRoot 只接受调用方通过真实 UPM Embedded 身份核对后的 resolvedPath。</summary>
        internal static bool TryResolveOwnedScript(string assetPath, string projectRoot, string embeddedRoot,
            out string fullPath)
        {
            fullPath = null;
            if (string.IsNullOrEmpty(assetPath) || string.IsNullOrEmpty(projectRoot)
                || !assetPath.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
                || Path.IsPathRooted(assetPath) || assetPath.IndexOf('\\') >= 0) return false;
            string[] segments = assetPath.Split('/');
            foreach (string segment in segments)
                if (string.IsNullOrEmpty(segment) || segment == "." || segment == ".."
                    || segment.StartsWith(".", StringComparison.Ordinal) || segment.EndsWith("~", StringComparison.Ordinal)
                    || segment.IndexOf(':') >= 0 || segment != segment.Trim()
                    || segment.EndsWith(".", StringComparison.Ordinal)) return false;

            bool ownedAssets = assetPath.StartsWith("Assets/Game/", StringComparison.Ordinal)
                || assetPath.StartsWith("Assets/GameResource/", StringComparison.Ordinal)
                || assetPath.StartsWith("Assets/Ember/Editor/", StringComparison.Ordinal)
                || assetPath.StartsWith("Assets/Editor/", StringComparison.Ordinal);
            string root = Path.GetFullPath(projectRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string frameworkRoot = Path.Combine(root, "Packages", "com.ember");
            bool ownedPackage = assetPath.StartsWith("Packages/com.ember/", StringComparison.Ordinal)
                && !string.IsNullOrEmpty(embeddedRoot)
                && string.Equals(Path.GetFullPath(embeddedRoot).TrimEnd(Path.DirectorySeparatorChar,
                    Path.AltDirectorySeparatorChar), frameworkRoot,
                    Application.platform == RuntimePlatform.WindowsEditor ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
            if (!ownedAssets && !ownedPackage) return false;

            string candidate = Path.GetFullPath(Path.Combine(root, assetPath));
            if (!File.Exists(candidate)) return false;
            // 拒绝文件/任一祖先的符号链接或 junction，不能通过自有逻辑路径写到外部目录。
            string current = candidate;
            while (!string.IsNullOrEmpty(current))
            {
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) return false;
                current = Path.GetDirectoryName(current);
            }
            fullPath = candidate;
            return true;
        }

        #endregion
    }
}
#endif

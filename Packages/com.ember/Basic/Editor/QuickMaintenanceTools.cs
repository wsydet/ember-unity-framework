// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
// Package: com.ember

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Ember.Basic.Editor
{
    /// <summary>
    /// 快捷维护工具 —— 独立菜单项，不需要打开窗口。
    /// </summary>
    public static class QuickMaintenanceTools
    {
        private const string TAG = LogTags.EmberBasic + "." + nameof(QuickMaintenanceTools);

        #region 外部方法

        [MenuItem("Ember/工程维护/清空本地缓存 (PlayerPrefs + PersistentData)", false, 82)]
        public static void ClearLocalCache()
        {
            var lang = EmberEditorWindow.GlobalLang;
            if (!EditorUtility.DisplayDialog(
                EditorToolUtility.L10n(lang, "Confirm Cleanup", "确认清理"),
                EditorToolUtility.L10n(lang,
                    "This will delete all PlayerPrefs records and files under persistentDataPath.\nThis action cannot be undone!",
                    "将删除所有 PlayerPrefs 记录和 persistentDataPath 下的文件（存档等）。\n此操作不可撤销！"),
                EditorToolUtility.L10n(lang, "Confirm", "确认清理"),
                EditorToolUtility.L10n(lang, "Cancel", "取消")))
                return;

            PlayerPrefs.DeleteAll();
            string path = Application.persistentDataPath;
            if (Directory.Exists(path))
            {
                Directory.Delete(path, true);
                Directory.CreateDirectory(path);
            }
            EditorUtility.DisplayDialog(
                EditorToolUtility.L10n(lang, "Done", "完成"),
                EditorToolUtility.L10n(lang, "Local cache cleared.", "本地缓存已清空。"),
                "OK");
        }

        [MenuItem("Ember/工程维护/删除项目空文件夹", false, 82)]
        public static void RemoveEmptyFolders()
        {
            var lang = EmberEditorWindow.GlobalLang;
            if (!EditorUtility.DisplayDialog(
                EditorToolUtility.L10n(lang, "Confirm", "确认操作"),
                EditorToolUtility.L10n(lang,
                    "Scan the Assets directory and delete all empty sub-folders (including .meta).\nThis action cannot be undone!",
                    "将扫描 Assets 目录，删除所有空的子文件夹（含 .meta）。\n此操作不可撤销！"),
                EditorToolUtility.L10n(lang, "Delete", "确认删除"),
                EditorToolUtility.L10n(lang, "Cancel", "取消")))
                return;

            int count = 0;
            var rawDirs = Directory.GetDirectories(Application.dataPath, "*", SearchOption.AllDirectories);
            int excludedDirCount = 0;
            var dirs = new List<string>(rawDirs.Length);
            foreach (string d in rawDirs)
            {
                if (EmberExcludedFolders.IsExcluded(d))
                {
                    excludedDirCount++;
                    continue;
                }
                dirs.Add(d);
            }

            // 额外扫描框架自身的包目录
            int packageDirCount = 0;
            try
            {
                string projectRoot = Path.GetDirectoryName(Application.dataPath);
                if (!string.IsNullOrEmpty(projectRoot))
                {
                    foreach (string pkgRoot in EmberExcludedFolders.FrameworkPackageRoots)
                    {
                        string pkgFullPath = Path.GetFullPath(Path.Combine(projectRoot, pkgRoot));
                        if (!Directory.Exists(pkgFullPath)) continue;
                        var pkgDirs = Directory.GetDirectories(pkgFullPath, "*", SearchOption.AllDirectories);
                        dirs.AddRange(pkgDirs);
                        packageDirCount += pkgDirs.Length;
                    }
                }
            }
            catch (Exception ex)
            {
                EmberDebug.LogWarning(TAG, $"Failed to scan package directories: {ex.Message}");
            }

            if (excludedDirCount > 0 || packageDirCount > 0)
            {
                EmberDebug.Log(TAG, EditorToolUtility.L10n(lang,
                    $"Skipped {excludedDirCount} folder(s) in excluded directories. Added {packageDirCount} folder(s) from Ember packages.",
                    $"已跳过排除目录中的 {excludedDirCount} 个文件夹。已添加 Ember 包中的 {packageDirCount} 个文件夹。"));
            }

            for (int i = dirs.Count - 1; i >= 0; i--)
            {
                if (Directory.GetFiles(dirs[i]).Length == 0 && Directory.GetDirectories(dirs[i]).Length == 0)
                {
                    string meta = dirs[i] + ".meta";
                    Directory.Delete(dirs[i], true);
                    if (File.Exists(meta)) File.Delete(meta);
                    count++;
                }
            }
            AssetDatabase.Refresh();
            EditorUtility.DisplayDialog(
                EditorToolUtility.L10n(lang, "Done", "完成"),
                EditorToolUtility.L10n(lang, $"Deleted {count} empty folders.", $"已删除 {count} 个空文件夹。"),
                "OK");
        }

        #endregion
    }
}
#endif

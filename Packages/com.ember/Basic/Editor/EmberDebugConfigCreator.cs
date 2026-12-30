using UnityEditor;
using UnityEngine;

namespace Ember.Basic.Editor
{
    /// <summary>
    /// Unity 启动时自动检测并创建 EmberDebugConfig.asset（如果不存在）。
    /// </summary>
    [InitializeOnLoad]
    public class EmberDebugConfigCreator
    {
        private const string TAG = LogTags.CoreEditor;
        private const string Path = "Assets/Resources/EmberDebugConfig.asset";
        static EmberDebugConfigCreator()
        {
            EditorApplication.delayCall += EnsureConfigExists;
            // 预定义标签无需创建缓存条目，也要应用编辑器的过滤与符号设置。
            EditorApplication.delayCall += () =>
            {
                if (!EmptySource()) EmberDebug.LoadConfig();
            };
        }

        // 由回调实际执行时的源码工程身份决定。Basic 不反向依赖 Core.Editor。
        internal static bool EmptySource()
        {
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(EmberDebugConfigCreator).Assembly);
            return SuppressDefaults(package?.source == UnityEditor.PackageManager.PackageSource.Embedded,
                System.IO.File.Exists(".agents/skills/catalog.json") && System.IO.File.Exists("scripts/upm-bump-version.ps1")
                && (System.IO.Directory.Exists(".git") || System.IO.File.Exists(".git")),
                System.IO.File.Exists("Assets/Editor/EmberEditingTemplate.json"));
        }

        internal static bool SuppressDefaults(bool embedded, bool frameworkSource, bool editing) =>
            embedded && frameworkSource && !editing;

        private static void EnsureConfigExists()
        {
            if (EmptySource()) return;
            // 已存在则跳过
            if (AssetDatabase.LoadAssetAtPath<EmberDebugConfigSO>(Path) != null)
                return;

            // 确保 Resources 目录存在
            var dir = System.IO.Path.GetDirectoryName(Path);
            if (!AssetDatabase.IsValidFolder(dir))
            {
                var parent = System.IO.Path.GetDirectoryName(dir);
                var folderName = System.IO.Path.GetFileName(dir);
                AssetDatabase.CreateFolder(parent, folderName);
            }

            // 创建 SO 并预填框架标签
            var config = ScriptableObject.CreateInstance<EmberDebugConfigSO>();
            config.PopulateFrameworkEntries();
            AssetDatabase.CreateAsset(config, Path);
            AssetDatabase.SaveAssets();

            EmberDebug.LogSuccess(TAG, $"EmberDebugConfig.asset auto-created at: {Path} " +
                $"({config.frameworkEntries.Count} framework tags pre-populated).");
    
        }
    }
}

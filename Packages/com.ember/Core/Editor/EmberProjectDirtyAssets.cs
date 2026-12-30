// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ember.Core.Editor
{
    /// <summary>区分作者dirty与本次完全不写入的字体导入纹理；后者保持内存和磁盘，不保存/清dirty。</summary>
    internal static class EmberProjectDirtyAssets
    {
        #region 内部方法
        private static bool Managed(UnityEngine.Object asset) => EmberProjectSetup.BusinessDirectories.Any(d => AssetDatabase.GetAssetPath(asset).StartsWith("Assets/" + d + "/", StringComparison.Ordinal));
        private static string Raw(string path) => string.Join("\n", EmberTemplateRawTree.Capture(path).Nodes.Select(p => p.Key + ":" + p.Value));
        private const string GeneratedRoot = "Assets/GameResource/Resources/UI/Common/Fonts/EmberGenerated/";
        private static bool GeneratedAtlas(UnityEngine.Object texture, string path, bool requireSource = true)
        {
            if (!path.StartsWith(GeneratedRoot, StringComparison.Ordinal)
                || !path.EndsWith(".asset", StringComparison.Ordinal)) return false;
            var main = AssetDatabase.LoadMainAssetAtPath(path);
            if (main == null || main.GetType().FullName != "TMPro.TMP_FontAsset") return false;
            using var font = new SerializedObject(main);
            var pages = font.FindProperty("m_AtlasTextures");
            if (font.FindProperty("m_AtlasPopulationMode")?.intValue != 1
                || requireSource && !(font.FindProperty("m_SourceFontFile")?.objectReferenceValue is Font)
                || pages == null || !pages.isArray) return false;
            for (int i = 0; i < pages.arraySize; i++)
                if (pages.GetArrayElementAtIndex(i).objectReferenceValue == texture) return true;
            return false;
        }
        #endregion
        #region 外部方法
        internal static string Describe(UnityEngine.Object asset) => "asset:" + AssetDatabase.GetAssetPath(asset) + ":" + asset.GetType().FullName
            + ":" + GlobalObjectId.GetGlobalObjectIdSlow(asset) + ":" + EditorUtility.GetDirtyCount(asset)
            + (asset is Texture texture ? ":pixels:" + texture.imageContentsHash : "")
            + (ImportedFontTexture(asset) ? ":backing:" + Raw(AssetDatabase.GetAssetPath(asset)) + ":meta:" + Raw(AssetDatabase.GetAssetPath(asset) + ".meta") : "");
        internal static bool OnlyGeneratedAtlasDirty(string path)
        {
            if (!path.StartsWith(GeneratedRoot, StringComparison.Ordinal)
                || !path.EndsWith(".asset", StringComparison.Ordinal) || !File.Exists(path)) return false;
            var dirty = AssetDatabase.LoadAllAssetsAtPath(path)
                .Where(o => o != null && EditorUtility.IsDirty(o)).ToArray();
            return dirty.Length > 0 && dirty.All(o => ImportedFontTexture(o) && GeneratedAtlas(o, path));
        }
        internal static bool ImportedFontTexture(UnityEngine.Object asset)
        {
            if (!(asset is Texture2D) || AssetDatabase.IsMainAsset(asset)) return false;
            var main = AssetDatabase.LoadMainAssetAtPath(AssetDatabase.GetAssetPath(asset));
            return main != null && !EditorUtility.IsDirty(main)
                && (main is Font || main.GetType().FullName == "TMPro.TMP_FontAsset");
        }
        internal static bool ReadOnlyFor(UnityEngine.Object asset, string action, string templateId)
        {
            if (action == "derived_adapt") return EmberDerivedFontGuard.Inspect(asset, templateId, out _);
            if (!ImportedFontTexture(asset)) return false;
            if (action == "scene_restore") return true; // 只开关scene，业务raw另有写后冻结核对。
            if (action == "bump" || action == "parent_sync") return true; // 只写模板快照/metadata，当前Assets字体保持原位。
            string path = AssetDatabase.GetAssetPath(asset);
            if (action == "unload") return EmberUnloadShared.IsSharedFont(path) &&
                Application.platform == RuntimePlatform.WindowsEditor && File.Exists(path) && File.Exists(path + ".meta") &&
                (path.EndsWith(".ttf", StringComparison.Ordinal)
                    ? AssetDatabase.LoadMainAssetAtPath(path) is Font && AssetDatabase.IsSubAsset(asset)
                    : GeneratedAtlas(asset, path, false));
            if (action == "template_skills" && !path.StartsWith("Assets/" + Ember.UPMManager.Editor.EmberAISkillInstaller.TemplateSourceDirectory + "/", StringComparison.Ordinal)) return true;
            if (action != "save" && action != "load") return false;
            if (action == "load" && Application.platform != RuntimePlatform.WindowsEditor) return false;
            string source = Path.Combine(EmberProjectSetup.GetTemplateAssetsPath(templateId), path.Substring(7));
            // Save源不写入；Windows Load已明确opt-in规划器，完全相同的文件/meta保持原位，禁止在失败后切策略。
            if (Raw(path + ".meta") != Raw(source + ".meta")) return false;
            // Save 只复制磁盘内容，文件差异仍须逐项授权。Load 可能覆盖内存中的图集。
            return Raw(path) == Raw(source) || (action == "save" && File.Exists(source)
                && File.Exists(path) && File.Exists(path + ".meta") && GeneratedAtlas(asset, path));
        }
        internal static string[] ReadOnly(string action, string id) => Resources.FindObjectsOfTypeAll<UnityEngine.Object>()
            .Where(a => a != null && EditorUtility.IsPersistent(a) && EditorUtility.IsDirty(a) && Managed(a) && ReadOnlyFor(a, action, id))
            .Select(Describe).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToArray();
        internal static bool BlockingForSceneOnly() => EmberProjectValidationService.HasUnsavedScenes()
            || Resources.FindObjectsOfTypeAll<UnityEngine.Object>().Any(a => a != null && EditorUtility.IsPersistent(a) && EditorUtility.IsDirty(a) && Managed(a) && !ImportedFontTexture(a));
        #endregion
    }

    // 普通保存不落盘仅有动态页变化的字体。主资产、材质等编辑仍走 Unity 原保存流程。
    internal sealed class EmberFontAtlasSaveProcessor : AssetModificationProcessor
    {
        private static string[] OnWillSaveAssets(string[] paths) =>
            paths.Where(path => !EmberProjectDirtyAssets.OnlyGeneratedAtlasDirty(path)).ToArray();
    }
}

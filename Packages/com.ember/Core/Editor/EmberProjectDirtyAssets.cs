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
        #endregion
        #region 外部方法
        internal static string Describe(UnityEngine.Object asset) => "asset:" + AssetDatabase.GetAssetPath(asset) + ":" + asset.GetType().FullName
            + ":" + GlobalObjectId.GetGlobalObjectIdSlow(asset) + ":" + EditorUtility.GetDirtyCount(asset)
            + (asset is Texture texture ? ":pixels:" + texture.imageContentsHash : "")
            + (ImportedFontTexture(asset) ? ":backing:" + Raw(AssetDatabase.GetAssetPath(asset)) + ":meta:" + Raw(AssetDatabase.GetAssetPath(asset) + ".meta") : "");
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
            if (action == "template_skills" && !path.StartsWith("Assets/" + Ember.UPMManager.Editor.EmberAISkillInstaller.TemplateSourceDirectory + "/", StringComparison.Ordinal)) return true;
            if (action != "save" && action != "load") return false;
            if (action == "load" && Application.platform != RuntimePlatform.WindowsEditor) return false;
            string source = Path.Combine(EmberProjectSetup.GetTemplateAssetsPath(templateId), path.Substring(7));
            // Save源不写入；Windows Load已明确opt-in规划器，完全相同的文件/meta保持原位，禁止在失败后切策略。
            return Raw(path) == Raw(source) && Raw(path + ".meta") == Raw(source + ".meta");
        }
        internal static string[] ReadOnly(string action, string id) => Resources.FindObjectsOfTypeAll<UnityEngine.Object>()
            .Where(a => a != null && EditorUtility.IsPersistent(a) && EditorUtility.IsDirty(a) && Managed(a) && ReadOnlyFor(a, action, id))
            .Select(Describe).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToArray();
        internal static bool BlockingForSceneOnly() => EmberProjectValidationService.HasUnsavedScenes()
            || Resources.FindObjectsOfTypeAll<UnityEngine.Object>().Any(a => a != null && EditorUtility.IsPersistent(a) && EditorUtility.IsDirty(a) && Managed(a) && !ImportedFontTexture(a));
        #endregion
    }
}

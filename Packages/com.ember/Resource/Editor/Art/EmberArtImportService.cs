// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Ember.Resource.Editor
{
    [Serializable]
    public sealed class EmberArtImportPlan
    {
        public string path;
        public string source;
        public string fingerprint;
        public string sourceHash;
        public bool sprite;
        public bool existing;
        public Vector4 border;
    }

    public static class EmberArtImportService
    {
        #region 外部方法
        public static EmberArtImportPlan Preview(string source, string destination, bool sprite, Vector4 border)
        {
            if (!File.Exists(source) || !EmberArtRules.IsUIPath(destination)) throw new InvalidOperationException("IMPORT_PATH_INVALID");
            var category = EmberArtRules.Category(destination);
            if (!sprite && category == EmberArtCategory.Atlas) throw new InvalidOperationException("RAW_TEXTURE_CANNOT_USE_ATLAS");
            bool existing = File.Exists(destination);
            var importer = AssetImporter.GetAtPath(destination) as TextureImporter;
            if (existing && (!importer || EditorUtility.IsDirty(importer))) throw new InvalidOperationException("IMPORTER_UNRESOLVED_OR_DIRTY");
            if (existing && sprite != (importer.textureType == TextureImporterType.Sprite)) throw new InvalidOperationException("EXISTING_TEXTURE_TYPE_CONFLICT");
            return new EmberArtImportPlan { source = source, path = destination, sprite = sprite, border = border, existing = existing,
                sourceHash = EmberArtRules.FileHash(source), fingerprint = EmberArtRules.HashText(EmberArtRules.FileHash(destination) + EmberArtRules.FileHash(destination + ".meta") + EmberArtRules.ReadSnapshot().fingerprint) };
        }

        public static void Apply(EmberArtImportPlan plan)
        {
            var check = Preview(plan.source, plan.path, plan.sprite, plan.border);
            if (JsonUtility.ToJson(plan) != JsonUtility.ToJson(check)) throw new InvalidOperationException("PLAN_STALE");
            // Existing assets keep their GUID, slicing, border, pixel size and platform settings.
            if (plan.existing) return;
            Directory.CreateDirectory(Path.GetDirectoryName(plan.path));
            File.Copy(plan.source, plan.path, false);
            AssetDatabase.ImportAsset(plan.path, ImportAssetOptions.ForceSynchronousImport);
            var importer = AssetImporter.GetAtPath(plan.path) as TextureImporter;
            if (!importer) throw new InvalidOperationException("IMAGE_IMPORT_FAILED: " + plan.path);
            importer.textureType = plan.sprite ? TextureImporterType.Sprite : TextureImporterType.Default;
            if (plan.sprite) { importer.spriteImportMode = SpriteImportMode.Single; importer.spriteBorder = plan.border; importer.spritePixelsPerUnit = 100; }
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.npotScale = TextureImporterNPOTScale.None;
            var config = AssetDatabase.LoadAssetAtPath<EmberArtResourceRules>(EmberArtRules.CONFIG_PATH);
            importer.maxTextureSize = config ? config.newTextureMaxSize : 2048;
            importer.SaveAndReimport();
        }
        #endregion
    }
}

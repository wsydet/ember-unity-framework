// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.IO;
using Ember.Resource.Editor;
using UnityEditor;
using UnityEngine;

namespace Game.HiddenObject.Editor
{
    /// <summary>世界物品图片适配。复用已明确的几何语义，不把世界图放入UI图集或重置作者Importer。</summary>
    public static class HiddenObjectSpriteImport
    {
        public static Sprite LoadExisting(string path, Vector2? expectedPivot = null)
        {
            const string root = "Assets/GameResource/HiddenObject/Sprites/";
            if (EmberArtRules.Normalize(path) != path || !EmberArtRules.IsAssetsPath(path)
                || !path.StartsWith(root, StringComparison.Ordinal) || !path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                || !File.Exists(path) || string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(path)))
                throw new InvalidOperationException("世界Sprite路径不在明确的物品目录：" + path);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!importer || EditorUtility.IsDirty(importer)) throw new InvalidOperationException("世界Sprite导入器缺失或有作者未保存修改：" + path);
            var settings = new TextureImporterSettings(); importer.ReadTextureSettings(settings);
            if (importer.textureType != TextureImporterType.Sprite || importer.spriteImportMode != SpriteImportMode.Single
                || !Mathf.Approximately(importer.spritePixelsPerUnit, 128) || settings.spriteMeshType != SpriteMeshType.FullRect
                || (expectedPivot.HasValue && (settings.spriteAlignment != (int)SpriteAlignment.Custom || (settings.spritePivot - expectedPivot.Value).sqrMagnitude > 0.000001f)))
                throw new InvalidOperationException("世界Sprite几何语义不匹配；请具名预览导入/修复计划，不自动改切片、PPU、mesh或pivot：" + path);
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (!sprite) throw new InvalidOperationException("世界Sprite不存在：" + path);
            if (EditorUtility.IsDirty(sprite)) throw new InvalidOperationException("世界Sprite有作者未保存修改：" + path);
            return sprite;
        }
    }
}

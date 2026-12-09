using System;
using System.IO;
using Ember.Resource.Editor;
using Game.HiddenObject.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.HiddenObject.Tests
{
    public sealed class HiddenObjectSpriteImportTests
    {
        private const string ROOT = "Assets/GameResource/HiddenObject/Sprites/";
        private static string Existing() => ROOT + Ember.Basic.LitJson.JsonMapper.ToObject(
            File.ReadAllText("Assets/GameResource/HiddenObject/ArtSource/items.json"))[0]["id"].ToString() + ".png";

        [Test]
        public void ExistingWorldSpriteKeepsGuidMetaAndImporterAndIsNotUi()
        {
            string path = Existing(), guid = AssetDatabase.AssetPathToGUID(path);
            string meta = Convert.ToBase64String(File.ReadAllBytes(path + ".meta"));
            var importer = AssetImporter.GetAtPath(path);
            string settings = EditorJsonUtility.ToJson(importer);
            Assert.That(HiddenObjectSpriteImport.LoadExisting(path), Is.SameAs(AssetDatabase.LoadAssetAtPath<Sprite>(path)));
            Assert.That(EmberArtRules.IsUIPath(path), Is.False);
            Assert.That(AssetDatabase.AssetPathToGUID(path), Is.EqualTo(guid));
            Assert.That(Convert.ToBase64String(File.ReadAllBytes(path + ".meta")), Is.EqualTo(meta));
            Assert.That(EditorJsonUtility.ToJson(importer), Is.EqualTo(settings));
        }

        [Test]
        public void GeometryMismatchIsExplicitAndLeavesAuthoredMetadataUntouched()
        {
            string path = ROOT + "EmberArtContract_" + Guid.NewGuid().ToString("N") + ".png";
            try
            {
                Assert.That(AssetDatabase.CopyAsset(Existing(), path), Is.True);
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.spritePixelsPerUnit = 64; importer.SaveAndReimport();
                string meta = Convert.ToBase64String(File.ReadAllBytes(path + ".meta"));
                Assert.Throws<InvalidOperationException>(() => HiddenObjectSpriteImport.LoadExisting(path));
                Assert.That(Convert.ToBase64String(File.ReadAllBytes(path + ".meta")), Is.EqualTo(meta));
                importer.spritePixelsPerUnit = 128;
                var settings = new TextureImporterSettings(); importer.ReadTextureSettings(settings);
                settings.spriteAlignment = (int)SpriteAlignment.Center; importer.SetTextureSettings(settings); importer.SaveAndReimport();
                meta = Convert.ToBase64String(File.ReadAllBytes(path + ".meta"));
                Assert.Throws<InvalidOperationException>(() => HiddenObjectSpriteImport.LoadExisting(path, new Vector2(.32f, .46f)));
                Assert.That(Convert.ToBase64String(File.ReadAllBytes(path + ".meta")), Is.EqualTo(meta));
                Assert.Throws<InvalidOperationException>(() => HiddenObjectSpriteImport.LoadExisting("Assets/GameResource/Resources/UI/World.png"));
            }
            finally { AssetDatabase.DeleteAsset(path); }
        }
    }
}

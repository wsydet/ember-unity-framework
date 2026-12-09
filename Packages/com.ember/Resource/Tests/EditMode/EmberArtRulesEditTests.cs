// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.IO;
using System.Linq;
using Ember.Resource.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.U2D;

namespace Ember.Resource.Tests
{
    public sealed class EmberArtRulesEditTests
    {
        private const string ROOT = "Assets/EmberArtContractTests";
        private byte[] _config;
        private byte[] _configMeta;

        [SetUp]
        public void SetUp()
        {
            if (Directory.Exists(ROOT)) throw new InvalidOperationException("Test root occupied.");
            _config = File.Exists(EmberArtRules.CONFIG_PATH) ? File.ReadAllBytes(EmberArtRules.CONFIG_PATH) : null;
            _configMeta = File.Exists(EmberArtRules.CONFIG_PATH + ".meta") ? File.ReadAllBytes(EmberArtRules.CONFIG_PATH + ".meta") : null;
            AssetDatabase.CreateFolder("Assets", "EmberArtContractTests");
            AssetDatabase.CreateFolder(ROOT, "Resources");
            AssetDatabase.CreateFolder(ROOT + "/Resources", "UI");
            AssetDatabase.CreateFolder(ROOT + "/Resources/UI", "Atlas");
            AssetDatabase.CreateFolder(ROOT + "/Resources/UI/Atlas", "Controls");
        }

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(ROOT);
            if (_config != null)
            { File.WriteAllBytes(EmberArtRules.CONFIG_PATH, _config); File.WriteAllBytes(EmberArtRules.CONFIG_PATH + ".meta", _configMeta); AssetDatabase.ImportAsset(EmberArtRules.CONFIG_PATH); }
            else AssetDatabase.DeleteAsset(EmberArtRules.CONFIG_PATH);
        }

        private EmberArtResourceRules Configure()
        {
            var config = ScriptableObject.CreateInstance<EmberArtResourceRules>();
            string path = ROOT + "/Resources/UI";
            config.outputRoot = new EmberArtFolder { path = path, guid = AssetDatabase.AssetPathToGUID(path) };
            config.scanRoots.Add(config.outputRoot);
            config.atlasGroups.Add(new EmberAtlasGroup { owner = "test", group = "Controls", lifetime = "page", folder = new EmberArtFolder { path = path + "/Atlas/Controls" } });
            AssetDatabase.DeleteAsset(EmberArtRules.CONFIG_PATH);
            AssetDatabase.CreateAsset(config, EmberArtRules.CONFIG_PATH);
            return config;
        }

        private static string Texture(string name)
        {
            string path = ROOT + "/Resources/UI/Atlas/Controls/" + name + ".png";
            var texture = new Texture2D(8, 8);
            File.WriteAllBytes(path, texture.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single; importer.SaveAndReimport();
            return path;
        }

        [Test]
        public void CustomRootAndLegacyConflictAreExplicitAndReadOnly()
        {
            Configure();
            string hash = EmberArtRules.FileHash(EmberArtRules.CONFIG_PATH);
            Assert.That(EmberArtRules.ResolveOutput("Inventory", EmberArtCategory.StaticTexture, "Covers", "a.png"), Is.EqualTo(ROOT + "/Resources/UI/Module/Inventory/StaticTexture/Covers/a.png"));
            Assert.That(EmberArtRules.ReadSnapshot(EmberArtRules.DEFAULT_UI_ROOT).issues.Any(i => i.code == "LEGACY_ROOT_CONFLICT"));
            Assert.That(EmberArtRules.FileHash(EmberArtRules.CONFIG_PATH), Is.EqualTo(hash));
        }

        [Test]
        public void AtlasPreviewDoesNotWriteAndUpdateKeepsGuidAndPlatform()
        {
            Configure(); string image = Texture("Small"); string folder = Path.GetDirectoryName(image).Replace('\\', '/');
            var first = EmberAtlasService.Preview(new[] { folder });
            Assert.That(first.CanApply, Is.True, JsonUtility.ToJson(first));
            Assert.That(File.Exists(first.targets.Single().path), Is.False);
            EmberAtlasService.Apply(first);
            string path = first.targets.Single().path; string guid = AssetDatabase.AssetPathToGUID(path);
            var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(path);
            var platform = atlas.GetPlatformSettings("Standalone"); platform.overridden = true; platform.maxTextureSize = 1024; atlas.SetPlatformSettings(platform);
            EditorUtility.SetDirty(atlas); AssetDatabase.SaveAssetIfDirty(atlas);
            string bytes = EmberArtRules.FileHash(path); string meta = EmberArtRules.FileHash(path + ".meta");
            var preview = EmberAtlasService.Preview(new[] { folder });
            Assert.That(EmberArtRules.FileHash(path), Is.EqualTo(bytes)); Assert.That(EmberArtRules.FileHash(path + ".meta"), Is.EqualTo(meta));
            EmberAtlasService.Apply(preview);
            Assert.That(AssetDatabase.AssetPathToGUID(path), Is.EqualTo(guid));
            Assert.That(atlas.GetPlatformSettings("Standalone").maxTextureSize, Is.EqualTo(1024));
            Assert.That(atlas.GetPackables().Select(AssetDatabase.GetAssetPath), Does.Contain(folder));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void AtlasScopeReportsUngroupedTexturesWithoutWriting(bool sprite)
        {
            Configure();
            string original = Texture("Unregistered");
            string folder = ROOT + "/Resources/UI/Atlas/Orphans";
            AssetDatabase.CreateFolder(ROOT + "/Resources/UI/Atlas", "Orphans");
            string orphan = folder + "/Unregistered.png";
            Assert.That(AssetDatabase.MoveAsset(original, orphan), Is.Empty);
            if (!sprite)
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(orphan);
                importer.textureType = TextureImporterType.Default; importer.SaveAndReimport();
            }
            string[] files = Directory.GetFiles(ROOT, "*", SearchOption.AllDirectories).OrderBy(p => p).ToArray();
            string[] before = files.Select(EmberArtRules.FileHash).ToArray();
            string configHash = EmberArtRules.FileHash(EmberArtRules.CONFIG_PATH);
            var plan = EmberAtlasService.Preview(new[] { ROOT + "/Resources/UI" });
            Assert.That(plan.CanApply, Is.False);
            Assert.That(plan.issues.Any(i => i.code == "ATLAS_SOURCE_UNASSIGNED" && i.path == orphan), Is.True);
            Assert.That(Directory.GetFiles(ROOT, "*", SearchOption.AllDirectories).OrderBy(p => p), Is.EqualTo(files));
            Assert.That(files.Select(EmberArtRules.FileHash), Is.EqualTo(before));
            Assert.That(EmberArtRules.FileHash(EmberArtRules.CONFIG_PATH), Is.EqualTo(configHash));
            var limited = EmberAtlasService.Preview(new[] { ROOT + "/Resources/UI/Atlas/Controls" });
            Assert.That(limited.issues.Any(i => i.code == "ATLAS_SOURCE_UNASSIGNED" && i.path == orphan), Is.False,
                "Explicit scope must not expand to unrelated folders.");
        }

        [Test]
        public void MigrationIsIdempotentAndRollbackRejectsAuthorChanges()
        {
            Configure(); string path = Texture("Move"); string guid = AssetDatabase.AssetPathToGUID(path);
            string destination = ROOT + "/Resources/UI/Atlas/Moved.png";
            var plan = EmberArtMigrationService.Preview(new[] { new EmberArtMove { guid = guid, from = path, to = destination, purpose = "contract fixture", consumerEvidence = "isolated fixture, no callers", addressChangeReviewed = true } }, Guid.NewGuid().ToString("N"));
            Assert.That(plan.CanApply, Is.True);
            Assert.That(AssetDatabase.GUIDToAssetPath(guid), Is.EqualTo(path));
            Assert.That(EmberArtMigrationService.Apply(plan), Is.EqualTo("completed"));
            Assert.That(EmberArtMigrationService.Apply(plan), Is.EqualTo("completed"));
            Assert.That(EmberArtMigrationService.Preview(plan.moves, Guid.NewGuid().ToString("N")).moves, Is.Empty);
            var rollback = EmberArtMigrationService.PreviewRollback(plan.operationId);
            Assert.That(rollback.CanApply, Is.True); EmberArtMigrationService.Apply(rollback);
            Assert.That(AssetDatabase.GUIDToAssetPath(guid), Is.EqualTo(path));
            var again = EmberArtMigrationService.Preview(plan.moves, Guid.NewGuid().ToString("N")); EmberArtMigrationService.Apply(again);
            File.AppendAllText(destination + ".meta", "\n# author modification\n");
            Assert.That(EmberArtMigrationService.PreviewRollback(again.operationId).CanApply, Is.False);
        }

        [Test]
        public void InvalidGuidAndOverlappingScanRootsBlockWithoutFallback()
        {
            var config = Configure();
            config.scanRoots.Add(new EmberArtFolder { path = ROOT + "/Resources/UI/Atlas" });
            EditorUtility.SetDirty(config); AssetDatabase.SaveAssetIfDirty(config);
            Assert.That(EmberArtRules.ReadSnapshot().issues.Any(i => i.code == "OWNER_CONFLICT"));
            config.scanRoots.RemoveAt(1);
            config.outputRoot.guid = "00000000000000000000000000000001";
            EditorUtility.SetDirty(config); AssetDatabase.SaveAssetIfDirty(config);
            var snapshot = EmberArtRules.ReadSnapshot();
            Assert.That(snapshot.IsComplete, Is.False);
            Assert.That(snapshot.outputRoot, Is.Empty);
        }

        [Test]
        public void AtlasOverlapAndSourceChangeBlockBeforeWriting()
        {
            Configure(); string path = Texture("Overlap"); string folder = Path.GetDirectoryName(path).Replace('\\', '/');
            var first = EmberAtlasService.Preview(new[] { folder });
            Texture("NewMember");
            Assert.Throws<InvalidOperationException>(() => EmberAtlasService.Apply(first));
            Assert.That(File.Exists(first.targets.Single().path), Is.False);
            var a = new SpriteAtlas(); a.Add(new[] { AssetDatabase.LoadMainAssetAtPath(folder) }); AssetDatabase.CreateAsset(a, ROOT + "/A.spriteatlas");
            var b = new SpriteAtlas(); b.Add(new[] { AssetDatabase.LoadAssetAtPath<Sprite>(path) }); AssetDatabase.CreateAsset(b, ROOT + "/B.spriteatlas");
            Assert.That(EmberAtlasService.Preview(new[] { folder }).issues.Any(i => i.code == "ATLAS_OVERLAP"));
        }

        [Test]
        public void ExistingImporterAndGuidArePreservedBySharedImport()
        {
            Configure(); string path = Texture("Existing"); string guid = AssetDatabase.AssetPathToGUID(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.spriteBorder = Vector4.one * 2; importer.maxTextureSize = 512; importer.SaveAndReimport();
            string meta = EmberArtRules.FileHash(path + ".meta");
            var plan = EmberArtImportService.Preview(path, path, true, Vector4.zero);
            EmberArtImportService.Apply(plan);
            Assert.That(EmberArtRules.FileHash(path + ".meta"), Is.EqualTo(meta));
            Assert.That(AssetDatabase.AssetPathToGUID(path), Is.EqualTo(guid));
            Assert.Throws<InvalidOperationException>(() => EmberArtImportService.Preview(path, path, false, Vector4.zero));
        }

        [Test]
        public void CallerBytesMoveTogetherAndRollbackRestoresOriginalEncoding()
        {
            Configure(); string path = Texture("Caller");
            string caller = ROOT + "/consumer.json";
            var before = new byte[] { 239, 187, 191 }.Concat(System.Text.Encoding.UTF8.GetBytes("{\"image\":\"old\"}\r\n")).ToArray();
            File.WriteAllBytes(caller, before); AssetDatabase.ImportAsset(caller);
            string destination = ROOT + "/Resources/UI/Atlas/CallerMoved.png";
            var plan = EmberArtMigrationService.Preview(new[] { new EmberArtMove { guid = AssetDatabase.AssetPathToGUID(path), from = path, to = destination,
                purpose = "fixture", consumerEvidence = caller, addressChangeReviewed = true } }, Guid.NewGuid().ToString("N"),
                new[] { new EmberArtFileChange { path = caller, beforeHash = EmberArtRules.FileHash(caller),
                    afterBase64 = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("{\"image\":\"new\"}\n")), review = "known complete field" } });
            EmberArtMigrationService.Apply(plan);
            Assert.That(File.ReadAllText(caller), Does.Contain("new"));
            Assert.That(EmberArtMigrationService.Preview(plan.moves, Guid.NewGuid().ToString("N"), plan.fileChanges).moves, Is.Empty);
            EmberArtMigrationService.Apply(EmberArtMigrationService.PreviewRollback(plan.operationId));
            Assert.That(File.ReadAllBytes(caller), Is.EqualTo(before));
        }
    }
}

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
    public sealed class EmberBuiAtlasIntegrationTests
    {
        #region 内部参数
        private const string ROOT = "Assets/EmberBuiAtlasIntegrationTests";
        private const string UI_ROOT = ROOT + "/Resources/UI";
        private const string GROUP = UI_ROOT + "/Atlas/Controls";
        private byte[] _config, _configMeta;
        private string _temporary;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static void Folder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            Folder(parent); AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        private string Source(string name, int size = 8)
        {
            string path = _temporary + "/" + name + ".png";
            var texture = new Texture2D(size, size);
            try { File.WriteAllBytes(path, texture.EncodeToPNG()); }
            finally { UnityEngine.Object.DestroyImmediate(texture); }
            return path;
        }

        private EmberArtImportPlan Image(string source, string destination)
            => EmberArtImportService.Preview(source, destination, true, Vector4.zero);

        private static SpriteAtlas Atlas(string path)
        {
            var atlas = new SpriteAtlas();
            atlas.Add(new[] { AssetDatabase.LoadMainAssetAtPath(GROUP) });
            atlas.SetIncludeInBuild(true);
            AssetDatabase.CreateAsset(atlas, path);
            return atlas;
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        [SetUp] public void Setup()
        {
            Assert.That(Directory.Exists(ROOT), Is.False, "Fixture root occupied; preserve author data.");
            _config = File.Exists(EmberArtRules.CONFIG_PATH) ? File.ReadAllBytes(EmberArtRules.CONFIG_PATH) : null;
            _configMeta = File.Exists(EmberArtRules.CONFIG_PATH + ".meta") ? File.ReadAllBytes(EmberArtRules.CONFIG_PATH + ".meta") : null;
            _temporary = ".utmp/EmberBuiAtlasTests/" + Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(_temporary);
            Folder(GROUP); Folder(Path.GetDirectoryName(EmberArtRules.CONFIG_PATH).Replace('\\', '/'));
            AssetDatabase.DeleteAsset(EmberArtRules.CONFIG_PATH);
            var config = ScriptableObject.CreateInstance<EmberArtResourceRules>();
            config.outputRoot = new EmberArtFolder { path = UI_ROOT };
            config.scanRoots.Add(config.outputRoot);
            config.atlasGroups.Add(new EmberAtlasGroup { owner = "fixture", group = "Controls", lifetime = "page", folder = new EmberArtFolder { path = GROUP } });
            AssetDatabase.CreateAsset(config, EmberArtRules.CONFIG_PATH);
        }

        [TearDown] public void Teardown()
        {
            AssetDatabase.DeleteAsset(ROOT);
            if (_config != null)
            {
                File.WriteAllBytes(EmberArtRules.CONFIG_PATH, _config);
                if (_configMeta != null) File.WriteAllBytes(EmberArtRules.CONFIG_PATH + ".meta", _configMeta);
                AssetDatabase.ImportAsset(EmberArtRules.CONFIG_PATH);
            }
            else AssetDatabase.DeleteAsset(EmberArtRules.CONFIG_PATH);
            // Receipts remain as evidence; no unknown directories or operation journals are removed.
        }

        [Test] public void EmptyScopeCannotExpandToWholeProject()
        {
            var image = Image(Source("EmptyScope"), GROUP + "/EmptyScope.png");
            Assert.That(EmberAtlasService.PreviewWithImports(null, new[] { image }).issues.Any(i => i.code == "SCOPE_REQUIRED"));
            Assert.That(EmberAtlasService.PreviewWithImports(new[] { "" }, new[] { image }).CanApply, Is.False);
            Assert.That(File.Exists(image.path), Is.False);
        }

        [Test] public void PendingPreviewChecksSizeAndNamesWithoutResourceWrites()
        {
            var existing = Image(Source("Existing"), GROUP + "/Same.png");
            EmberArtImportService.Apply(existing);
            var config = AssetDatabase.LoadAssetAtPath<EmberArtResourceRules>(EmberArtRules.CONFIG_PATH);
            config.atlasGroups[0].sourceSizeWarning = 4;
            EditorUtility.SetDirty(config); AssetDatabase.SaveAssetIfDirty(config);
            string before = EmberArtRules.FileHash(existing.path + ".meta");
            var image = Image(Source("Pending"), GROUP + "/Nested/Same.png");
            var plan = EmberAtlasService.PreviewWithImports(new[] { GROUP }, new[] { image });
            Assert.That(plan.CanApply, Is.False);
            Assert.That(plan.issues.Any(i => i.code == "SOURCE_OVERSIZE"));
            Assert.That(plan.issues.Any(i => i.code == "SPRITE_NAME_CONFLICT"));
            Assert.That(File.Exists(image.path), Is.False);
            Assert.That(Directory.Exists(GROUP + "/Nested"), Is.False);
            Assert.That(EmberArtRules.FileHash(existing.path + ".meta"), Is.EqualTo(before));
        }

        [Test] public void PendingFolderCoverageDetectsDuplicateOwnersBeforeImport()
        {
            Atlas(ROOT + "/A.spriteatlas"); Atlas(ROOT + "/B.spriteatlas");
            var image = Image(Source("Covered"), GROUP + "/Covered.png");
            var plan = EmberAtlasService.PreviewWithImports(new[] { GROUP }, new[] { image });
            Assert.That(plan.issues.Any(i => i.code == "ATLAS_OVERLAP" && i.blocking));
            Assert.That(File.Exists(image.path), Is.False);
        }

        [Test] public void ImportedBoundaryKeepsGuidPlatformAndExistingMembersAndSeparatesPacking()
        {
            var existing = Image(Source("Old"), GROUP + "/Old.png"); EmberArtImportService.Apply(existing);
            string path = GROUP + "/Existing.spriteatlas";
            var atlas = Atlas(path);
            var platform = atlas.GetPlatformSettings("Standalone"); platform.overridden = true; platform.maxTextureSize = 512;
            atlas.SetPlatformSettings(platform); EditorUtility.SetDirty(atlas); AssetDatabase.SaveAssetIfDirty(atlas);
            string guid = AssetDatabase.AssetPathToGUID(path), metadata = EmberArtRules.FileHash(path + ".meta");
            var image = Image(Source("New"), GROUP + "/New.png");
            var plan = EmberAtlasService.PreviewWithImports(new[] { GROUP }, new[] { image });
            Assert.That(plan.CanApply, Is.True, JsonUtility.ToJson(plan));
            Assert.That(plan.targets.Single().members.Any(m => m == "pending:" + image.path));
            var boundary = EmberAtlasService.PrepareImports(plan);
            EmberArtImportService.Apply(image);
            string id = Guid.NewGuid().ToString("N");
            Assert.That(EmberAtlasService.ApplyImported(boundary, false, id), Is.EqualTo(id));
            var receipt = EmberAtlasService.GetReceipt(id);
            Assert.That(receipt.status, Is.EqualTo("completed")); Assert.That(receipt.saved, Does.Contain(path));
            Assert.That(receipt.packed, Is.False); Assert.That(receipt.packRequested, Is.False);
            Assert.That(AssetDatabase.AssetPathToGUID(path), Is.EqualTo(guid));
            Assert.That(EmberArtRules.FileHash(path + ".meta"), Is.EqualTo(metadata));
            Assert.That(atlas.GetPlatformSettings("Standalone").maxTextureSize, Is.EqualTo(512));
            Assert.That(atlas.GetPackables().Select(AssetDatabase.GetAssetPath), Does.Contain(GROUP));
            Assert.That(EmberAtlasService.Preview(new[] { GROUP }).targets.Single().members.Length, Is.EqualTo(2));
        }

        [Test] public void UnexpectedAuthorFileCannotBeHiddenByMutatingTheCallerPlan()
        {
            var image = Image(Source("Guarded"), GROUP + "/Guarded.png");
            var plan = EmberAtlasService.PreviewWithImports(new[] { GROUP }, new[] { image });
            var boundary = EmberAtlasService.PrepareImports(plan);
            EmberArtImportService.Apply(image);
            string unexpected = GROUP + "/author.json";
            File.WriteAllText(unexpected, "author"); // Deliberately not imported: physical file guard must still detect it.
            plan.allowedNewPaths = plan.allowedNewPaths.Concat(new[] { unexpected }).ToArray();
            string id = Guid.NewGuid().ToString("N");
            Assert.That(() => EmberAtlasService.ApplyImported(boundary, false, id), Throws.InvalidOperationException.With.Message.Contains("UNEXPECTED_IMPORT_CHANGE"));
            Assert.That(EmberAtlasService.GetReceipt(id), Is.Null);
            Assert.That(File.Exists(plan.targets.Single().path), Is.False);
            Assert.That(File.ReadAllText(unexpected), Is.EqualTo("author"));
        }

        [Test] public void ImportedBorderChangeIsRejectedInsteadOfReplanned()
        {
            var image = Image(Source("Border"), GROUP + "/Border.png");
            var boundary = EmberAtlasService.PrepareImports(EmberAtlasService.PreviewWithImports(new[] { GROUP }, new[] { image }));
            EmberArtImportService.Apply(image);
            var importer = (TextureImporter)AssetImporter.GetAtPath(image.path);
            importer.spriteBorder = Vector4.one; importer.SaveAndReimport();
            Assert.That(() => EmberAtlasService.ApplyImported(boundary, false, Guid.NewGuid().ToString("N")), Throws.InvalidOperationException.With.Message.Contains("IMPORTED_SOURCE_CHANGED"));
        }
        #endregion
    }
}

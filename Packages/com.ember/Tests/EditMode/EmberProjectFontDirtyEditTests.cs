using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Ember.Core.Editor;
using Plans = Ember.Core.Editor.EmberProjectSetup.ConsumerPlanService;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Ember.UI.Tests
{
    public sealed class EmberProjectFontDirtyEditTests
    {
        [TestCase("Assets/GameResource/Resources/UI/Common/Fonts/DefaultLight/DefaultLightSans.asset")]
        [TestCase("Assets/GameResource/Resources/UI/Common/Fonts/EmberGenerated/test.asset.meta")]
        [TestCase("Assets/GameResource/Resources/UI/Common/Fonts/EmberGeneratedOther/test.asset")]
        [TestCase("Assets/GameResource/Resources/UI/Common/Fonts/EmberGenerated/missing.asset")]
        public void NonGeneratedAssetsRemainSaveable(string path)
        {
            Assert.IsFalse(EmberProjectDirtyAssets.OnlyGeneratedAtlasDirty(path));
        }

        [Test]
        public void EmptyFontPlaceholderRequiresSingleTransparentTrueTypePixel()
        {
            bool Match(bool trueType = true, int width = 0, int height = 0, int x = 1, int y = 1,
                int layers = 1, int size = 1, byte[] pixels = null) =>
                EmberDerivedFontGuard.EmptyFontPlaceholder(trueType, width, height, x, y, layers, size, pixels ?? new byte[1]);
            Assert.IsTrue(Match());
            Assert.IsFalse(Match(trueType: false));
            Assert.IsFalse(Match(width: 1));
            Assert.IsFalse(Match(height: 1));
            Assert.IsFalse(Match(x: 2));
            Assert.IsFalse(Match(y: 2));
            Assert.IsFalse(Match(layers: 2));
            Assert.IsFalse(Match(size: 2));
            Assert.IsFalse(Match(pixels: Array.Empty<byte>()));
            Assert.IsFalse(Match(pixels: new byte[2]));
            Assert.IsFalse(Match(pixels: new byte[] { 1 }));
        }

        [Test]
        public void SinglePageRequiresMatchingTableGrowthAndOriginalSlot()
        {
            const string yaml = "\n  m_GlyphTable:\n  - m_Index: 3\n  m_CharacterTable:\n  - m_ElementType: 1\n  m_AtlasTextures:\n";
            for (int i = 0; i <= 2; i++)
                Assert.AreEqual(i, EmberDerivedFontGuard.GlyphDelta(yaml, 1 + i, 1 + i));
            Assert.Throws<InvalidDataException>(() => EmberDerivedFontGuard.GlyphDelta(yaml, 3, 2));
            Assert.Throws<InvalidDataException>(() => EmberDerivedFontGuard.GlyphDelta(yaml, 1, 3));
            var slots = new long[] { 7 };
            void Check(long original, long bound, long target, params long[] children) =>
                EmberDerivedFontGuard.VerifySlots(slots, 0, children, original, bound, target, singlePage: true);
            Check(7, 7, 7, 7);
            Assert.Throws<InvalidDataException>(() => Check(8, 7, 7, 7));
            Assert.Throws<InvalidDataException>(() => Check(7, 8, 7, 7));
            Assert.Throws<InvalidDataException>(() => Check(7, 7, 8, 7));
            Assert.Throws<InvalidDataException>(() => Check(7, 7, 7, 7, 8));
            Assert.Throws<InvalidDataException>(() => EmberDerivedFontGuard.VerifySlots(slots, 0, slots, 7, 7, 7));
        }

        [Test]
        public void SinglePageRebuildRequiresAllGlyphsAndExactPixels()
        {
            var areas = new System.Collections.Generic.List<RectInt>();
            void Add(int x) => EmberDerivedFontGuard.Reserve(areas, new RectInt(x, 1, 1, 1), 1, 8, 3, "test");
            Add(1);
            Add(5);
            Assert.Throws<InvalidDataException>(() => Add(3));
            var basis = new byte[24];
            basis[7] = 11;
            var draw = new byte[24];
            draw[9] = 4;
            draw[13] = 9;
            var cpu = basis.ToArray();
            cpu[9] = 4;
            cpu[13] = 9;
            var gpu = cpu.ToArray();
            void Check() => EmberDerivedFontGuard.VerifyPage(0, 8, areas, basis, draw, cpu, gpu, 1);
            Check();
            Assert.Throws<InvalidDataException>(() => EmberDerivedFontGuard.VerifyPage(0, 8, areas, basis, draw, basis, basis, 1));
            gpu[7]++;
            Assert.Throws<InvalidDataException>(Check);
            cpu[7]++;
            Assert.Throws<InvalidDataException>(Check);
            cpu[7] = gpu[7] = 11;
            draw[13] = cpu[13] = gpu[13] = 0;
            draw[12] = cpu[12] = gpu[12] = 9;
            Assert.Throws<InvalidDataException>(Check);
        }

        [Test]
        public void MultiAtlasRequiresCompleteUniqueSlotsAndMaterial()
        {
            long[] children = { 11, -12, 13 };
            void Check(params long[] slots) => EmberDerivedFontGuard.VerifySlots(slots, 2, children, 7, 11, -12);
            Check(11, -12, 13, 0);
            Assert.Throws<InvalidDataException>(() => Check(11, 0, 13, 0));
            Assert.Throws<InvalidDataException>(() => Check(-12, 11, 13, 0));
            Assert.Throws<InvalidDataException>(() => Check(11, 13, 13, 0));
            Assert.Throws<InvalidDataException>(() => Check(11, -12, 13, 14));
            Assert.Throws<InvalidDataException>(() => EmberDerivedFontGuard.VerifySlots(children, 2, children, 13, 11, 13));
            Assert.Throws<InvalidDataException>(() => EmberDerivedFontGuard.VerifySlots(children, 2, children, 11, 11, 9));
        }

        [Test]
        public void MultiAtlasRequiresOneToOneSourceAndOldBindings()
        {
            void Check(params int[] bindings) => EmberDerivedFontGuard.VerifyBindings(new[] { 3, 7, 9 },
                new[] { 32, 36, 39 }, bindings, new[] { 32 }, new[] { 3 });
            Check(3, 9, 7);
            Assert.Throws<InvalidDataException>(() => Check(3, 7, 10));
            Assert.Throws<InvalidDataException>(() => Check(3, 7, 7));
            Assert.Throws<InvalidDataException>(() => Check(9, 7, 3));
            const string guid = "0123456789abcdef0123456789abcdef";
            const string path = "Packages/com.ember/SharedAssets/Fonts/source.ttf";
            const string meta = "fileFormatVersion: 2\nguid: " + guid + "\n";
            const string yaml = "\n  m_SourceFontFileGUID: " + guid + "\n  m_SourceFontFile: {fileID: 9, guid: " + guid + ", type: 3}\n";
            EmberDerivedFontGuard.VerifySource(path, meta, guid, 9, yaml);
            foreach (string wrong in new[] { "Library/PackageCache/a.ttf", path + "/../other.ttf" })
                Assert.Throws<InvalidDataException>(() => EmberDerivedFontGuard.VerifySource(wrong, meta, guid, 9, yaml));
            foreach (string wrong in new[] { meta + meta, meta.Replace(guid, "other") })
                Assert.Throws<InvalidDataException>(() => EmberDerivedFontGuard.VerifySource(path, wrong, guid, 9, yaml));
            Assert.Throws<InvalidDataException>(() => EmberDerivedFontGuard.VerifySource(path, meta, guid, 10, yaml));
        }

        [Test]
        public void MultiAtlasProtectsPaddedOldAreaAndEverySiblingPixel()
        {
            var areas = new System.Collections.Generic.List<RectInt>();
            void Add(int x) => EmberDerivedFontGuard.Reserve(areas, new RectInt(x, 1, 1, 1), 1, 12, 4, "test");
            Add(1);
            Assert.Throws<InvalidDataException>(() => Add(3));
            Assert.Throws<InvalidDataException>(() => Add(11));
            Add(4);
            Add(7);
            areas.RemoveAt(0);
            for (int page = 0; page < 3; page++)
            {
                var basis = new byte[48];
                if (page == 0) basis[13] = 9;
                var draw = new byte[48];
                draw[16] = 7;
                draw[19] = 8;
                var cpu = draw.ToArray();
                cpu[13] = basis[13];
                var gpu = cpu.ToArray();
                void Check() => EmberDerivedFontGuard.VerifyPage(page, 12, areas, basis, draw, cpu, gpu);
                Check();
                cpu[47]++;
                Assert.Throws<InvalidDataException>(Check);
                gpu[47]++;
                Assert.Throws<InvalidDataException>(Check);
                cpu[47] = gpu[47] = 0;
                cpu[13] = ++gpu[13];
                Assert.Throws<InvalidDataException>(Check);
                cpu[13] = gpu[13] = basis[13];
                basis[16] = 7;
                Assert.Throws<InvalidDataException>(Check);
            }
        }

        [Test]
        public void ReconstructedGlyphRequiresExactWholeAtlas()
        {
            var old = new byte[64];
            old[0] = 9;
            var rendered = new byte[64];
            rendered[9] = 3;
            rendered[36] = 7;
            var observed = rendered.ToArray();
            observed[0] = 9;
            Assert.AreEqual(new RectInt(2, 2, 2, 2), EmberDerivedFontGuard.ChangedGlyphBounds(old, observed, 8, 1));
            Assert.IsTrue(EmberDerivedFontGuard.MatchesAddition(old, observed, rendered));
            foreach (int pixel in new[] { 0, 9, 18, 63 })
            {
                var drift = observed.ToArray();
                drift[pixel]++;
                Assert.IsFalse(EmberDerivedFontGuard.MatchesAddition(old, drift, rendered));
            }
            observed[0] = 8;
            Assert.Throws<InvalidDataException>(() => EmberDerivedFontGuard.ChangedGlyphBounds(old, observed, 8, 1));
            Assert.Throws<InvalidDataException>(() => EmberDerivedFontGuard.ChangedGlyphBounds(old, old, 8, 1));
            Assert.IsFalse(EmberDerivedFontGuard.MatchesAddition(old, old, new byte[64]));
            rendered[0] = 9;
            observed[0] = 9;
            Assert.IsFalse(EmberDerivedFontGuard.MatchesAddition(old, observed, rendered));
        }

        [Test]
        public void DerivedWriteGuardRequiresIdenticalApprovedSet()
        {
            var frozen = new[] { "A:gpu:11:bytes:12", "B:gpu:23:bytes:24" };
            EmberProjectOperationService.RequireDerivedProofs(frozen, frozen.ToArray(), frozen.ToArray());
            var missing = frozen.Take(1).ToArray();
            var pixels = new[] { frozen[0], "B:gpu:22:bytes:24" };
            var bothFiles = new[] { "A:gpu:11:bytes:13", frozen[1] };
            var newAsset = frozen.Concat(new[] { "scene:dirty" }).ToArray();
            foreach (var drift in new[] { missing, pixels, bothFiles, newAsset })
            {
                Assert.Throws<IOException>(() => EmberProjectOperationService.RequireDerivedProofs(frozen, drift, drift));
                Assert.Throws<IOException>(() => EmberProjectOperationService.RequireDerivedProofs(frozen, frozen, drift));
                Assert.Throws<IOException>(() => EmberProjectOperationService.RequireDerivedProofs(frozen, drift, frozen));
            }
        }

        [Test]
        public void DerivedTargetsExcludeAuthorTreesAndScratchAliases()
        {
            var targets = EmberProjectSetup.DerivedTargets("ui-game");
            string scratch = Path.GetFullPath("Library/EmberDerived/test-only");
            EmberDerivedFontGuard.VerifyTargets(targets, scratch);
            Assert.Throws<InvalidDataException>(() => EmberDerivedFontGuard.VerifyTargets(targets, targets[0]));
            Assert.Throws<InvalidDataException>(() => EmberDerivedFontGuard.VerifyTargets(targets, "Assets/Game"));
            for (int i = 0; i < 5; i++)
            {
                var wrong = (string[])targets.Clone();
                wrong[i] = "Assets/GameResource/Fonts";
                Assert.Throws<InvalidDataException>(() => EmberDerivedFontGuard.VerifyTargets(wrong));
            }
        }

        [Test]
        public void DerivedProofRejectsPixelAndOwnershipDrift()
        {
            byte[] pixels = { 0, 1, 2 };
            EmberDerivedFontGuard.VerifyPixels(pixels, pixels.ToArray());
            Assert.Throws<InvalidDataException>(() => EmberDerivedFontGuard.VerifyPixels(pixels, new byte[] { 0, 1, 3 }));
            var texture = new Texture2D(2, 2);
            try
            {
                foreach (var action in new[] { "derived_adapt", "bump", "parent_sync", "save" })
                    Assert.IsFalse(EmberProjectDirtyAssets.ReadOnlyFor(texture, action, "ui-game"));
                Assert.IsFalse(EmberDerivedFontGuard.Owned(true, true, true, false));
                Assert.IsFalse(EmberDerivedFontGuard.Owned(false, true, false, false));
                Assert.IsFalse(EmberDerivedFontGuard.Owned(false, true, true, true));
                Assert.IsTrue(EmberDerivedFontGuard.Owned(false, true, true, false));
            }
            finally { UnityEngine.Object.DestroyImmediate(texture); }
        }

        [Test]
        public void DerivedProofFreezesSourceStageOriginalAndMeta()
        {
            const string path = "Assets/GameResource/Resources/UI/Common/Fonts/DefaultLight/LiberationSans.ttf";
            string origin = EmberProjectSetup.GetTemplateAssetsPath("ui-game");
            string root = Path.GetFullPath("Library/EmberFontGuard-" + Guid.NewGuid().ToString("N"));
            string[] roots = { origin, Path.Combine(root, "stage"), Path.Combine(root, "original") };
            string proof = EmberDerivedFontGuard.VerifyFiles(path, origin);
            Assert.Throws<InvalidDataException>(() => EmberDerivedFontGuard.VerifyFiles(path, Application.dataPath));
            Assert.Throws<InvalidDataException>(() => EmberDerivedFontGuard.VerifyFiles(path, origin, origin));
            Assert.Throws<InvalidDataException>(() => EmberDerivedFontGuard.VerifyFiles("Assets/GameResource/Other/LiberationSans.ttf", origin));
            try
            {
                foreach (string copy in roots.Skip(1))
                {
                    string file = Path.Combine(copy, path.Substring(7));
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    File.Copy(path, file);
                    File.Copy(path + ".meta", file + ".meta");
                }
                Assert.AreEqual(proof, EmberDerivedFontGuard.VerifyFiles(path, roots));
                foreach (string copy in roots.Skip(1))
                foreach (string suffix in new[] { "", ".meta" })
                {
                    string file = Path.Combine(copy, path.Substring(7)) + suffix;
                    File.AppendAllText(file, "drift");
                    Assert.Throws<InvalidDataException>(() => EmberDerivedFontGuard.VerifyFiles(path, roots));
                    File.Delete(file);
                    Assert.Throws<InvalidDataException>(() => EmberDerivedFontGuard.VerifyFiles(path, roots));
                    File.Copy(path + suffix, file);
                }
                Assert.AreEqual(proof, EmberDerivedFontGuard.VerifyFiles(path, roots));
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        [Test]
        public void OnlyCommittedFirstDeploymentAfterRefreshCanIgnoreTransientAtlas()
        {
            var r = new Plans.Receipt { schema = 3, steps = new[] { "Refresh", "Build Settings" }, step = 1 };
            Assert.IsFalse(Plans.AfterRefresh(r));
            r.committed = true;
            Assert.IsTrue(Plans.AfterRefresh(r));
            r.step = 0;
            Assert.IsFalse(Plans.AfterRefresh(r));
            r.step = 1;
            r.schema = 2;
            Assert.IsFalse(Plans.AfterRefresh(r));
        }

        [Test]
        public void SnapshotOnlyActionsKeepImportedFontTextureReadOnlyAndRejectAuthorAssets()
        {
            const string source = "Assets/GameResource/Resources/UI/Common/Fonts/DefaultLight/LiberationSans.ttf";
            string root = "Assets/EmberFontDirtyContract" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", Path.GetFileName(root));
            try
            {
                string path = root + "/Font.ttf";
                Assert.That(AssetDatabase.CopyAsset(source, path), Is.True);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                var font = AssetDatabase.LoadMainAssetAtPath(path);
                var texture = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Texture2D>().Single();
                string bytes = Convert.ToBase64String(File.ReadAllBytes(path));
                string meta = Convert.ToBase64String(File.ReadAllBytes(path + ".meta"));
                EditorUtility.SetDirty(texture);
                Assert.IsTrue(Plans.IsTransientFontAtlas(texture));
                Plans.CheckAssetChange(texture, Plans.AssetPhase.Preview);
                Plans.CheckAssetChange(texture, Plans.AssetPhase.AfterRefresh);
                Assert.Throws<InvalidOperationException>(() => Plans.CheckAssetChange(texture, Plans.AssetPhase.Write));
                Assert.Throws<InvalidOperationException>(() => Plans.CheckAssetChange(texture, Plans.AssetPhase.Resume));
                Assert.IsFalse(Plans.IsTransientFontAtlas(font));
                var type = typeof(EmberProjectOperationService).Assembly.GetType("Ember.Core.Editor.EmberProjectDirtyAssets", true);
                var readOnly = type.GetMethod("ReadOnlyFor", BindingFlags.Static | BindingFlags.NonPublic);
                var describe = type.GetMethod("Describe", BindingFlags.Static | BindingFlags.NonPublic);
                foreach (string action in new[] { "bump", "parent_sync" })
                    Assert.That(readOnly.Invoke(null, new object[] { texture, action, "base" }), Is.EqualTo(true), action);
                string description = (string)describe.Invoke(null, new object[] { texture });
                Assert.That(description, Does.Contain("GlobalObjectId").And.Contain(":pixels:").And.Contain(":backing:").And.Contain(":meta:"));
                Assert.That(EditorUtility.IsDirty(texture), Is.True);
                Assert.That(Convert.ToBase64String(File.ReadAllBytes(path)), Is.EqualTo(bytes));
                Assert.That(Convert.ToBase64String(File.ReadAllBytes(path + ".meta")), Is.EqualTo(meta));
                var importer = AssetImporter.GetAtPath(path);
                EditorUtility.SetDirty(importer);
                Assert.IsFalse(Plans.IsTransientFontAtlas(texture));
                Assert.Throws<InvalidOperationException>(() => Plans.CheckAssetChange(texture, Plans.AssetPhase.Preview));
                Assert.Throws<InvalidOperationException>(() => Plans.CheckAssetChange(texture, Plans.AssetPhase.AfterRefresh));
                EditorUtility.ClearDirty(importer);
                EditorUtility.SetDirty(font);
                Assert.IsFalse(Plans.IsTransientFontAtlas(texture));
                Assert.Throws<InvalidOperationException>(() => Plans.CheckAssetChange(texture, Plans.AssetPhase.Preview));
                Assert.Throws<InvalidOperationException>(() => Plans.CheckAssetChange(texture, Plans.AssetPhase.AfterRefresh));
                foreach (string action in new[] { "bump", "parent_sync" })
                    Assert.That(readOnly.Invoke(null, new object[] { texture, action, "base" }), Is.EqualTo(false), "Author font dirty: " + action);
                var authorTexture = new Texture2D(2, 2);
                try
                {
                    Assert.IsFalse(Plans.IsTransientFontAtlas(authorTexture));
                    foreach (string action in new[] { "bump", "parent_sync" })
                        Assert.That(readOnly.Invoke(null, new object[] { authorTexture, action, "base" }), Is.EqualTo(false), "Author texture: " + action);
                }
                finally { UnityEngine.Object.DestroyImmediate(authorTexture); }
            }
            finally { AssetDatabase.DeleteAsset(root); }
        }
    }
}

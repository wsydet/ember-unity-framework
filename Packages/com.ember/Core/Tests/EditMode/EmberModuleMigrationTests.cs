using System;
using System.IO;
using System.Linq;
using System.Text;
using Ember.Core.Editor;
using NUnit.Framework;

namespace Ember.Core.Fsm.Tests
{
    public sealed class EmberModuleMigrationTests
    {
        private const string Module = "Game/Module/Player";
        private const string Folder = Module + "/Motion";
        private const string Script = "11111111111111111111111111111111";
        private const string DirectoryId = "22222222222222222222222222222222";
        private string root;
        private EmberTemplateBaselineManifest seal, candidate;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), "EmberModuleMigration-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(root, Module));
            seal = new EmberTemplateBaselineManifest { directories = { Module }, hashVersion = 1 };
            candidate = new EmberTemplateBaselineManifest
            {
                directories = { Module, Folder }, hashVersion = 1, treeHash = "actual"
            };
            AddPair(seal, Module, "Walk.cs", Script);
            AddPair(candidate, Folder, "Walk.cs", Script);
            WriteFolder("");
        }

        [TearDown]
        public void TearDown() => Directory.Delete(root, true);

        private static void AddPair(EmberTemplateBaselineManifest manifest, string dir, string name, string id)
        {
            string path = dir + "/" + name;
            manifest.files.Add(new EmberTemplateBaselineFile { path = path, hash = "script", guid = id });
            manifest.files.Add(new EmberTemplateBaselineFile { path = path + ".meta", hash = "meta", guid = id });
        }

        private void WriteFolder(string data)
        {
            var bytes = Encoding.UTF8.GetBytes("fileFormatVersion: 2\nguid: " + DirectoryId +
                "\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData: " + data +
                "\n  assetBundleName: \n  assetBundleVariant: \n");
            string path = Folder + ".meta";
            File.WriteAllBytes(Path.Combine(root, path), bytes);
            candidate.files.RemoveAll(f => f.path == path);
            candidate.files.Add(new EmberTemplateBaselineFile
            {
                path = path, guid = DirectoryId, hash = EmberContentHash.ComputeFile(path, bytes, 1)
            });
        }

        [Test]
        public void ReferenceCorrectionOnlyRestoresMovedNames()
        {
            var input = "链接 ../Player/Motion/Walk.cs、Motion/Run.cs、Walk.cs";
            var bytes = EmberProjectSetup.RestoreScriptReferences(Encoding.UTF8.GetBytes(input),
                new[] { Folder + "/Walk.cs" }, false);
            Assert.AreEqual("链接 ../Player/Walk.cs、Motion/Run.cs、Walk.cs", Encoding.UTF8.GetString(bytes));
        }

        [Test]
        public void TestFixtureCorrectionRequiresQuotedMovedAsset()
        {
            var input = "(root / 'Assets/" + Folder + "').mkdir(parents=True)\n'Assets/" + Folder + "/Walk.cs'\nMotion/Walk.cs";
            var bytes = EmberProjectSetup.RestoreScriptReferences(Encoding.UTF8.GetBytes(input),
                new[] { Folder + "/Walk.cs" }, true);
            Assert.AreEqual("(root / 'Assets/" + Module + "').mkdir(parents=True)\n'Assets/" + Module + "/Walk.cs'\nMotion/Walk.cs",
                Encoding.UTF8.GetString(bytes));
        }

        [Test]
        public void ReferenceCorrectionCannotChangeScriptsOrPaths()
        {
            var comparison = EmberProjectSetup.StructureComparison(candidate);
            EmberProjectSetup.CheckReferenceUpdate(candidate, comparison);
            comparison.files[0].hash = "other";
            Assert.Throws<InvalidDataException>(() => EmberProjectSetup.CheckReferenceUpdate(candidate, comparison));
            Assert.Throws<InvalidDataException>(() => EmberProjectSetup.CheckReferenceUpdate(seal, candidate));
        }

        [Test]
        public void ComparisonCannotReplaceCommitHashOrMoveOriginalPaths()
        {
            var copy = EmberProjectSetup.StructureComparison(candidate);
            EmberModuleMigration.Restore(seal, copy, root);
            copy.treeHash = "sealed";
            Assert.AreEqual("actual", candidate.treeHash);
            Assert.Contains(Folder, candidate.directories);
            Assert.IsTrue(candidate.files.Any(f => f.path == Folder + "/Walk.cs"));
            Assert.IsTrue(copy.files.Any(f => f.path == Module + "/Walk.cs"));
        }

        [Test]
        public void MoveIntoExistingOrdinaryFolderPreservesItsMeta()
        {
            seal.directories.Add(Folder);
            seal.files.Add(candidate.files.Single(f => f.path == Folder + ".meta"));
            EmberModuleMigration.Restore(seal, candidate, root);
            Assert.Contains(Folder, candidate.directories);
            Assert.IsTrue(candidate.files.Any(f => f.path == Folder + ".meta"));
        }

        [Test]
        public void RestoreProjectsPairsAndPreservesOtherChanges()
        {
            const string second = "33333333333333333333333333333333";
            AddPair(seal, Module, "Run.cs", second);
            AddPair(candidate, Folder, "Run.cs", second);
            candidate.files.Add(new EmberTemplateBaselineFile { path = "Other.txt", hash = "changed" });
            var files = candidate.files;
            var directories = candidate.directories;
            EmberModuleMigration.Restore(seal, candidate, root);
            Assert.AreSame(files, candidate.files);
            Assert.AreSame(directories, candidate.directories);
            CollectionAssert.AreEqual(new[] { Module }, directories);
            CollectionAssert.AreEqual(new[] { Module + "/Run.cs", Module + "/Run.cs.meta",
                Module + "/Walk.cs", Module + "/Walk.cs.meta", "Other.txt" }, files.Select(f => f.path));
            Assert.AreEqual("changed", files.Last().hash);
            Assert.AreEqual("actual", candidate.treeHash);
            Assert.IsTrue(File.Exists(Path.Combine(root, Folder + ".meta")));
        }

        [Test]
        public void NoMoveLeavesUnrelatedDifferencesUntouched()
        {
            candidate.files.Reverse();
            AddPair(candidate, Module, "Walk.cs", Script);
            var original = candidate.files.ToArray();
            EmberModuleMigration.Restore(seal, candidate, null);
            CollectionAssert.AreEqual(original, candidate.files);
            Assert.Contains(Folder, candidate.directories);
        }

        [TestCase("Editor")]
        [TestCase("tEsTs")]
        [TestCase("Resources")]
        [TestCase("Plugins")]
        [TestCase(".Hidden")]
        [TestCase("Disabled~")]
        public void RejectsSpecialFolder(string name)
        {
            candidate.directories[1] = Module + "/" + name;
            foreach (var file in candidate.files) file.path = file.path.Replace(Folder, candidate.directories[1]);
            Reject();
        }

        [TestCase("script")]
        [TestCase("meta")]
        [TestCase("guid")]
        [TestCase("missing")]
        [TestCase("existing")]
        [TestCase("nested")]
        [TestCase("extra")]
        [TestCase("folder")]
        [TestCase("collision")]
        [TestCase("asmdef")]
        [TestCase("asmref")]
        public void RejectsUnsafeMoveWithoutPartialChanges(string change)
        {
            switch (change)
            {
                case "script": candidate.files[0].hash = "changed"; break;
                case "meta": candidate.files[1].hash = "changed"; break;
                case "guid": candidate.files[1].guid = DirectoryId; break;
                case "missing": candidate.files.RemoveAt(1); break;
                case "existing": seal.directories.Add(Folder); break;
                case "nested": candidate.directories.Add(Folder + "/Child"); break;
                case "extra": AddPair(candidate, Folder, "New.cs", Guid.NewGuid().ToString("N")); break;
                case "folder": WriteFolder("custom"); break;
                case "collision": AddPair(candidate, Module, "New.cs", DirectoryId); break;
                case "asmdef":
                case "asmref": AddPair(candidate, Module, "Player." + change, Guid.NewGuid().ToString("N")); break;
            }
            Reject();
        }

        private void Reject()
        {
            var paths = candidate.files.Select(f => f.path).ToArray();
            var directories = candidate.directories.ToArray();
            Assert.Throws<InvalidDataException>(() => EmberModuleMigration.Restore(seal, candidate, root));
            CollectionAssert.AreEqual(paths, candidate.files.Select(f => f.path));
            CollectionAssert.AreEqual(directories, candidate.directories);
        }
    }
}

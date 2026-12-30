using System;
using System.Collections.Generic;
using System.Reflection;
using Ember.Core;
using Ember.Core.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Ember.UI.Tests
{
    public class EmberSceneQuickOpenerEditTests
    {
        #region 内部参数

        private const BindingFlags PRIVATE_INSTANCE = BindingFlags.Instance | BindingFlags.NonPublic;
        private string _folder;
        private string _scenePath;
        private EmberSceneMapping _mapping;
        private EmberSceneQuickOpener _window;

        #endregion

        #region 内部方法

        private static EmberSceneField AssetOnlyField(string path)
        {
            // Reproduce a loaded SO: serialized asset reference exists, nonserialized name is empty.
            object field = new EmberSceneField();
            typeof(EmberSceneField).GetField("_sceneAsset", PRIVATE_INSTANCE)
                .SetValue(field, AssetDatabase.LoadAssetAtPath<SceneAsset>(path));
            return (EmberSceneField)field;
        }

        private object Invoke(string name, params object[] arguments)
            => typeof(EmberSceneQuickOpener).GetMethod(name, PRIVATE_INSTANCE).Invoke(_window, arguments);

        private string Resolve(EmberSceneField field)
            => (string)typeof(EmberSceneQuickOpener)
                .GetMethod("ResolveScenePath", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { field });

        private T Get<T>(string name)
            => (T)typeof(EmberSceneQuickOpener).GetField(name, PRIVATE_INSTANCE).GetValue(_window);

        #endregion

        #region 外部方法

        [SetUp]
        public void SetUp()
        {
            string name = "__EmberSceneQuickOpenerTests_" + Guid.NewGuid().ToString("N");
            // Templates~ is outside the AssetDatabase. Import only a private copy without its meta.
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(GetType().Assembly);
            Assert.IsNotNull(package);
            string source = System.IO.Path.Combine(package.resolvedPath,
                "Templates~/base/Assets/Game/Scenes/FrameworkScene.unity");
            Assert.IsTrue(System.IO.File.Exists(source), source);
            string guid = AssetDatabase.CreateFolder("Assets", name);
            Assert.IsNotEmpty(guid);
            _folder = AssetDatabase.GUIDToAssetPath(guid);
            Assert.AreEqual("Assets/" + name, _folder);
            _scenePath = _folder + "/" + name + ".unity";
            try
            {
                System.IO.File.Copy(source, _scenePath);
                AssetDatabase.ImportAsset(_scenePath, ImportAssetOptions.ForceSynchronousImport);
                Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<SceneAsset>(_scenePath));
            }
            catch
            {
                TearDown();
                throw;
            }
            _mapping = ScriptableObject.CreateInstance<EmberSceneMapping>();
            _mapping.frameworkScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(_scenePath);
            _mapping.entries.Add(new StateSceneEntry("MainState", AssetOnlyField(_scenePath)));
            _window = ScriptableObject.CreateInstance<EmberSceneQuickOpener>();
            Invoke("UpdateMapping", _mapping);
        }

        [TearDown]
        public void TearDown()
        {
            if (_window) Object.DestroyImmediate(_window);
            if (_mapping) Object.DestroyImmediate(_mapping);
            if (!string.IsNullOrEmpty(_folder)) AssetDatabase.DeleteAsset(_folder);
        }

        [Test]
        public void Refresh_AssetReferenceWithEmptyNameCanOpenWithoutInspectingSO()
        {
            Assert.IsFalse(_mapping.entries[0].sceneField.HasValue, "Reproduce the missing name cache.");
            Invoke("UpdateMapping", _mapping);
            Assert.AreEqual(_scenePath, Resolve(_mapping.entries[0].sceneField));
            Assert.IsTrue((bool)Invoke("CanOpen"));
            Assert.IsFalse(_mapping.entries[0].sceneField.HasValue,
                "Opening eligibility must not rely on warming the name cache.");
        }

        [Test]
        public void Resolution_UsesBoundAssetAfterRenameAndRejectsAmbiguousNames()
        {
            var field = AssetOnlyField(_scenePath);
            string originalName = System.IO.Path.GetFileNameWithoutExtension(_scenePath);
            AssetDatabase.CreateFolder(_folder, "Duplicate");
            Assert.IsTrue(AssetDatabase.CopyAsset(_scenePath, _folder + "/Duplicate/" + originalName + ".unity"));
            Assert.AreEqual(_scenePath, Resolve(field));
            Assert.IsNull(Resolve(new EmberSceneField(originalName)), "Name-only references must not pick an arbitrary duplicate.");
            Assert.IsEmpty(AssetDatabase.RenameAsset(_scenePath, "Renamed"));
            Assert.AreEqual(_folder + "/Renamed.unity", Resolve(field));
            Assert.AreEqual(_folder + "/Duplicate/" + originalName + ".unity", Resolve(new EmberSceneField(originalName)));
        }

        [Test]
        public void Refresh_ReorderPreservesSelectionAndMissingMappingClearsLists()
        {
            _mapping.entries.Add(new StateSceneEntry("GameplayState", AssetOnlyField(_scenePath)));
            _mapping.entries.Add(new StateSceneEntry("SettingsState", AssetOnlyField(_scenePath)));
            Invoke("UpdateMapping", _mapping);
            typeof(EmberSceneQuickOpener).GetField("_mainIndex", PRIVATE_INSTANCE).SetValue(_window, 1);
            Get<List<bool>>("_overlayToggles")[0] = true;
            _mapping.entries.Reverse();
            Invoke("UpdateMapping", _mapping);
            Assert.AreEqual("Mapping · GameplayState", Get<List<StateSceneEntry>>("_mainStates")[Get<int>("_mainIndex")].stateName);
            Assert.IsTrue(Get<List<bool>>("_overlayToggles")[0]);
            _mapping.entries.RemoveAll(e => e.stateName == "GameplayState");
            Invoke("UpdateMapping", _mapping);
            Assert.AreEqual(-1, Get<int>("_mainIndex"));
            Assert.IsFalse((bool)Invoke("CanOpen"));
            Invoke("UpdateMapping", new object[] { null });
            Assert.IsEmpty(Get<List<StateSceneEntry>>("_mainStates"));
            Assert.IsEmpty(Get<List<bool>>("_overlayToggles"));
            Assert.IsFalse((bool)Invoke("CanOpen"));
        }

        [Test]
        public void UnrelatedUndo_LeavesDirtyTargetOffDisk()
        {
            string path = _folder + "/Undo.anim";
            var clip = new AnimationClip();
            AssetDatabase.CreateAsset(clip, path);
            AssetDatabase.SaveAssetIfDirty(clip);
            string Hash() => Hash128.Compute(System.IO.File.ReadAllText(path)).ToString();
            string before = Hash();
            clip.frameRate = 47;
            EditorUtility.SetDirty(clip);
            Assert.IsTrue(EditorUtility.IsDirty(clip));
            var save = typeof(EmberSceneModeService).GetMethod("SaveUndoTarget", BindingFlags.Static | BindingFlags.NonPublic);
            string expected = Hash128.Compute(EditorJsonUtility.ToJson(clip)).ToString();
            Assert.IsFalse((bool)save.Invoke(null, new object[] { clip, "", false }));
            Assert.IsFalse((bool)save.Invoke(null, new object[] { clip, "unrelated", false }));
            Assert.IsFalse((bool)save.Invoke(null, new object[] { clip, expected, true }));
            string after = Hash();
            Assert.IsTrue(EditorUtility.IsDirty(clip) && before == after,
                $"dirty=true → {EditorUtility.IsDirty(clip)}, disk={before} → {after}");
            Assert.IsTrue((bool)save.Invoke(null, new object[] { clip, expected, false }));
            Assert.AreNotEqual(before, Hash());
            Assert.IsFalse(EditorUtility.IsDirty(clip));
            TestContext.WriteLine($"unrelated={before} → {after}, matched={Hash()}");
        }

        [Test]
        public void PreviewAndStaleSignature_DoNotCommit()
        {
            string context = EmberSceneModeService.Context();
            var original = EmberSceneModeService.Resolve();
            var preview = EmberSceneModeService.Resolve(EmberSceneMode.Production);
            Assert.IsTrue(preview.Preview);
            Assert.Throws<InvalidOperationException>(() => preview.Check());
            Assert.IsFalse(EmberSceneModeService.TrySetMode("invalid-test-signature", EmberSceneMode.Example, out _));
            Assert.AreEqual(original.Signature, EmberSceneModeService.Resolve().Signature);
            Assert.AreEqual(context, EmberSceneModeService.Context());
        }

        [TestCase(0, false, false, false, true)]
        [TestCase(0, true, false, false, false)]
        [TestCase(0, false, true, false, false)]
        [TestCase(1, false, true, false, true)]
        [TestCase(1, false, false, false, true)]
        [TestCase(1, true, false, false, false)]
        [TestCase(1, false, true, true, false)]
        [TestCase(1, false, false, true, false)]
        [TestCase(2, false, false, false, false)]
        public void MappingPreflight_RejectsBusyDirtyOccupiedAndAmbiguous(
            int count, bool busy, bool occupied, bool dirty, bool allowed)
        {
            var check = typeof(EmberSceneMappingCreator).GetMethod("CheckTarget", BindingFlags.Static | BindingFlags.NonPublic);
            var reason = check.Invoke(null, new object[] { new string[count], busy, occupied, dirty });
            Assert.AreEqual(allowed, reason == null);
        }

        [Test]
        public void MappingMerge_PreservesCustomShortcutAndStartup()
        {
            var custom = new StateSceneEntry("CustomShortcut", AssetOnlyField(_scenePath));
            _mapping.entries.Add(custom);
            var merge = typeof(EmberSceneMapping).GetMethod("MergeNewStates", PRIVATE_INSTANCE);
            merge.Invoke(_mapping, new object[] { false });
            Assert.Contains(custom, _mapping.entries);
            Assert.AreEqual(_scenePath, AssetDatabase.GetAssetPath(_mapping.frameworkScene));
            Assert.AreEqual(_scenePath, Resolve(custom.sceneField));
        }

        [Test]
        public void ScanNotification_RefreshesBothOpenWindowsAndDetachesOnDisable()
        {
            var second = ScriptableObject.CreateInstance<EmberSceneQuickOpener>();
            try
            {
                var dirty = typeof(EmberSceneQuickOpener).GetField("_dirty", PRIVATE_INSTANCE);
                var scan = typeof(EmberSceneMapping).GetMethod("NotifyScan", BindingFlags.Static | BindingFlags.NonPublic);
                dirty.SetValue(_window, false);
                dirty.SetValue(second, false);
                scan.Invoke(null, null);
                Assert.IsTrue((bool)dirty.GetValue(_window));
                Assert.IsTrue((bool)dirty.GetValue(second));
                Invoke("OnDisable");
                dirty.SetValue(_window, false);
                dirty.SetValue(second, false);
                scan.Invoke(null, null);
                Assert.IsFalse((bool)dirty.GetValue(_window));
                Assert.IsTrue((bool)dirty.GetValue(second));
            }
            finally { Object.DestroyImmediate(second); }
        }

        [Test]
        public void Conflict_DoesNotFallBackToMapping()
        {
            typeof(EmberSceneQuickOpener).GetField("_result", PRIVATE_INSTANCE).SetValue(_window,
                new EmberSceneModeService.Result { State = SceneModeState.Conflict });
            Invoke("UpdateMapping", _mapping);
            Assert.IsEmpty(Get<List<StateSceneEntry>>("_mainStates"));
            Assert.IsFalse((bool)Invoke("CanOpen"));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Confirmation_CancelOrDriftLeavesScenesAlone(bool drift)
        {
            int reads = 0;
            var before = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            Invoke("OpenChecked", (Func<bool>)(() => drift), (Action)(() =>
            {
                if (++reads == 2) Invoke("UpdateMapping", new object[] { null });
            }));
            Assert.AreEqual(drift ? 2 : 1, reads);
            Assert.AreEqual(before, UnityEngine.SceneManagement.SceneManager.GetActiveScene());
            Assert.IsFalse(Get<bool>("_opening"));
        }

        [Test]
        public void Preview_RoundTripKeepsRolePopupAndSharedDottedId()
        {
            var proof = new EmberSceneProof
            {
                Example = EmberSettingsPresentation.Popup,
                Entries = new[]
                {
                    ("Startup", "a", _scenePath),
                    ("Example.Main", "b", _scenePath), ("Example.Gameplay", "c", _scenePath),
                    ("Example.Settings", "d", _scenePath), ("Shared.Auxiliary.Map.A", "e", _scenePath),
                    ("Production.Main", "f", _scenePath), ("Production.Gameplay", "g", _scenePath),
                    ("Production.Settings", "h", _scenePath), ("Production.Gameplay.Special", "i", _scenePath)
                }
            };
            typeof(EmberSceneQuickOpener).GetField("_result", PRIVATE_INSTANCE).SetValue(_window,
                new EmberSceneModeService.Result { State = SceneModeState.Ready, Proof = proof });
            var main = Get<List<StateSceneEntry>>("_mainStates");
            main.Clear();
            Invoke("UpdateMapping", new object[] { null });
            typeof(EmberSceneQuickOpener).GetField("_mainIndex", PRIVATE_INSTANCE).SetValue(_window, 1);
            var overlays = Get<List<bool>>("_overlayToggles");
            overlays[0] = overlays[1] = true;
            foreach (var mode in new[] { EmberSceneMode.Production, EmberSceneMode.Example })
            {
                typeof(EmberSceneQuickOpener).GetField("_pin", PRIVATE_INSTANCE).SetValue(_window, mode);
                Invoke("UpdateMapping", new object[] { null });
                Assert.AreEqual(mode == EmberSceneMode.Example ? 2 : 3, main.Count);
                Assert.AreEqual("Gameplay", main[Get<int>("_mainIndex")].stateName);
                CollectionAssert.AreEquivalent(new[] { "Settings", "Extra · Map.A" },
                    Get<List<StateSceneEntry>>("_overlayStates").ConvertAll(entry => entry.stateName));
                CollectionAssert.AreEqual(new[] { true, true }, overlays);
                Assert.AreEqual(EmberSceneMode.Example, proof.Mode);
                Assert.AreEqual(1, ((string[])Invoke("Targets")).Length);
            }
            Assert.IsFalse(EmberSceneMapping.IsShortcut(proof, "Map.AState", _scenePath));
        }

        [Test]
        public void MissingSelectedOverlayBlocksOpeningBeforeSceneSwitch()
        {
            _mapping.entries.Add(new StateSceneEntry("SettingsState", EmberSceneField.None));
            Invoke("UpdateMapping", _mapping);
            Assert.IsTrue((bool)Invoke("CanOpen"));
            Get<List<bool>>("_overlayToggles")[0] = true;
            Assert.IsFalse((bool)Invoke("CanOpen"));
        }

        #endregion
    }
}

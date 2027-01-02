using System.IO;
using System.Text;
using Ember.Core.Editor;
using NUnit.Framework;

namespace Ember.Core.Fsm.Tests
{
    public sealed class EmberHierarchyMigrationTests
    {
        private const string Source = "%YAML 1.1\n--- !u!1 &7\nGameObject:\n  m_Name: 地面 Floor\n" +
            "--- !u!1001 &42\nPrefabInstance:\n    - propertyPath: m_Name\n      value: Player\n";
        private const string Roots = "--- !u!1660057539 &99\nSceneRoots:\n  m_Roots:\n  - {fileID: 8}";
        private const string Entry = "  - {fileID: 810201020000000002}";

        [TestCase("\n", "", "")]
        [TestCase("\r\n", "\uFEFF", "\n")]
        [TestCase("\n", "\uFEFF", "\n\n")]
        [TestCase("\r\n", "", "")]
        public void RestoresExactBytes(string newline, string bom, string ending)
        {
            var before = bom + Source + Roots + ending;
            var after = bom + Source + Block + Roots + ending +
                        (ending == "" ? "\n" + Entry : Entry + "\n");
            CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(before.Replace("\n", newline)),
                EmberHierarchyMigration.Original(Encoding.UTF8.GetBytes(after.Replace("\n", newline))));
        }

        [TestCase("EditorOnly", "Untagged")]
        [TestCase("!u!114", "!u!115")]
        [TestCase("848a8551", "848a8552")]
        [TestCase("m_IsActive: 1", "m_IsActive: 1\n  extra: 0")]
        [TestCase("IconTexture: {fileID: 0}", "IconTexture: {fileID: 7}")]
        [TestCase("GameObject: {fileID: 7}", "GameObject: {fileID: 8}")]
        [TestCase("Name: Player", "Name: Enemy")]
        [TestCase("Ordinal: 1", "Ordinal: 0")]
        [TestCase("IconType: 193000", "IconType: 0")]
        [TestCase("Type: 1\n", "Type: 2\n")]
        [TestCase("SceneRoots:", "SceneRoots:\n  extra: {fileID: 810201020000000001}")]
        [TestCase(Entry, Entry + "\n" + Entry)]
        [TestCase(Entry, Entry + "\n# extra")]
        public void RejectsUnexpectedDelta(string from, string to)
        {
            var scene = Source + Block + Roots + "\n" + Entry;
            StringAssert.Contains(from, scene);
            Assert.Throws<InvalidDataException>(() =>
                EmberHierarchyMigration.Original(Encoding.UTF8.GetBytes(scene.Replace(from, to))));
        }

        private static readonly string Block = string.Join("\n", new[]
        {
            "--- !u!1 &810201020000000001",
            "GameObject:",
            "  m_ObjectHideFlags: 0",
            "  m_CorrespondingSourceObject: {fileID: 0}",
            "  m_PrefabInstance: {fileID: 0}",
            "  m_PrefabAsset: {fileID: 0}",
            "  serializedVersion: 6",
            "  m_Component:",
            "  - component: {fileID: 810201020000000002}",
            "  - component: {fileID: 810201020000000003}",
            "  m_Layer: 0",
            "  m_Name: RainbowHierarchyRuleset",
            "  m_TagString: EditorOnly",
            "  m_Icon: {fileID: 0}",
            "  m_NavMeshLayer: 0",
            "  m_StaticEditorFlags: 0",
            "  m_IsActive: 1",
            "--- !u!4 &810201020000000002",
            "Transform:",
            "  m_ObjectHideFlags: 0",
            "  m_CorrespondingSourceObject: {fileID: 0}",
            "  m_PrefabInstance: {fileID: 0}",
            "  m_PrefabAsset: {fileID: 0}",
            "  m_GameObject: {fileID: 810201020000000001}",
            "  serializedVersion: 2",
            "  m_LocalRotation: {x: 0, y: 0, z: 0, w: 1}",
            "  m_LocalPosition: {x: 0, y: 0, z: 0}",
            "  m_LocalScale: {x: 1, y: 1, z: 1}",
            "  m_ConstrainProportionsScale: 0",
            "  m_Children: []",
            "  m_Father: {fileID: 0}",
            "  m_LocalEulerAnglesHint: {x: 0, y: 0, z: 0}",
            "--- !u!114 &810201020000000003",
            "MonoBehaviour:",
            "  m_ObjectHideFlags: 0",
            "  m_CorrespondingSourceObject: {fileID: 0}",
            "  m_PrefabInstance: {fileID: 0}",
            "  m_PrefabAsset: {fileID: 0}",
            "  m_GameObject: {fileID: 810201020000000001}",
            "  m_Enabled: 1",
            "  m_EditorHideFlags: 0",
            "  m_Script: {fileID: 11500000, guid: 848a85510b808ee4994e553f35ca73bd, type: 3}",
            "  m_Name:",
            "  m_EditorClassIdentifier:",
            "  Rules:",
            "  - Type: 1",
            "    Name: Player",
            "    GameObject: {fileID: 0}",
            "    Ordinal: 0",
            "    Priority: 0",
            "    IconType: 15000",
            "    IconTexture: {fileID: 0}",
            "    IsIconRecursive: 0",
            "    BackgroundType: 0",
            "    BackgroundTexture: {fileID: 0}",
            "    IsBackgroundRecursive: 0",
            "    IsHidden: 0",
            "  - Type: 0",
            "    Name: ''",
            "    GameObject: {fileID: 7}",
            "    Ordinal: 1",
            "    Priority: 0",
            "    IconType: 193000",
            "    IconTexture: {fileID: 0}",
            "    IsIconRecursive: 0",
            "    BackgroundType: 0",
            "    BackgroundTexture: {fileID: 0}",
            "    IsBackgroundRecursive: 0",
            "    IsHidden: 0",
            ""
        });
    }
}

using System.IO;
using System.Linq;
using Ember.Core.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Ember.UI.Tests
{
    public sealed class EmberFullDeploymentGlobalEditTests
    {
        const string FilePath = "ProjectSettings/EditorBuildSettings.asset";

        // 用两个隔离的 Unity 序列化副本分别模拟当前内存和未落盘的来源，不改项目设置。
        static void WithCopies(System.Action<EditorBuildSettings, EditorBuildSettings> inspect)
        {
            var original = File.ReadAllBytes(FilePath);
            var originalRows = EmberSceneModeService.Rows(EditorBuildSettings.globalScenes);
            var live = Resources.FindObjectsOfTypeAll<EditorBuildSettings>()
                .Single(o => EditorUtility.IsPersistent(o) && AssetDatabase.GetAssetPath(o) == FilePath);
            EmberBuildSceneRegistry.GuidTicket.WithGlobalMirror(live, original, current =>
                EmberBuildSceneRegistry.GuidTicket.WithGlobalMirror(live, original, disk =>
                {
                    inspect(current, disk);
                    return true;
                }));
            CollectionAssert.AreEqual(original, File.ReadAllBytes(FilePath));
            Assert.AreEqual(originalRows, EmberSceneModeService.Rows(EditorBuildSettings.globalScenes));
        }

        static EditorBuildSettingsScene Row(string name, char id, bool enabled) =>
            JsonUtility.FromJson<EditorBuildSettingsScene>("{\"m_enabled\":" + (enabled ? "true" : "false") +
                ",\"m_path\":\"Assets/" + name + ".unity\",\"m_guid\":\"" + new string(id, 32) + "\"}");

        static void WriteRows(EditorBuildSettings copy, params EditorBuildSettingsScene[] rows)
        {
            Assert.IsFalse(EditorUtility.IsPersistent(copy));
            using var serialized = new SerializedObject(copy);
            var scenes = serialized.FindProperty("m_Scenes");
            scenes.arraySize = rows.Length;
            for (int i = 0; i < rows.Length; i++)
            {
                var item = scenes.GetArrayElementAtIndex(i);
                item.FindPropertyRelative("enabled").boolValue = rows[i].enabled;
                item.FindPropertyRelative("path").stringValue = rows[i].path;
                item.FindPropertyRelative("guid").guidValue = rows[i].guid;
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        [Test]
        public void UnsavedEnableChangeProjectsIntoMirrorOnly()
        {
            WithCopies((current, disk) =>
            {
                var rows = new[] { Row("External", '1', false) };
                WriteRows(current, rows);
                WriteRows(disk, Row("External", '1', true));
                Assert.IsTrue(EmberBuildSceneRegistry.ReviewGlobalMirror(current, disk, rows));
                Assert.IsFalse(EmberBuildSceneRegistry.ReviewGlobalMirror(current, disk, rows));
                Assert.AreEqual(EditorJsonUtility.ToJson(current), EditorJsonUtility.ToJson(disk));
            });
        }

        [Test]
        public void IdentityOrderAndConcurrentMemoryChangesBlockProjection()
        {
            WithCopies((current, disk) =>
            {
                var rows = new[] { Row("First", '1', false), Row("Second", '2', true) };
                WriteRows(current, rows);
                void Reject(params EditorBuildSettingsScene[] other)
                {
                    WriteRows(disk, other);
                    Assert.Throws<IOException>(() => EmberBuildSceneRegistry.ReviewGlobalMirror(current, disk, rows));
                }
                Reject(rows[1], rows[0]);
                Reject(rows[0]);
                Reject(Row("Other", '1', false), rows[1]);
                Reject(Row("First", '3', false), rows[1]);
                WriteRows(current, Row("First", '1', true), rows[1]);
                Reject(rows);
            });
        }
    }
}

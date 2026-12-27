using System;
using System.IO;
using System.Linq;
using Ember.Table.Editor;
using Ember.UIExtension;
using Ember.UIExtension.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Ember.UI.Tests
{
    // 只测构建前的内容比较，不创建磁盘资产或调用全局保存。
    public sealed class EmberLocalizationBuildEditTests
    {
        [Test]
        public void CleanMatchingTableMaySkipSaveUntilContentOrReviewChanges()
        {
            var source = ScriptableObject.CreateInstance<EmberLocalizationSource>();
            var table = ScriptableObject.CreateInstance<EmberLocalizationTable>();
            var definition = ScriptableObject.CreateInstance<EmberTableDefinition>();
            try
            {
                var document = EmberTableSourceDocument.Parse("text.csv", "key,zh_Hans,en\na,你好,Hello\n");
                source.TableId = table.TableId = "test";
                source.Languages = new[] { "zh_Hans", "en" };
                table.Languages = source.Languages.ToArray();
                var review = new EmberLocalizationSource.Review { Key = "a", SourceText = "你好" };
                source.Reviews.Add(review);
                var entry = new EmberLocalizationTable.Entry { Key = "a", Values = new[] { "你好", "Hello" } };
                table.Entries = new[] { entry };
                var method = typeof(EmberLocalizationEditorService).Assembly
                    .GetType("Ember.UIExtension.Editor.EmberLocalizationBuildProcessor", true)
                    .GetMethod("CanSkipSave", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                bool Skip() => (bool)method.Invoke(null, new object[] { source, document });

                // CreateInstance 会标脏。只对本用例新建的非持久对象建立干净基线。
                Assert.IsFalse(EditorUtility.IsPersistent(source) || EditorUtility.IsPersistent(table));
                EditorUtility.ClearDirty(source);
                EditorUtility.ClearDirty(table);
                Assert.IsFalse(Skip(), "缺少产物");
                source.Output = table;
                Assert.IsTrue(Skip());
                source.Definition = definition;
                Assert.IsFalse(Skip(), "关联二进制");
                source.Definition = null;
                entry.Values[1] = "old";
                Assert.IsFalse(Skip(), "译文过时");
                entry.Values[1] = "Hello";
                Array.Reverse(table.Languages);
                Assert.IsFalse(Skip(), "语言顺序");
                Array.Reverse(table.Languages);
                review.SourceText = "旧文";
                Assert.IsFalse(Skip(), "复核记录过时");
                review.SourceText = "你好";
                review.Pending = true;
                Assert.IsFalse(Skip(), "待复核");
                review.Pending = false;
                document.Rows[0].Values[2] = entry.Values[1] = "Hi";
                Assert.IsFalse(Skip(), "源表未保存");
                document.Rows[0].Values[2] = entry.Values[1] = "Hello";
                Assert.IsTrue(Skip());
                EditorUtility.SetDirty(table);
                Assert.IsFalse(Skip(), "产物未保存");
                EditorUtility.ClearDirty(table);
                Assert.IsTrue(Skip());
                EditorUtility.SetDirty(source);
                Assert.IsFalse(Skip(), "注册未保存");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(definition);
                UnityEngine.Object.DestroyImmediate(table);
                UnityEngine.Object.DestroyImmediate(source);
            }
        }
    }

    public sealed class EmberLocalizationSourceEditTests
    {
        private string _root, _id, _path, _outputPath;
        private EmberLocalizationSource _source;

        [SetUp]
        public void SetUp()
        {
            _id = "test_" + Guid.NewGuid().ToString("N");
            _root = "Assets/__" + _id;
            Directory.CreateDirectory(_root);
            _path = _root + "/text.etable.csv";
            _outputPath = EmberLocalizationEditorService.OUTPUT_ROOT + "/" + _id + ".asset";
            File.WriteAllText(_path, "key,zh_Hans,zh_Hant,ja,en\n" + _id + ".hello,你好,,,Hello\n");
            AssetDatabase.Refresh();
            _source = ScriptableObject.CreateInstance<EmberLocalizationSource>();
            _source.TableId = _id; _source.DisplayName = "测试文案";
            _source.Source = AssetDatabase.LoadAssetAtPath<TextAsset>(_path);
            AssetDatabase.CreateAsset(_source, _root + "/Source.asset");
        }
        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(_root); AssetDatabase.DeleteAsset(_outputPath);
            EmberLocalization.Reload();
        }
        [Test]
        public void SaveUpdatesRuntimeAndMarksChangedSourceForReview()
        {
            var document = EmberTableSourceDocument.Load(_path);
            EmberLocalizationEditorService.Save(_source, document);
            Assert.IsFalse(document.Dirty);
            Assert.AreEqual("Hello", _source.Output.Entries[0].Values[3]);
            Assert.IsFalse(_source.Reviews[0].Pending);
            document.Rows[0].Values[1] = "你好，世界";
            EmberLocalizationEditorService.Save(_source, document);
            Assert.IsTrue(_source.Reviews[0].Pending);
            Assert.AreEqual("你好，世界", _source.Output.Entries[0].Values[0]);
            Assert.AreEqual("你好，世界", EmberTableSourceDocument.Load(_path).Rows[0].Values[1]);
        }
        [Test]
        public void FailedTableBakeRestoresSourceAndKeepsDraft()
        {
            var definition = ScriptableObject.CreateInstance<EmberTableDefinition>();
            AssetDatabase.CreateAsset(definition, _root + "/InvalidDefinition.asset");
            var serialized = new SerializedObject(definition);
            serialized.FindProperty("_source").objectReferenceValue = _source.Source;
            serialized.FindProperty("_tableId").stringValue = _id;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            _source.Definition = definition;
            string original = File.ReadAllText(_path);
            var document = EmberTableSourceDocument.Load(_path);
            document.Rows[0].Values[1] = "不应写入";
            Assert.Throws<InvalidOperationException>(() => EmberLocalizationEditorService.Save(_source, document));
            Assert.AreEqual(original, File.ReadAllText(_path));
            Assert.IsTrue(document.Dirty);
            Assert.IsFalse(File.Exists(_outputPath));
        }
        [Test]
        public void DuplicateAcrossRegisteredTablesDoesNotWriteSource()
        {
            var other = EmberLocalizationEditorService.Sources().First(s => s != _source);
            var otherDocument = EmberTableSourceDocument.Load(other.SourcePath);
            var document = EmberTableSourceDocument.Load(_path);
            document.Rows[0].Values[0] = otherDocument.Get(otherDocument.Rows[0], other.KeyColumn);
            string original = File.ReadAllText(_path);
            Assert.Throws<InvalidOperationException>(() => EmberLocalizationEditorService.Save(_source, document));
            Assert.AreEqual(original, File.ReadAllText(_path));
        }
        [Test]
        public void WindowStartsCleanAndRetainsDraftThroughSerialization()
        {
            var window = ScriptableObject.CreateInstance<EmberLocalizationWindow>();
            try
            {
                Assert.IsFalse(window.hasUnsavedChanges);
                var field = typeof(EmberSourceEditorWindow).GetField("Document", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var document = EmberTableSourceDocument.Load(_path);
                field.SetValue(window, document);
                document.Rows[0].Values[1] = "未保存草稿";
                string serialized = EditorJsonUtility.ToJson(window);
                field.SetValue(window, null);
                EditorJsonUtility.FromJsonOverwrite(serialized, window);
                var restored = (EmberTableSourceDocument)field.GetValue(window);
                Assert.IsTrue(restored.Dirty);
                Assert.AreEqual("未保存草稿", restored.Rows[0].Values[1]);
            }
            finally { UnityEngine.Object.DestroyImmediate(window); }
        }

        [Test]
        public void ExternalSourceUsesSharedMappingPreservesReviewsAndBuildsRuntimeAsset()
        {
            const string root = ".utmp/localization 外部";
            string configPath = EmberTableSourceFiles.CONFIG_PATH;
            byte[] config = File.Exists(configPath) ? File.ReadAllBytes(configPath) : null;
            var settings = EmberTableSourceFiles.ReadConfiguration();
            try
            {
                settings.allowedRoots = (settings.allowedRoots ?? Array.Empty<string>()).Concat(new[] { root }).ToArray();
                settings.bindings = (settings.bindings ?? Array.Empty<EmberTableSourceFiles.Binding>()).Concat(new[] {
                    new EmberTableSourceFiles.Binding { tableId = _id, path = root + "/" + _id + ".tsv" }
                }).ToArray();
                Directory.CreateDirectory(root);
                File.WriteAllText(configPath, JsonUtility.ToJson(settings));
                string path = _source.SourcePath;
                File.WriteAllText(path, "key\tzh_Hans\tzh_Hant\tja\ten\n" + _id + ".hello\t你好\t\t\tHello\n");
                var document = EmberTableSourceDocument.Load(path);
                EmberLocalizationEditorService.Save(_source, document);
                document.Rows[0].Values[1] = "外部更新";
                EmberLocalizationEditorService.Save(_source, document);
                Assert.That(_source.Reviews[0].Pending, Is.True);
                Assert.That(_source.Output.Entries[0].Values[0], Is.EqualTo("外部更新"));
                Assert.That(File.ReadAllText(_path), Does.Contain("你好"));
                Assert.That(EmberLocalizationEditorService.Register(_id, "测试文案", path), Is.SameAs(_source));
            }
            finally
            {
                if (config == null) File.Delete(configPath); else File.WriteAllBytes(configPath, config);
                string file = root + "/" + _id + ".tsv";
                if (File.Exists(file)) File.Delete(file);
            }
        }
    }
}

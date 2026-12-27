using Ember.Table.Editor;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace Ember.UIExtension.Editor
{
    /// <summary>构建前从源表更新文案，避免外部编辑 CSV 后打包陈旧文案。</summary>
    internal sealed class EmberLocalizationBuildProcessor : IPreprocessBuildWithReport
    {
        #region 内部方法
        // 关联 Definition 还需要烘焙二进制，不能仅凭文案一致跳过。
        private static bool CanSkipSave(EmberLocalizationSource source, EmberTableSourceDocument document)
        {
            var output = source.Output;
            if (source.Definition || !output || EditorUtility.IsDirty(source) || EditorUtility.IsDirty(output) ||
                (source.Source && EditorUtility.IsDirty(source.Source)) || document.Dirty ||
                output.TableId != source.TableId || output.SourceLanguage != source.SourceLanguage ||
                output.Languages == null || source.Languages == null || !output.Languages.SequenceEqual(source.Languages) ||
                output.Entries?.Length != document.Rows.Count || source.Reviews?.Count != document.Rows.Count)
                return false;

            for (int i = 0; i < document.Rows.Count; i++)
            {
                var row = document.Rows[i];
                string key = document.Get(row, source.KeyColumn);
                var entry = output.Entries[i];
                var review = source.Reviews[i];
                if (entry == null || entry.Key != key || entry.Values?.Length != source.Languages.Length ||
                    review == null || review.Pending || review.Key != key ||
                    review.SourceText != document.Get(row, source.SourceLanguage))
                    return false;
                for (int j = 0; j < source.Languages.Length; j++)
                    if (entry.Values[j] != document.Get(row, source.Languages[j])) return false;
            }
            return true;
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public int callbackOrder => 100;
        public void OnPreprocessBuild(BuildReport report)
        {
            foreach (var source in EmberLocalizationEditorService.Sources())
            {
                var document = EmberTableSourceDocument.Load(source.SourcePath);
                if (CanSkipSave(source, document) && File.Exists(AssetDatabase.GetAssetPath(source.Output)))
                {
                    // 一致的产物仍需检查跨表重复、绑定冲突和外部修改。
                    EmberLocalizationEditorService.Validate(source, document);
                    if (!document.IsStale) continue;
                }
                EmberLocalizationEditorService.Save(source, document);
            }
        }
        #endregion
    }
}

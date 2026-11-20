using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ember.FeatureGate.Table;
using Ember.Table.Editor;
using UnityEditor;
using UnityEngine;

namespace Game.FeatureGateSkillFixture.Editor
{
    /// <summary>隔离样例的正常 Table 制作通路；生产生成区和默认输出在采集后按原字节恢复。</summary>
    public static class FeatureFixtureTableAuthoring
    {
        public const string SOURCE = "Assets/GameResource/TableSources/FeatureGateSkillFixture";
        public const string DEFINITIONS = "Assets/Game/Table/Definitions/FeatureGateSkillFixture";
        private const string FIXTURES = "Assets/Game/Module/FeatureGateSkillFixture/Tests/Fixtures";
        private const string EVIDENCE = FeatureFixtureAuthoring.EVIDENCE;
        private static readonly string[] Ids = { "ember_features", "ember_feature_nodes", "ember_feature_edges", "ember_feature_parameters" };
        private static readonly string[] Classes = { "EmberFeatureRow", "EmberFeatureConditionNodeRow", "EmberFeatureConditionEdgeRow", "EmberFeatureConditionParameterRow" };

        private static void SnapshotProduction()
        {
            string backup = EVIDENCE + "/table-production-baseline";
            if (Directory.Exists(backup)) return;
            Directory.CreateDirectory(backup);
            foreach (string file in Directory.GetFiles(EmberTableCodeGenerator.GENERATED_ROOT))
                File.Copy(file, backup + "/" + Path.GetFileName(file));
        }
        public static string Apply(int minimum, bool extra)
        {
            SnapshotProduction(); Directory.CreateDirectory(SOURCE); Directory.CreateDirectory(DEFINITIONS);
            var sources = new[] {
                "Id,RootNodeId\nUI_PLAYER_INFO,root\n",
                "Id,Kind\nroot,and\nlevel,building.level-at-least\nintro,quest.completed\n" + (extra ? "extra,quest.completed\n" : ""),
                "Id,ParentNodeId,ChildNodeId,Order\ne_level,root,level,0\ne_intro,root,intro,1\n" + (extra ? "e_extra,root,extra,2\n" : ""),
                "Id,NodeId,Name,Type,Number,Boolean,Text,Choice\np_building,level,buildingId,Text,0,false,town-hall,0\np_minimum,level,minimum,Number," + minimum + ",false,,0\np_intro,intro,questId,Text,0,false,q_intro,0\n" + (extra ? "p_extra,extra,questId,Text,0,false,q_extra,0\n" : "") };
            for (int i = 0; i < Ids.Length; i++)
            {
                string csv = SOURCE + "/" + Ids[i] + ".csv"; File.WriteAllText(csv, sources[i]); AssetDatabase.ImportAsset(csv);
                string path = DEFINITIONS + "/" + Ids[i] + ".asset";
                var definition = AssetDatabase.LoadAssetAtPath<EmberTableDefinition>(path);
                if (!definition) { definition = ScriptableObject.CreateInstance<EmberTableDefinition>(); AssetDatabase.CreateAsset(definition, path); }
                using var serialized = new SerializedObject(definition);
                serialized.FindProperty("_tableId").stringValue = Ids[i];
                serialized.FindProperty("_source").objectReferenceValue = AssetDatabase.LoadAssetAtPath<TextAsset>(csv);
                serialized.FindProperty("_rowScript").objectReferenceValue = AssetDatabase.LoadAssetAtPath<MonoScript>("Packages/com.ember/FeatureGate/Table/Runtime/" + Classes[i] + ".cs");
                serialized.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(definition);
            }
            AssetDatabase.SaveAssets();
            return BakeSources(extra ? "B" : "A");
        }

        /// <summary>烘焙当前真实源表；技能二次调用先最小编辑源行，再调用此通用入口。</summary>
        public static string BakeSources(string stage)
        {
            var pipeline = EmberTablePipeline.BakeAndGenerateAll();
            string summary = "Succeeded=" + pipeline.Succeeded + "\n" + string.Join("\n", pipeline.Diagnostics.Select(d => d.ToString()));
            File.WriteAllText(EVIDENCE + "/table-stage-" + stage + ".txt", summary);
            if (!pipeline.Succeeded) throw new InvalidOperationException(summary);
            Directory.CreateDirectory(FIXTURES + "/Generated"); Directory.CreateDirectory(FIXTURES + "/Tables"); Directory.CreateDirectory(EVIDENCE + "/stage-" + stage);
            foreach (string file in Directory.GetFiles(EmberTableCodeGenerator.GENERATED_ROOT, "*.cs"))
            {
                File.Copy(file, FIXTURES + "/Generated/" + Path.GetFileName(file), true);
                File.Copy(file, EVIDENCE + "/stage-" + stage + "/" + Path.GetFileName(file), true);
            }
            foreach (string id in Ids)
            {
                string bytes = EmberTableDefinition.GetDefaultOutputPath(id);
                File.Copy(bytes, FIXTURES + "/Tables/" + id + ".bytes", true);
                File.Copy(SOURCE + "/" + id + ".csv", EVIDENCE + "/stage-" + stage + "/" + id + ".csv", true);
                AssetDatabase.DeleteAsset(bytes);
            }
            // Restore only the generated files touched by this isolated four-table transaction.
            string baseline = EVIDENCE + "/table-production-baseline";
            foreach (string file in Directory.GetFiles(EmberTableCodeGenerator.GENERATED_ROOT))
                if (!File.Exists(baseline + "/" + Path.GetFileName(file))) AssetDatabase.DeleteAsset(file);
            foreach (string file in Directory.GetFiles(baseline)) File.Copy(file, EmberTableCodeGenerator.GENERATED_ROOT + "/" + Path.GetFileName(file), true);
            File.WriteAllText(FIXTURES + "/stage.txt", stage);
            return summary;
        }
        public static string IsolateDefinitions()
        {
            // .asset.txt preserves source bytes/GUID for explicit replay without registering active production definitions.
            Directory.CreateDirectory(FIXTURES + "/Definitions");
            foreach (string id in Ids)
            {
                string path = DEFINITIONS + "/" + id + ".asset";
                if (!File.Exists(path)) continue;
                File.Copy(path, FIXTURES + "/Definitions/" + id + ".asset.txt", true);
                File.Copy(path + ".meta", FIXTURES + "/Definitions/" + id + ".meta.txt", true);
                AssetDatabase.DeleteAsset(path);
            }
            return "Fixture definitions preserved as text; no active production feature-table definitions.";
        }
    }
}

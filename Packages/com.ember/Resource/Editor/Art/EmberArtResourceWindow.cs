// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ember.Resource.Editor
{
    internal sealed class EmberArtResourceWindow : EditorWindow
    {
        #region 内部参数
        private EmberAtlasPlan _plan;
        private string _report = "选择规则中登记的图集组目录，然后检查或预览。";
        private Vector2 _scroll;
        #endregion
        // --------------------------------------------------------
        #region 生命周期
        private void OnGUI()
        {
            if (GUILayout.Button("选择规则")) Selection.activeObject = AssetDatabase.LoadAssetAtPath<EmberArtResourceRules>(EmberArtRules.CONFIG_PATH);
            if (!AssetDatabase.LoadAssetAtPath<EmberArtResourceRules>(EmberArtRules.CONFIG_PATH) && GUILayout.Button("显式初始化兼容默认规则")) Run(InitializeDefault);
            if (GUILayout.Button("只读检查 / 无写入预览")) Run(() => Preview(false));
            if (GUILayout.Button("预览仅重新打包")) Run(() => Preview(true));
            using (new EditorGUI.DisabledScope(_plan == null || !_plan.CanApply))
            {
                if (GUILayout.Button("执行预览（保存，不打包）")) Run(() => { _report = EmberAtlasService.Apply(_plan); _plan = null; });
                if (GUILayout.Button("执行预览并打包当前平台")) Run(() => { _report = EmberAtlasService.Apply(_plan, true); _plan = null; });
            }
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            EditorGUILayout.TextArea(_report, GUILayout.ExpandHeight(true));
            EditorGUILayout.EndScrollView();
        }
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        [MenuItem("Ember/资源工具/美术与图集管理", false, 62)]
        private static void Open() => GetWindow<EmberArtResourceWindow>("美术与图集");
        private void Preview(bool repack)
        {
            _plan = EmberAtlasService.Preview(Selection.assetGUIDs.Select(AssetDatabase.GUIDToAssetPath).Where(AssetDatabase.IsValidFolder).ToArray(), repack);
            _report = JsonUtility.ToJson(_plan, true);
        }
        private void Run(Action action)
        { try { action(); } catch (Exception exception) { _report = exception.ToString(); } }
        private void InitializeDefault()
        {
            if (File.Exists(EmberArtRules.CONFIG_PATH)) throw new InvalidOperationException("Output already exists.");
            EmberArtRulesMigration.Apply(EmberArtRulesMigration.Preview(EmberArtRules.DEFAULT_UI_ROOT));
            _report = "兼容规则已创建；请显式填写 owner、用途组、生命周期和目录后预览。";
        }
        #endregion
    }
}

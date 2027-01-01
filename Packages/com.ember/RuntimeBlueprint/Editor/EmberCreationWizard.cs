using System;
using Ember.Core.Editor;
using UnityEditor;
using UnityEngine;

namespace Ember.RuntimeBlueprint
{
    internal sealed class EmberCreationWizard : EditorWindow
    {
        #region 内部参数
        // 恢复输入及其原身份。磁盘预览和创建许可必须按当前环境重新取得。
        [SerializeField] private EmberCreationPlan.Request _input;
        [SerializeField] private string _scope;
        [NonSerialized] private EmberCreationPlan _plan;
        [NonSerialized] private string _message;
        [NonSerialized] private Vector2 _scroll;
        private static readonly string[] Phases = { "Global", "Main", "Gameplay" };
        #endregion

        #region 外部方法
        internal static EmberCreationWizard Open(bool manager)
        {
            if (EditorApplication.isPlaying || EditorApplication.isCompiling || EditorApplication.isUpdating ||
                EditorApplication.isPlayingOrWillChangePlaymode || manager && !EmberDevelopmentAccess.SourceVisible)
                throw new InvalidOperationException("当前环境不可创建");
            string scope = EmberDevelopmentAccess.Check(false);
            var window = CreateInstance<EmberCreationWizard>();
            window._scope = scope;
            window.titleContent = new GUIContent(manager ? "新建框架管理器" : "新建业务模块");
            window.minSize = new Vector2(540, 560);
            window._input.Manager = manager;
            window._input.Order = manager ? 650 : 1;
            window.ShowUtility();
            return window;
        }
        #endregion

        #region 内部方法
        private void OnEnable() => EditorApplication.playModeStateChanged += InvalidatePreview;
        private void OnDisable() => EditorApplication.playModeStateChanged -= InvalidatePreview;

        private void InvalidatePreview(PlayModeStateChange _)
        {
            _plan = null;
            _message = null;
        }

        private void Preview()
        {
            _plan = null;
            try
            {
                if (EmberDevelopmentAccess.Check(false) != _scope)
                    throw new InvalidOperationException("项目身份已变化，请重新打开向导");
                _plan = EmberCreationPlan.Preview(_input);
                _message = null;
            }
            catch (Exception ex) { _message = ex.Message; }
        }

        private void Confirm()
        {
            try
            {
                EditorUtility.DisplayProgressBar("运行蓝图", "正在复核身份与磁盘输入…", .5f);
                _plan.Commit();
            }
            catch (Exception ex) { _message = ex.Message; _plan = null; return; }
            finally { EditorUtility.ClearProgressBar(); }
            Close();
            AssetDatabase.Refresh();
        }

        private void OnGUI()
        {
            bool manager = _input.Manager;
            if (_scope == null || manager && !EmberDevelopmentAccess.SourceVisible || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                _plan = null;
                EditorGUILayout.HelpBox("当前环境不可创建", MessageType.Warning);
                return;
            }
            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField(manager ? "框架管理器   /   所有模板共用" : "业务模块   /   独立运行时程序集", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            string name = EditorGUILayout.TextField(manager ? "子系统名称" : "模块名称", _input.Name ?? "");
            if (name != _input.Name)
            {
                _input.Name = name;
                _input.Type = manager ? "Ember" + name + "Manager" : name + "Module";
                _input.Space = (manager ? "Ember." : "Game.") + name;
            }
            _input.Type = EditorGUILayout.TextField("类型名称", _input.Type);
            EditorGUILayout.LabelField("命名空间", _input.Space);
            _input.Purpose = EditorGUILayout.TextField("职责", _input.Purpose ?? "");
            if (manager)
            {
                _input.Order = EditorGUILayout.IntField("初始化顺序 (1–999)", _input.Order);
                _input.Shared = EditorGUILayout.Toggle("所有模板必要的基础设施", _input.Shared);
            }
            else
            {
                _input.Order = 1 + EditorGUILayout.Popup("初始化阶段", _input.Order - 1, Phases);
                _input.Enabled = EditorGUILayout.Toggle("下次启动启用", _input.Enabled);
            }
            if (EditorGUI.EndChangeCheck()) { _plan = null; _message = null; }
            using (new EditorGUI.DisabledScope(EditorApplication.isCompiling || EditorApplication.isUpdating))
            {
                if (GUILayout.Button("检查权限与冲突，生成预览", GUILayout.Height(26)))
                {
                    try
                    {
                        EditorUtility.DisplayProgressBar("运行蓝图", "检查程序集、磁盘声明与权限…", .3f);
                        Preview();
                    }
                    finally { EditorUtility.ClearProgressBar(); }
                }
                if (_message != null) EditorGUILayout.HelpBox(_message, MessageType.Error);
                _scroll = EditorGUILayout.BeginScrollView(_scroll);
                if (_plan != null)
                {
                    EditorGUILayout.HelpBox(_plan.Impact + "  仅新增以下文件，Unity 导入时生成配套 meta。", MessageType.Info);
                    FilePreview(_plan.Asmdef, _plan.DefinitionText);
                    FilePreview(_plan.Script, _plan.Source);
                }
                EditorGUILayout.EndScrollView();
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("取消", GUILayout.Height(28))) Close();
                using (new EditorGUI.DisabledScope(_plan == null))
                    if (GUILayout.Button("复核并创建", GUILayout.Height(28))) Confirm();
                EditorGUILayout.EndHorizontal();
            }
        }

        private void FilePreview(string file, string content)
        {
            EditorGUILayout.LabelField("+ " + _plan.DirectoryPath + "/" + file, EditorStyles.wordWrappedLabel);
            EditorGUILayout.SelectableLabel(content, EditorStyles.textArea,
                GUILayout.Height(EditorGUIUtility.singleLineHeight * content.Split('\n').Length + 8));
        }
        #endregion
    }
}

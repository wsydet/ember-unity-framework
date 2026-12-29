using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor
{
    internal sealed class EmberLayoutSettings : EditorWindow
    {
        #region 内部参数
        [NonSerialized] private string _development, _making, _status, _error;
        private static string Folder => EmberLevelWorkspace.DirectoryPath;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private void OnEnable()
        {
            titleContent = new GUIContent("工作区布局设置");
            minSize = new Vector2(410, 245);
            Reload();
        }

        private void OnFocus()
        {
            if (!hasUnsavedChanges) Reload();
        }

        private void Reload()
        {
            _error = null;
            _status = "工作区布局设置";
            _development = _making = "";
            hasUnsavedChanges = false;
            try
            {
                var pair = EmberLayoutFiles.Read(Folder);
                _development = pair.Development;
                _making = pair.Making;
                _status = File.Exists(Path.Combine(Folder, "active")) ? "请先切换返回个人布局" :
                    (pair.Configured ? "个人布局" : "随包默认布局") + " · 下次切换至" + pair.Next;
            }
            catch (Exception e) { _error = e.Message; }
        }

        private static string Field(string label, string path)
        {
            EditorGUILayout.LabelField(label, EditorStyles.boldLabel);
            using var row = new EditorGUILayout.HorizontalScope();
            path = EditorGUILayout.TextField(path);
            if (!GUILayout.Button("浏览…", GUILayout.Width(66))) return path;
            string chosen = EditorUtility.OpenFilePanel(label, "", "wlt");
            return string.IsNullOrEmpty(chosen) ? path : chosen;
        }

        private void OnGUI()
        {
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField(_status, EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("个人文件优先，仅在本项目当前用户的 Library 记录路径。清空后恢复随包默认，当前窗口不变。首次切换至制作，再次切换至开发。文件不可用时可从菜单选择自动四区回退或返回。", MessageType.Info);
            var development = Field("开发布局", _development);
            var making = Field("关卡制作布局", _making);
            if (development != _development || making != _making)
            {
                _development = development;
                _making = making;
                hasUnsavedChanges = true;
                saveChangesMessage = "是否保存布局文件设置？";
            }
            EditorGUILayout.Space(8);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("清空配置") && EditorUtility.DisplayDialog("恢复随包默认布局",
                    "将结束文件切换记录并保留个人备份。若上次切换失败，请先确认已手动恢复。", "确认清空", "取消"))
                {
                    try { EmberLayoutFiles.Clear(Folder); EmberLevelWorkspace.InvalidateLayout(); Reload(); }
                    catch (Exception e) { _error = e.Message; }
                }
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("取消", GUILayout.Width(72))) { DiscardChanges(); Close(); }
                using (new EditorGUI.DisabledScope(!hasUnsavedChanges))
                    if (GUILayout.Button("保存", GUILayout.Width(72))) SaveChanges();
            }
            if (_error != null) EditorGUILayout.HelpBox(_error, MessageType.Error);
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        internal static void Open() => GetWindow<EmberLayoutSettings>().Focus();

        internal static void RefreshOpen()
        {
            foreach (var window in Resources.FindObjectsOfTypeAll<EmberLayoutSettings>())
                if (!window.hasUnsavedChanges) { window.Reload(); window.Repaint(); }
        }

        public override void SaveChanges()
        {
            try
            {
                if (!EmberLevelAccess.Available) throw new InvalidOperationException("关卡制作扩展未启用。");
                EmberLayoutFiles.Configure(Folder, _development, _making);
                EmberLevelWorkspace.InvalidateLayout();
                base.SaveChanges();
                Reload();
            }
            catch (Exception e) { _error = e.Message; }
        }
        #endregion
    }
}

// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ember.Core.Editor
{
    internal sealed class EmberTemplateUnloadWindow : EditorWindow
    {
        private EmberOperationRequest _request;
        private EmberOperationResult _result;
        private Vector2 _scroll;
        [SerializeField] private string _operation;

        internal static void Open()
        {
            var edit = EmberProjectSetup.GetEditingTemplate();
            if (edit == null || !EmberProjectOperationService.IsSource(false)) return;
            var window = CreateInstance<EmberTemplateUnloadWindow>();
            window.titleContent = new GUIContent("卸载当前模板");
            window._request = new EmberOperationRequest
            {
                schemaVersion = 1, action = "unload", targetIds = new[] { edit.templateId },
                projectRoot = Directory.GetParent(Application.dataPath).FullName
            };
            window._result = JsonUtility.FromJson<EmberOperationResult>(
                EmberProjectOperationService.BeginPreview(JsonUtility.ToJson(window._request)));
            window.ShowUtility();
        }

        private void Update()
        {
            if (_result?.status != "preview_pending") return;
            _result = JsonUtility.FromJson<EmberOperationResult>(EmberProjectOperationService.GetPreview(_result.previewToken));
            if (_result.status != "preview_pending") Repaint();
        }

        private void OnDisable() => EmberProjectOperationService.CancelUnloadPreview(_result?.previewToken);

        private void OnGUI()
        {
            if (!string.IsNullOrEmpty(_operation))
            {
                EditorGUILayout.SelectableLabel(_operation);
                if (_result == null || GUILayout.Button("查询卸载结果"))
                    _result = JsonUtility.FromJson<EmberOperationResult>(EmberProjectOperationService.GetOperation(_operation));
            }
            if (_result == null) { EditorGUILayout.LabelField("预览已失效，请重新预览。"); return; }
            EditorGUILayout.LabelField(_result.projectRoot);
            EditorGUILayout.LabelField(_result.status + "  " + _result.message, EditorStyles.wordWrappedLabel);
            if (_result.status == "preview_pending") { EditorGUILayout.LabelField("正在核对文件、登记和场景…"); return; }
            if (_result.status == "preview")
            {
                EditorGUILayout.HelpBox("仅移除已核验的编辑副本。受影响场景将关闭，选择与撤销历史可能丢失。正式模板与父快照保留。", MessageType.Warning);
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("取消")) Close();
                if (GUILayout.Button("确认卸载 " + _request.targetIds[0]))
                {
                    _request.previewToken = _result.previewToken;
                    _request.operationId = Guid.NewGuid().ToString("N");
                    _request.authorization = new EmberOperationAuthorization
                    {
                        source = "项目中心 · 确认卸载", actions = new[] { "unload" }, targetIds = _request.targetIds,
                        paths = _result.differences.Select(d => d.path).ToArray()
                    };
                    _result = JsonUtility.FromJson<EmberOperationResult>(EmberProjectOperationService.Apply(JsonUtility.ToJson(_request)));
                    _operation = _result.operationId;
                }
                EditorGUILayout.EndHorizontal();
            }
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            foreach (string item in _result.blockers ?? Array.Empty<string>()) EditorGUILayout.HelpBox(item, MessageType.Error);
            foreach (string path in _result.backupPaths ?? Array.Empty<string>()) EditorGUILayout.SelectableLabel(path);
            EditorGUILayout.LabelField(_result.identities?.FirstOrDefault() ?? "", EditorStyles.wordWrappedLabel);
            EditorGUILayout.LabelField(_result.detailJson ?? "", EditorStyles.wordWrappedLabel);
            foreach (var item in _result.differences ?? Array.Empty<EmberOperationDifference>())
                EditorGUILayout.LabelField(item.kind + "  " + item.path, EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.EndScrollView();
        }
    }
}

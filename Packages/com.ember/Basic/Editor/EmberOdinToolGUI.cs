// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
// Package: com.ember

#if UNITY_EDITOR
using System;
using Sirenix.Utilities.Editor;
using UnityEditor;
using UnityEngine;

namespace Ember.Basic.Editor
{
    internal static class EmberOdinToolGUI
    {
        #region 外部方法

        internal readonly struct Section : IDisposable
        {
            private readonly float _labelWidth;

            internal Section(string title, float labelWidth = 110f)
            {
                _labelWidth = EditorGUIUtility.labelWidth;
                if (string.IsNullOrEmpty(title)) SirenixEditorGUI.BeginBox();
                else SirenixEditorGUI.BeginBox(title);
                EditorGUIUtility.labelWidth = labelWidth;
                GUILayout.Space(3);
            }

            public void Dispose()
            {
                EditorGUIUtility.labelWidth = _labelWidth;
                GUILayout.Space(3);
                SirenixEditorGUI.EndBox();
                GUILayout.Space(5);
            }
        }

        internal static void Title(string text) =>
            SirenixEditorGUI.Title(text, string.Empty, TextAlignment.Left, true);

        internal static void Message(string text, MessageType type = MessageType.Info)
        {
            switch (type)
            {
                case MessageType.Error: SirenixEditorGUI.ErrorMessageBox(text); break;
                case MessageType.Warning: SirenixEditorGUI.WarningMessageBox(text); break;
                default: SirenixEditorGUI.InfoMessageBox(text); break;
            }
        }

        internal static bool PrimaryButton(string label, bool enabled = true) =>
            PrimaryButton(new GUIContent(label), enabled);

        internal static bool PrimaryButton(GUIContent label, bool enabled = true)
        {
            using var disabled = new EditorGUI.DisabledScope(!enabled);
            var previous = GUI.backgroundColor;
            try
            {
                GUI.backgroundColor = EditorGUIUtility.isProSkin
                    ? new Color(0.48f, 0.79f, 1f)
                    : new Color(0.65f, 0.85f, 1f);
                return GUILayout.Button(label, GUILayout.Height(30));
            }
            finally { GUI.backgroundColor = previous; }
        }

        #endregion
    }
}
#endif

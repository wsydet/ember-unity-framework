// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
// Package: com.ember

using System;
using System.Collections.Generic;
using System.Linq;
using Ember.UI;
using Sirenix.OdinInspector.Editor;
using Sirenix.Utilities.Editor;
using UnityEditor;
using UnityEngine;

namespace Ember.UIExtension.Editor
{
    [CustomEditor(typeof(EUITransitionSettings))]
    internal sealed class EUITransitionSettingsEditor : OdinEditor
    {
        #region 内部参数
        private EUITransitionSettings Settings => (EUITransitionSettings)target;
        private int _tab;
        private int _selected;
        private string _message;
        private MessageType _severity;
        private Action _pending;
        private EUIBinding _host;
        private static readonly string[] Tabs = { "情况映射", "效果目录", "情况声明" };
        #endregion

        // --------------------------------------------------------
        #region 内部方法

        private void Report(Action action, string success)
        {
            try
            {
                action();
                _message = success;
                _severity = MessageType.Info;
            }
            catch (Exception ex) when (ex is not ExitGUIException)
            {
                _message = ex.Message;
                _severity = MessageType.Error;
            }
        }

        private void Edit(Action change)
        {
            Undo.RecordObject(Settings, "编辑转场配置");
            change();
            EditorUtility.SetDirty(Settings);
            _message = null;
        }

        private void Actions<T>(List<T> rows, int index, Func<T> duplicate, Func<bool> canDelete)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(index == 0))
                    if (GUILayout.Button("上移")) _pending = () => Move(rows, index, index - 1);
                using (new EditorGUI.DisabledScope(index == rows.Count - 1))
                    if (GUILayout.Button("下移")) _pending = () => Move(rows, index, index + 1);
                if (GUILayout.Button("复制"))
                    _pending = () => Edit(() =>
                    {
                        rows.Insert(index + 1, duplicate());
                        _selected = index + 1;
                    });
                if (GUILayout.Button("删除") && canDelete())
                    _pending = () => Edit(() => rows.RemoveAt(index));
            }
        }

        private void Move<T>(List<T> rows, int from, int to)
        {
            Edit(() =>
            {
                (rows[from], rows[to]) = (rows[to], rows[from]);
                _selected = to;
            });
        }

        private static string Label(string name, string id)
            => $"{name}  [{(id?.Length >= 8 ? id.Substring(id.Length - 8) : "无效")}]";

        private static void CopyDeclaration(string type, string id, string name)
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(name ?? "", @"^[a-zA-Z_]\w*$"))
                name = "Key_" + id;
            EditorGUIUtility.systemCopyBuffer = $"public static readonly {type} @{name} = new {type}(\"{id}\");";
        }

        private void DrawSituations()
        {
            var rows = Settings.Situations;
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    string name = EditorGUILayout.TextField($"情况 {i + 1}", row.Name);
                    if (name != row.Name) Edit(() => row.Name = name);
                    if (GUILayout.Button($"复制声明  {row.Id.Value}"))
                        CopyDeclaration(nameof(TransitionSituation), row.Id.Value, row.Name);
                    Actions(rows, i, () => new EUITransitionSituation { Name = row.Name + " 副本", Id = TransitionSituation.NewId() },
                        () =>
                        {
                            if (row.Id != TransitionSituation.Default && !Settings.Mappings.Any(m => m.Situation == row.Id))
                                return true;
                            EditorUtility.DisplayDialog("无法删除", "请保留 Default，其他情况请先解除映射。", "返回");
                            return false;
                        });
                }
            }
            if (GUILayout.Button("新增情况"))
                Edit(() => rows.Add(new EUITransitionSituation { Id = TransitionSituation.NewId(), Name = "新情况" }));
        }

        private void DrawMappings()
        {
            var rows = Settings.Mappings;
            var situations = Settings.Situations;
            var effects = Settings.Effects;
            string[] keys = situations.Select(x => Label(x.Name, x.Id.Value)).ToArray();
            string[] values = effects.Select(x => Label(x.Name, x.Id.Value)).ToArray();
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    int key = EditorGUILayout.Popup($"情况 {i + 1}", situations.FindIndex(s => s.Id == row.Situation), keys);
                    int value = EditorGUILayout.Popup("目标效果", effects.FindIndex(e => e.Id == row.EffectId), values);
                    if (key >= 0 && row.Situation != situations[key].Id) Edit(() => row.Situation = situations[key].Id);
                    if (value >= 0 && row.EffectId != effects[value].Id) Edit(() => row.EffectId = effects[value].Id);
                    using (new EditorGUI.DisabledScope(value < 0))
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button("定位效果")) _pending = () => { _selected = value; _tab = 1; };
                        if (GUILayout.Button("预览")) Preview(effects[value]);
                    }
                    Actions(rows, i, () => new EUITransitionMapping { EffectId = row.EffectId }, () => true);
                }
            }
            if (GUILayout.Button("新增映射"))
                Edit(() => rows.Add(new EUITransitionMapping
                {
                    Situation = situations.FirstOrDefault(s => rows.All(m => m.Situation != s.Id))?.Id ?? default,
                    EffectId = effects.FirstOrDefault()?.Id ?? default
                }));
        }

        private bool ConfirmDelete(EUITransitionDefinition row)
        {
            var used = Settings.Mappings.Where(m => m.EffectId == row.Id).Select(m =>
                Settings.Situations.Find(s => s.Id == m.Situation)?.Name ?? m.Situation.Value).ToArray();
            if (used.Length == 0) return true;
            EditorUtility.DisplayDialog("效果仍在使用", "请先替换以下情况的目标效果，再删除。\n" + string.Join("\n", used), "返回");
            return false;
        }

        private void DrawEffects()
        {
            var rows = Settings.Effects;
            if (GUILayout.Button("新增效果"))
                Edit(() =>
                {
                    _selected = rows.Count;
                    rows.Add(new EUITransitionDefinition { Id = TransitionEffectId.NewId(), Name = "新效果" });
                });
            if (rows.Count == 0) return;
            _selected = EditorGUILayout.Popup(Mathf.Clamp(_selected, 0, rows.Count - 1),
                rows.Select((x, i) => $"{i + 1}. {Label(x.Name, x.Id.Value)}").ToArray());
            var row = rows[_selected];
            if (GUILayout.Button($"复制声明  {row.Id.Value}"))
                CopyDeclaration(nameof(TransitionEffectId), row.Id.Value, row.Name);

            EditorGUI.BeginChangeCheck();
            string name = EditorGUILayout.TextField("效果名", row.Name);
            string path = EditorGUILayout.TextField("资源地址", row.PrefabPath);
            var source = EditorGUILayout.ObjectField("从 Prefab 填入地址", null, typeof(GameObject), false);
            if (source) path = AssetDatabase.GetAssetPath(source);
            string slot = EditorGUILayout.TextField("宿主槽（与地址二选一）", row.Slot);
            float enter = EditorGUILayout.FloatField("遮入（秒）", row.EnterDuration);
            float exit = EditorGUILayout.FloatField("揭开（秒）", row.ExitDuration);
            bool background = EditorGUILayout.Toggle("保持时显示背景", row.ShowBackground);
            if (EditorGUI.EndChangeCheck()) Edit(() =>
            {
                row.Name = name;
                row.PrefabPath = path;
                row.Slot = slot;
                row.EnterDuration = enter;
                row.ExitDuration = exit;
                row.ShowBackground = background;
            });
            EditorGUILayout.HelpBox("负时长继承组件，零为瞬时。预设、曲线和外观请在效果组件上编辑。", MessageType.Info);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("定位组件"))
                    Report(() => Selection.activeObject = Resolve(row).gameObject, "已选中组件节点。");
                if (GUILayout.Button("预览")) Preview(row);
            }
            Actions(rows, _selected, () =>
            {
                var copy = JsonUtility.FromJson<EUITransitionDefinition>(JsonUtility.ToJson(row));
                copy.Id = TransitionEffectId.NewId();
                copy.Name += " 副本";
                return copy;
            }, () => ConfirmDelete(row));
        }

        private MonoBehaviour Resolve(EUITransitionDefinition row)
        {
            if (_host && (_host.Role != EUIBindingRole.Page || _host.transform.parent != null))
                throw new InvalidOperationException("请选择页面 Prefab 根节点上的 EUIBinding。");
            if (_host && _host.TransitionRoot && !_host.TransitionRoot.IsChildOf(_host.transform))
                throw new InvalidOperationException("效果挂点需要位于宿主页面内。");
            if (_host && _host.TransitionBackground && (_host.TransitionBackground == _host.gameObject ||
                !_host.TransitionBackground.transform.IsChildOf(_host.transform)))
                throw new InvalidOperationException("背景需要位于宿主的独立子节点。");
            if (row.ShowBackground && (!_host || !_host.TransitionBackground))
                throw new InvalidOperationException("请在开发中心指定宿主并在页面登记背景节点。");
            MonoBehaviour result;
            if (!string.IsNullOrWhiteSpace(row.Slot))
            {
                if (!_host || !string.IsNullOrWhiteSpace(row.PrefabPath))
                    throw new InvalidOperationException("请在开发中心指定宿主，使用组件槽时清空资源地址。");
                var slots = (_host.TransitionSlots ?? Array.Empty<EUITransitionSlot>())
                    .Where(s => s != null && s.Id == row.Slot).ToArray();
                if (slots.Length != 1 || !slots[0].Effect)
                    throw new InvalidOperationException($"组件槽 {row.Slot} 重复或缺失。");
                result = slots[0].Effect;
                if (result.transform == _host.transform || !result.transform.IsChildOf(_host.transform) ||
                    result.gameObject == _host.TransitionBackground || result.GetComponents<IEUITransitionEffect>().Length != 1)
                    throw new InvalidOperationException($"组件槽 {row.Slot} 需要独立子节点。");
                if (row.ShowBackground)
                    EUITransitionSettings.ValidateBackgroundOrder(_host.transform, _host.TransitionBackground,
                        result.transform, false);
            }
            else
            {
                var path = row.PrefabPath?.Replace('\\', '/');
                if (string.IsNullOrWhiteSpace(path)) throw new InvalidOperationException("请指定效果资源或组件槽。");
                var asset = path.StartsWith("Assets/", StringComparison.Ordinal) || path.StartsWith("Packages/", StringComparison.Ordinal)
                    ? AssetDatabase.LoadAssetAtPath<GameObject>(path)
                    : Resources.Load<GameObject>(path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase) ? path[..^7] : path);
                if (!asset) throw new InvalidOperationException($"未找到效果资源 {path}。");
                var candidates = asset.GetComponents<IEUIControlledTransitionEffect>();
                if (candidates.Length != 1) throw new InvalidOperationException($"{path} 根节点需要唯一受控组件。");
                if (row.ShowBackground)
                {
                    var mount = _host.TransitionRoot ? _host.TransitionRoot : _host.transform;
                    EUITransitionSettings.ValidateBackgroundOrder(_host.transform, _host.TransitionBackground,
                        mount, true);
                    if (asset.GetComponentsInChildren<Canvas>(true).Any(canvas => canvas.overrideSorting))
                        throw new InvalidOperationException($"{path} 启用背景时效果内的 Canvas 不可覆盖排序。");
                }
                result = candidates[0] as MonoBehaviour;
            }
            if (!result || !result.enabled || result is not IEUITransitionLifecycle || result is not IEUIControlledTransitionEffect)
                throw new InvalidOperationException("请在同一个已启用组件上实现受控播放和覆盖协议。");
            if (!float.IsFinite(row.EnterDuration) || !float.IsFinite(row.ExitDuration))
                throw new InvalidOperationException("转场时长必须是有限值。");
            if (result is EUITransitionBlock block) block.ValidateTransition();
            return result;
        }

        private void ValidateAll()
        {
            Settings.ValidateSettings();
            for (int i = 0; i < Settings.Effects.Count; i++)
            {
                var row = Settings.Effects[i];
                try { Resolve(row); }
                catch (Exception ex)
                {
                    throw new InvalidOperationException($"效果第 {i + 1} 行 {row.Name}，{ex.Message}", ex);
                }
            }
        }

        private void Preview(EUITransitionDefinition row)
        {
            Report(() =>
            {
                if (Resolve(row) is not EUITransitionBlock block)
                    throw new InvalidOperationException("自定义组件需要在 Play 模式通过实际情况预览。");
                EUITransitionBlockPreviewDriver.Play(block, row);
            }, "请在 Game 视图查看主效果的遮入、保持和揭开。");
        }
        #endregion

        // --------------------------------------------------------
        #region 外部方法

        internal static void DrawCenter()
        {
            var data = EUIBindingSettingData.LoadExistingSettings();
            var current = data ? data.transitionSettings : null;
            var host = data ? data.transitionPreviewHost : null;
            EditorGUILayout.HelpBox("在 Inspector 编辑情况映射与效果目录。这里的引用仅供编辑，项目初始化时请调用 ApplyTransitionSettings。", MessageType.Info);
            var next = (EUITransitionSettings)EditorGUILayout.ObjectField("项目转场配置", current, typeof(EUITransitionSettings), false);
            var selected = (EUIBinding)EditorGUILayout.ObjectField("校验用页面 Prefab", host, typeof(EUIBinding), false);
            if (GUILayout.Button("新建转场配置"))
            {
                string path = EditorUtility.SaveFilePanelInProject("新建转场配置", "EUITransitionSettings", "asset",
                    "建议保存至 Assets/GameResource/Resources/Config/UI");
                if (!string.IsNullOrEmpty(path))
                {
                    next = CreateInstance<EUITransitionSettings>();
                    AssetDatabase.CreateAsset(next, AssetDatabase.GenerateUniqueAssetPath(path));
                    Selection.activeObject = next;
                }
            }
            if (next != current || selected != host)
            {
                if (!data) data = EUIBindingSettingData.GetOrCreateSettings();
                Undo.RecordObject(data, "设置项目转场引用");
                data.transitionSettings = next;
                data.transitionPreviewHost = selected;
                EditorUtility.SetDirty(data);
            }
            using (new EditorGUI.DisabledScope(!next))
                if (GUILayout.Button("编辑情况映射与效果目录")) Selection.activeObject = next;
            using (new EditorGUI.DisabledScope(!selected))
                if (GUILayout.Button("编辑宿主槽与背景")) AssetDatabase.OpenAsset(selected.gameObject);
        }

        public override void OnInspectorGUI()
        {
            _pending = null;
            var data = EUIBindingSettingData.LoadExistingSettings();
            _host = data ? data.transitionPreviewHost : null;
            SirenixEditorGUI.Title("转场设置", _host ? $"校验宿主  {_host.name}" : "宿主槽请在 UI 开发中心绑定校验用页面", TextAlignment.Left, true);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("校验")) Report(ValidateAll, "配置及资源校验通过。");
                using (new EditorGUI.DisabledScope(!Application.isPlaying))
                    if (GUILayout.Button("应用到 Play"))
                        Report(() => { ValidateAll(); EUIManager.Instance.ApplyTransitionSettings(Settings); }, "新配置将在下次调用生效。");
                if (GUILayout.Button("结束预览")) EUITransitionBlockPreviewDriver.Stop();
            }
            if (!string.IsNullOrEmpty(_message)) EditorGUILayout.HelpBox(_message, _severity);
            _tab = GUILayout.Toolbar(_tab, Tabs);
            switch (_tab)
            {
                case 0: DrawMappings(); break;
                case 1: DrawEffects(); break;
                case 2: DrawSituations(); break;
            }
            if (_pending != null)
            {
                _pending();
                GUI.FocusControl(null);
                Repaint();
            }
        }
        #endregion
    }
}

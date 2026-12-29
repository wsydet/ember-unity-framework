using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor
{
    /// <summary>仅在切换时调用 Unity 原生停靠。其他版本在改动窗口前退出。</summary>
    internal sealed class EmberNativeLevelLayout : IEmberLevelLayout
    {
        #region 内部参数
        private const BindingFlags INSTANCE = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private readonly Type _split, _dock, _game, _main;
        private readonly MethodInfo _save, _load, _addTab, _removeTab, _addChild, _reflow;
        private readonly PropertyInfo _children, _position, _selected;
        private readonly FieldInfo _vertical, _host, _panes;
        private EditorWindow _target;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private object[] Children(object node) => (object[])_children.GetValue(node);
        private Rect Bounds(object node) => (Rect)_position.GetValue(node);
        private List<EditorWindow> Tabs(object dock) => (List<EditorWindow>)_panes.GetValue(dock);
        private object Root => Children(Resources.FindObjectsOfTypeAll(_main).Single()).Single(x => x.GetType() == _split);

        private IEnumerable<object> Docks(object node)
        {
            if (node.GetType() == _dock) yield return node;
            else
            {
                if (node.GetType() != _split) throw new NotSupportedException("当前布局包含不支持的视图。");
                foreach (var child in Children(node))
                    foreach (var dock in Docks(child))
                        yield return dock;
            }
        }

        private string Describe(object node)
        {
            if (node.GetType() == _dock)
                return "[" + _selected.GetValue(node) + ":" + string.Join(",", Tabs(node).Select(w => w.GetType().FullName)) + "]";
            return ((bool)_vertical.GetValue(node) ? "V" : "H") + "(" +
                string.Join(",", Children(node).Select(Describe)) + ")";
        }

        private object Add(object parent, Type type, Rect bounds)
        {
            var node = ScriptableObject.CreateInstance(type);
            if (type == _split) _vertical.SetValue(node, true);
            _position.SetValue(node, bounds);
            _addChild.Invoke(parent, new object[] { node, Children(parent).Length });
            return node;
        }

        private void Place(EditorWindow pane, object dock)
        {
            object old = _host.GetValue(pane);
            if (old != null) _removeTab.Invoke(old, new object[] { pane, true, true });
            _addTab.Invoke(dock, new object[] { pane, true });
        }

        private static EditorWindow Panel(EmberLevelPanelRole role)
        {
            // 直接接入停靠组，避免 Show 额外创建一个短命的浮动容器。
            var pane = EmberLevelWorkbench.OpenPanel(role, false);
            if (!EmberWorkbenchSession.Shared.Attached(pane))
                throw new InvalidOperationException("关卡面板绑定失败，请检查当前扩展授权。");
            return pane;
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        internal EmberNativeLevelLayout()
        {
            if (!Application.unityVersion.StartsWith("6000.5.", StringComparison.Ordinal))
                throw new NotSupportedException("当前 Unity 版本未验证自动停靠。");
            Type Native(string name) => typeof(EditorWindow).Assembly.GetType("UnityEditor." + name, true);
            var view = Native("View");
            var layout = Native("WindowLayout");
            _main = Native("MainView");
            _dock = Native("DockArea");
            _game = Native("GameView");
            _split = Native("SplitView");
            var flag = typeof(bool);
            _save = layout.GetMethod("SaveWindowLayout", new[] { typeof(string), flag });
            _load = layout.GetMethod("TryLoadWindowLayout", new[] { typeof(string), flag, flag, flag, flag });
            _addChild = view.GetMethod("AddChild", new[] { view, typeof(int) });
            _reflow = _split.GetMethod("Reflow", INSTANCE, null, Type.EmptyTypes, null);
            _removeTab = _dock.GetMethod("RemoveTab", new[] { typeof(EditorWindow), flag, flag });
            _addTab = _dock.GetMethod("AddTab", new[] { typeof(EditorWindow), flag });
            _host = typeof(EditorWindow).GetField("m_Parent", INSTANCE);
            _vertical = _split.GetField("vertical", INSTANCE);
            _panes = _dock.GetField("m_Panes", INSTANCE);
            _children = view.GetProperty("children", INSTANCE);
            _position = view.GetProperty("position", INSTANCE);
            _selected = _dock.GetProperty("selected", INSTANCE);
            if (_save?.ReturnType != typeof(void) || !_save.IsStatic || _load?.ReturnType != flag || !_load.IsStatic ||
                _addChild == null || _reflow == null || _removeTab == null || _addTab == null || _host == null ||
                _vertical?.FieldType != flag || _panes?.FieldType != typeof(List<EditorWindow>) || _children == null ||
                _position?.CanWrite != true || _selected == null)
                throw new NotSupportedException("当前 Unity 版本缺少原生布局接口。");
        }

        public void Prepare()
        {
            var root = Root;
            if (Bounds(root).width < 800 || Bounds(root).height < 480)
                throw new InvalidOperationException("请先放大 Unity 主窗口。");
            var games = Resources.FindObjectsOfTypeAll(_game).Cast<EditorWindow>().ToArray();
            _target = games.Length == 1 ? games[0] : games.FirstOrDefault(w => w == EditorWindow.focusedWindow);
            if (games.Length > 1 && !_target) throw new InvalidOperationException("请先点击希望使用的 Game 标签，再切换工作区。");
            foreach (var pane in Resources.FindObjectsOfTypeAll<EditorWindow>())
                if ((pane is EmberLevelWorkbench || pane.GetType() == _game) &&
                    !(_dock.IsInstanceOfType(_host.GetValue(pane)) && Tabs(_host.GetValue(pane)).Contains(pane)))
                    throw new InvalidOperationException("请先将悬空面板停靠到 Unity。");
            foreach (var role in new[] { EmberLevelPanelRole.Room, EmberLevelPanelRole.World, EmberLevelPanelRole.Tools })
            {
                var windows = Resources.FindObjectsOfTypeAll(EmberLevelWorkbench.PanelType(role));
                if (windows.Length > 1 || windows.Cast<EmberLevelWorkbench>().Any(w => !EmberWorkbenchSession.Shared.Attached(w)))
                    throw new InvalidOperationException("请先关闭重复的关卡面板或重新进入已失效的面板。");
            }
        }

        public int PaneCount => Resources.FindObjectsOfTypeAll(_dock).Sum(dock => Tabs(dock).Count);

        public string Signature()
        {
            var root = Root;
            var others = Resources.FindObjectsOfTypeAll(_dock).Cast<object>().Except(Docks(root)).Select(Describe).OrderBy(x => x);
            return Describe(root) + "|" + string.Join("|", others);
        }

        public void Save(string path) => _save.Invoke(null, new object[] { path, false });

        public bool Load(string path) => (bool)_load.Invoke(null, new object[] { path, false, false, true, true });

        public void Arrange()
        {
            var root = Root;
            var existing = Docks(root).SelectMany(Tabs).ToArray();
            var bounds = Bounds(root);
            float width = bounds.width / 2, height = bounds.height / 2;
            _vertical.SetValue(root, false);
            var columns = new object[2];
            var docks = new object[4];
            for (int i = 0; i < 2; i++)
            {
                columns[i] = Add(root, _split, new Rect(width * i, 0, width, bounds.height));
                for (int j = 0; j < 2; j++)
                    docks[i + j * 2] = Add(columns[i], _dock, new Rect(0, height * j, width, height));
            }

            var panes = new[] { Panel(EmberLevelPanelRole.Room), Panel(EmberLevelPanelRole.World),
                _target ? _target : (EditorWindow)ScriptableObject.CreateInstance(_game), Panel(EmberLevelPanelRole.Tools) };
            // 旧标签全部保留。最后放入目标面板，使其成为各停靠组当前标签。
            int index = 0;
            foreach (var pane in existing.Except(panes))
                Place(pane, docks[index++ % 4]);
            for (int i = 0; i < 4; i++) Place(panes[i], docks[i]);

            for (int i = 0; i < 2; i++)
            {
                _position.SetValue(columns[i], new Rect(width * i, 0, width, bounds.height));
                for (int j = 0; j < 2; j++)
                    _position.SetValue(docks[i + j * 2], new Rect(0, height * j, width, height));
                _reflow.Invoke(columns[i], null);
            }
            _reflow.Invoke(root, null);
            panes[0].Focus();
            if (!Children(root).SequenceEqual(columns) || Docks(root).Count() != 4 ||
                existing.Any(w => !w || !w.docked))
                throw new InvalidOperationException("原生停靠树与预期不符。");
            for (int i = 0; i < 4; i++)
            {
                var dock = docks[i];
                var rect = Bounds(dock);
                if (Tabs(dock)[(int)_selected.GetValue(dock)] != panes[i] || !panes[i].docked ||
                    Mathf.Abs(rect.width - width) > width * .12f || Mathf.Abs(rect.height - height) > height * .12f ||
                    Mathf.Abs(Bounds(columns[i % 2]).x - i % 2 * width) > width * .12f ||
                    Mathf.Abs(rect.y - i / 2 * height) > height * .12f)
                    throw new InvalidOperationException("未能确认四个分区的位置与当前标签。");
            }
        }
        #endregion
    }
}

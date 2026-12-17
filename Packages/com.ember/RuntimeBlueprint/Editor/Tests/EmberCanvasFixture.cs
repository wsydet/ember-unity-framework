using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Ember.RuntimeBlueprint.Tests
{
    // 仅供 EditMode 在独立宿主中复核同一画布。无菜单、无运行会话。
    internal sealed class EmberCanvasFixture : EditorWindow
    {
        #region 内部参数
        internal EmberCanvas Canvas;
        private sealed class GameMainState { }
        private sealed class GameInitState { }
        #endregion

        // --------------------------------------------------------
        #region 内部方法
        private void OnGUI() => Canvas?.Draw(position.size);
        private void OnDisable() => Canvas = null;

        private static EmberNode Node(string title, long id, long presentation = 0)
        {
            object node = new EmberNode(1, id, typeof(EmberCanvasFixture), presentation, 0, 1);
            typeof(EmberNode).GetField("Type").SetValue(node, title);
            return (EmberNode)node;
        }

        private static EmberPageSnapshot Page(int i, long presentation)
        {
            object boxed = default(EmberPageSnapshot);
            void Set(string field, object value) => typeof(EmberPageSnapshot).GetField(field).SetValue(boxed, value);
            Set("Node", Node("Fixture.DetailPage", 200+i, presentation));
            Set("Name", "详情页");
            Set("Group", i == 1 ? "Free" : "Main");
            Set("Context", i == 4 ? null : i == 5 ? "屏幕 D1" : "屏幕 D0");
            Set("Overlay", true);
            Set("LayerValue", 0);
            Set("Order", i == 1 ? 700 : i < 4 ? 200 : 100);
            Set("RenderOrder", i);
            Set("Alive", true);
            Set("Index", i-1);
            Set("Visible", true);
            Set("Interactable", true);
            Set("State", Ember.UI.PageState.Opened);
            return (EmberPageSnapshot)boxed;
        }
        #endregion

        // --------------------------------------------------------
        #region 外部方法
        internal void Load(int managers, int modules, int pages, long presentation)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException();
            Canvas ??= new EmberCanvas(Repaint);
            var data = new EmberSnapshot
            {
                Generation = 1, Scenes = new[] { ("1", "Edit 夹具", "", true) },
                ActiveScene = "1", FrameworkScene = "1", ClockPaused = false,
                Current = new EmberNode(1, 900, typeof(GameMainState)),
                Previous = new EmberNode(1, 901, typeof(GameInitState)),
                BatchInitialized = true, Discovered = true,
                Managers = Enumerable.Range(1, managers).Select(i =>
                    (Node($"Fixture.M{i:00}Manager", i), "Initialized")).ToArray(),
                Modules = Enumerable.Range(1, modules).Select(i =>
                    (Node($"Fixture.Unit{i:00}Module", i+100), i%3, true, i%4!=0, i%4!=0, "Ready", (string)null, false)).ToArray(),
                Pages = Enumerable.Range(1, pages).Select(i => Page(i, presentation)).ToArray()
            };
            typeof(EmberCanvas).GetMethod("Populate", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(Canvas, new object[] { data });
            Repaint();
        }
        #endregion
    }
}

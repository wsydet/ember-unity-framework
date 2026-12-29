using System;
using System.Collections.Generic;
using Ember.LevelAuthoring.Editor.Editing;
using UnityEditor;
using UnityEngine;
using Block = Ember.LevelAuthoring.Editor.Editing.EmberWorkspaceBlock;
using Role = Ember.LevelAuthoring.Editor.Editing.EmberWorkspaceRole;

namespace Ember.LevelAuthoring.MotionExample
{
    /// <summary>显式安装的只读扩展。运行姿态由来源提供，画布不再推进世界。</summary>
    public sealed class EmberMotionExample : IEmberWorkspacePanel, IEmberWorkspaceFrames,
        IEmberWorkspaceShortcut, IEmberWorkspaceObserver, IEmberWorkspaceDisplay
    {
        #region 内部参数
        public readonly struct Motion
        {
            public readonly Vector2 Feet;
            public readonly Rect Platform;
            public readonly int Generation;
            public Motion(Vector2 feet, Rect platform, int generation)
            {
                Feet = feet;
                Platform = platform;
                Generation = generation;
            }
        }

        private sealed class Trail
        {
            internal readonly Queue<(double time, Vector2 feet)> points = new();
            internal Vector2 last;
            internal int generation;
            internal double clock;
            internal double? previous;
        }

        private sealed class Accent : IDisposable
        {
            internal EmberMotionExample owner;
            public void Dispose()
            {
                if (owner?._accent == this) owner._accent = null;
                owner = null;
            }
        }

        private readonly Dictionary<long, Trail> _trails = new();
        private readonly Func<EmberWorkspaceContext, Motion?> _read;
        private Accent _accent;
        private bool _visible = true;
        private string _reason;
        private EmberWorkspaceStamp _version;
        private Document _properties;
        public KeyCode WhiteKey { get; private set; } = KeyCode.V;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private EmberMotionExample(Func<EmberWorkspaceContext, Motion?> read) => _read = read;

        private void Properties(EmberWorkspaceContext context)
        {
            if (!context.Stamp.SameTarget(_version))
            {
                _properties = context.Snapshot();
                _version = context.Stamp;
            }
            var selection = context.Scope.selection;
            var part = Array.Find(_properties.parts, p => Array.IndexOf(selection, p.id) >= 0);
            GUILayout.Label(part == null ? $"房间  {_version.Room}  ·  {context.Size:F1}" :
                $"{part.id}  ·  {part.kind}\n位置  {part.anchor:F2}    尺寸  {part.size:F2}");
            GUILayout.Label($"确认 v{_version.ConfirmedVersion}    草稿 v{context.DraftVersion}");
            if (!string.IsNullOrEmpty(_reason)) GUILayout.Label(_reason, EditorStyles.wordWrappedLabel);
        }

        private void Toolbar(EmberWorkspaceContext context, EmberWorkspaceCommands commands)
        {
            // 在鼠标释放时先派发，再消费事件。按钮只认领自己的按下和释放。
            var label = new GUIContent(context.White ? "白盒" : "美术", "切换当前显示模式");
            var style = EditorStyles.toolbarButton;
            var rect = GUILayoutUtility.GetRect(label, style, GUILayout.Width(48));
            int id = GUIUtility.GetControlID(FocusType.Passive, rect);
            var input = Event.current;
            bool inside = rect.Contains(input.mousePosition);
            if (input.type == EventType.Repaint)
                style.Draw(rect, label, inside, GUIUtility.hotControl == id, context.White, false);
            if (input.type == EventType.MouseDown && input.button == 0 && inside && GUI.enabled &&
                GUIUtility.hotControl == 0)
            {
                GUIUtility.hotControl = id;
                input.Use();
            }
            else if (GUIUtility.hotControl == id && (input.type == EventType.Ignore ||
                input.type == EventType.MouseUp && input.button == 0))
            {
                GUIUtility.hotControl = 0;
                if (input.type == EventType.MouseUp)
                {
                    if (inside && GUI.enabled)
                        _reason = commands.Execute(EmberWorkspaceAction.White, white: !context.White).Reason;
                    input.Use();
                }
            }
            if (GUILayout.Button($"切换键 {WhiteKey}", EditorStyles.toolbarButton, GUILayout.Width(76)))
                WhiteKey = WhiteKey == KeyCode.V ? KeyCode.B : KeyCode.V;
            _visible = GUILayout.Toggle(_visible, "脚底轨迹", EditorStyles.toolbarButton, GUILayout.Width(72));
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public static IEmberWorkspaceRegistration Install(IEmberWorkbenchSource source,
            Func<EmberWorkspaceContext, Motion?> read) =>
            EmberWorkspace.Register(source, "example.motion", new EmberMotionExample(read));

        /// <summary>由世界在 Acquire 调用，世界销毁时解除。bounds 读取实际平台房内轮廓。</summary>
        public static IDisposable Platform(EmberCanvasDisplay display, string owner, Func<Rect> bounds, Texture texture)
        {
            Shape[] Read()
            {
                var r = bounds();
                if (r.width <= 0 || r.height <= 0) return Array.Empty<Shape>();
                var path = new Contour { points = new[] { r.min, new Vector2(r.xMax, r.yMin),
                    r.max, new Vector2(r.xMin, r.yMax) } };
                return new[] { new Shape { ownerId = owner, id = "moving", paths = new[] { path } } };
            }
            return display.Register(owner, Read, shape =>
            {
                var p = shape.paths[0].points;
                return new EmberCanvasStyle { role = EmberCanvasRole.Surface, gameplay = true,
                    bounds = new Rect(p[0], p[2] - p[0]), image = texture };
            });
        }

        public bool Conflicts(KeyCode key) => key != KeyCode.B && key != KeyCode.V;

        public EmberWorkspaceItem Describe(EmberWorkspaceContext context, Block block) => block switch
        {
            Block.Toolbar when context.Role == Role.Tools => new EmberWorkspaceItem(""),
            Block.Properties when context.Role == Role.Tools => new EmberWorkspaceItem("确认属性", replace: true),
            Block.Navigation when context.Role == Role.World => new EmberWorkspaceItem(""),
            Block.Guides when context.Role == Role.Room => new EmberWorkspaceItem(""),
            _ => default
        };

        public bool Draw(EmberWorkspaceContext context, Block block, EmberWorkspaceCommands commands)
        {
            if (block == Block.Toolbar) Toolbar(context, commands);
            if (block == Block.Properties) Properties(context);
            if (block == Block.Navigation)
            {
                var s = context.Stamp;
                var rect = EditorGUILayout.GetControlRect(false, 24);
                EditorGUI.DrawRect(rect, new Color(.08f, .35f, .36f));
                GUI.Label(rect, $"  ▶  {s.Room}  /  {s.Placement}    {s.Slot}", EditorStyles.boldLabel);
            }
            return true;
        }

        public EmberWorkspaceStamp Sample(EmberWorkspaceContext context, out object pose)
        {
            var stamp = context.Stamp;
            pose = null;
            if (context.Phase is not (EmberMakingPhase.Running or EmberMakingPhase.Editing) ||
                _read?.Invoke(context) is not Motion current)
            {
                _trails.Remove(stamp.Binding);
                return stamp;
            }
            if (!_trails.TryGetValue(stamp.Binding, out var trail) || trail.generation != current.Generation ||
                (current.Feet - trail.last).sqrMagnitude > 9)
                _trails[stamp.Binding] = trail = new Trail { generation = current.Generation };
            if (context.Phase == EmberMakingPhase.Running)
            {
                // 使用世界时间，扣除制作暂停间隔，最多保留 3 秒与 256 个点。
                double now = Time.timeAsDouble;
                trail.clock += now - (trail.previous ?? now);
                trail.previous = now;
                if (trail.points.Count == 0 || (current.Feet - trail.last).sqrMagnitude > .001f)
                    trail.points.Enqueue((trail.clock, current.Feet));
                while (trail.points.Count > 256 || trail.points.Count > 0 && trail.clock - trail.points.Peek().time > 3)
                    trail.points.Dequeue();
            }
            else trail.previous = null;
            trail.last = current.Feet;
            pose = current;
            return stamp;
        }

        public bool Draw(EmberWorkspaceContext context, Block layer, object pose)
        {
            if (layer != Block.Guides || pose is not Motion motion) return false;
            Vector2 Screen(Vector2 point) => context.LocalToScreen.MultiplyPoint3x4(point);
            if (_visible && _trails.TryGetValue(context.Stamp.Binding, out var trail))
            {
                var previous = motion.Feet;
                Handles.color = new Color(.25f, .96f, .92f, .9f);
                bool first = true;
                foreach (var point in trail.points)
                {
                    if (!first) Handles.DrawLine(Screen(previous), Screen(point.feet), 2);
                    previous = point.feet;
                    first = false;
                }
            }
            if (_accent != null && context.White && motion.Platform.width > 0)
            {
                var r = motion.Platform;
                var edge = Screen(new Vector2(r.xMin, r.yMax));
                EditorGUI.DrawRect(new Rect(edge.x, edge.y - 4, Screen(r.max).x - edge.x, 4),
                    new Color(1, .6f, .16f));
            }
            return true;
        }

        public IDisposable Apply(EmberWorkspaceContext context, bool white)
        {
            var lease = new Accent { owner = this };
            _accent = white ? lease : null;
            return lease;
        }

        public void Changed(EmberWorkspaceContext context, EmberWorkspaceEvent change,
            EmberWorkspaceAction? action, EmberWorkspaceResult result)
        {
            if (change is EmberWorkspaceEvent.Unbound or EmberWorkspaceEvent.Destroyed or
                EmberWorkspaceEvent.Revoked or EmberWorkspaceEvent.Stopped || action == EmberWorkspaceAction.Retry)
            {
                _trails.Remove(context.Stamp.Binding);
                if (_version?.Binding == context.Stamp.Binding) { _version = null; _properties = null; }
            }
        }
        #endregion
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ember.Core.Editor;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    public enum EmberCanvasRole { Solid, Surface, Action, Decoration, Essential, Boundary, Diagnostic, Hazard }
    public enum EmberCanvasMode { Move, Visual, Gameplay, Measure }
    public enum EmberPanel { Page, Objects, Fragments, Properties, Tools, Trial, Graph }
    [Flags]
    public enum EmberGuides { Grid=1, Room=2, Camera=4, Ports=8, Actions=16, Measure=32, Align=64, All=127 }

    public sealed class EmberRoomEntry
    {
        public RoomKey key;
        public string label, slot = "main";
    }

    public sealed class EmberCanvasPort
    {
        public Vector2 start, end, direction;
        public string id, label, target, error;
        public Rect protection;
    }

    public sealed class EmberCanvasFrame
    {
        public Rect camera;
        public Rect[] screens = {}, protection = {};
        public EmberCanvasPort[] ports = {};
        public EmberCanvasIssue[] issues = {};
    }

    public sealed class EmberCanvasIssue
    {
        public string message, member;
        public Vector2 point;
    }

    /// <summary>同一 owner 的每帧原图只提交一次，bounds 为已计算 pivot 和偏移的房内区域。</summary>
    public sealed class EmberCanvasStyle
    {
        public EmberCanvasRole role;
        public Texture image;
        internal Vector2[] terrainQuad;
        public Rect bounds, uv = new(0,0,1,1);
        public Color tint = Color.white;
        public bool gameplay, resize;
        public int orderOffset;
        public string label;
    }

    /// <summary>登记在当前编辑提供者上的可选工作台接线。扩展实例在房间存续期间保持稳定。</summary>
    public interface IEmberWorkbenchSource : IEmberLevelEditProvider
    {
        EmberRoomEntry[] Rooms { get; }
        EmberCanvasFrame Frame(RoomKey room, Document document);
        EmberCanvasStyle Style(RoomKey room, Part part, Shape shape);
        EmberWorkbenchExtension[] Extensions(RoomKey room);
    }

    public sealed class EmberWorkbenchExtension
    {
        public string id, title;
        public EmberPanel panel;
        public bool allowInMaking;
        public Action<EmberRoomCanvas> layout;
        public Func<bool> available;
        public Action<EmberRoomCanvas,Rect> draw;
        public Action<EmberRoomCanvas,EventType,Vector2> pointer;
        public Action<EmberRoomCanvas> cancel;
        public Action<EmberRoomCanvas> inspector;
    }

    /// <summary>宿主实现原画抑制层。租约仅撤销自己的覆盖，不回写动画或 Renderer 状态。</summary>
    public sealed class EmberCanvasDisplay : IDisposable
    {
        #region 内部参数
        internal sealed class Item
        {
            internal Func<Shape[]> read;
            internal Func<Shape,EmberCanvasStyle> style;
            internal Func<IDisposable> suppress;
            internal IDisposable lease;
        }

        private sealed class Release : IDisposable
        {
            internal Action release;
            public void Dispose() { var action = release; release = null; action?.Invoke(); }
        }

        private Dictionary<string,Item> _items = new();
        private bool _disposed, _white;
        internal IEnumerable<KeyValuePair<string,Item>> Entries => _items.ToArray();

        // 登记表随房间转移。注销句柄只撤销原表中的同一项，旧显示对象无权操作新显示。
        internal EmberCanvasDisplay Transfer()
        {
            var next=new EmberCanvasDisplay { _items=_items };
            _items=new();
            _disposed=true;
            return next;
        }
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static void Restore(Item item)
        {
            var lease = item.lease;
            item.lease = null;
            lease?.Dispose();
        }

        private static void Remove(Dictionary<string,Item> items,string owner,Item item)
        {
            if (!items.TryGetValue(owner,out var current) || current != item) return;
            items.Remove(owner);
            Restore(item);
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        /// <summary>一个房间使用一个实例。必要原画和已由宿主绘制的角色不提供抑制回调。</summary>
        public IDisposable Register(string owner, Func<Shape[]> read, Func<Shape,EmberCanvasStyle> style,
            Func<IDisposable> suppressEnvironment = null)
        {
            if (_disposed || string.IsNullOrWhiteSpace(owner) || read == null || style == null)
                throw new InvalidOperationException("显示登记无效");
            var items=_items;
            if (items.TryGetValue(owner,out var old)) Remove(items,owner,old);
            var item = new Item {read=read,style=style,suppress=suppressEnvironment};
            if (_white) item.lease = item.suppress?.Invoke();
            items.Add(owner,item);
            return new Release {release=()=>Remove(items,owner,item)};
        }

        public void SetWhite(bool white)
        {
            if (_disposed || _white == white) return;
            _white = white;
            if (white)
            {
                try { foreach (var pair in Entries) pair.Value.lease = pair.Value.suppress?.Invoke(); }
                catch { SetWhite(false); throw; }
                return;
            }
            var errors = new List<Exception>();
            foreach (var pair in Entries)
                try { Restore(pair.Value); } catch (Exception e) { errors.Add(e); }
            if (errors.Count != 0) throw new AggregateException(errors);
        }

        public void Dispose()
        {
            try { SetWhite(false); }
            finally { _disposed = true; _items.Clear(); }
        }
        #endregion
    }
}

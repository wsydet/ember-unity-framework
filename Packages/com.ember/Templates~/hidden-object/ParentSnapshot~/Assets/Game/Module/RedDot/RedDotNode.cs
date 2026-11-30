using System;
using System.Collections.Generic;
using Ember.Basic;
using Ember.RedDot;
using UniRx;

namespace Game.Module
{
    /// <summary>本代兼容 facade；重建后须重新 GetNode。拓扑 List 是副本，无法改写 Host。</summary>
    public class RedDotNode
    {
        #region 内部参数

        public const int ShowNormal = -1;
        public const int ShowText = -2;
        public const int ShowSpecial = -3;
        private readonly List<RedDotNode> _children = new();
        private readonly RedDotUIItemData _config;
        private readonly Action<RedDotType, int> _write;
        private IDisposable _subscription;
        private bool _valid = true;
        private int _num;
        public event Action<RedDotNode> NumChanged;
        public RedDotNode Parent { get; private set; }
        public List<RedDotNode> Children => new(_children);
        public RedDotUIItemType ItemType => _config.itemType;
        public bool ShowAsNormal => _config.showAsNormal;
        public bool ShowAsNum => _config.showAsNum;
        public bool ShowAsText => _config.showAsText;
        public bool ShowAsSpec => _config.showAsSpec;
        public int Num => _valid ? _num : 0;
        public EmberRedDotState State { get; private set; }

        #endregion

        // --------------------------------------------------------

        #region 内部方法

        private int Project(EmberRedDotState state)
        {
            if (state.Status != EmberRedDotStatus.Ready || state.Signal == null) return 0;
            var signal = state.Signal;
            if (ShowAsSpec && signal.SpecialMarker != null) return ShowSpecial;
            if (ShowAsNum && signal.Count > 0) return (int)Math.Min(signal.Count, 99);
            if (ShowAsNormal && (signal.Dot || signal.Count > 0 || signal.TextMarker != null)) return ShowNormal;
            if (ShowAsText && signal.TextMarker != null) return ShowText;
            return 0;
        }
        private void Notify()
            => Notify(NumChanged);
        private void Notify(Action<RedDotNode> handlers)
        {
            if (handlers == null) return;
            foreach (Action<RedDotNode> handler in handlers.GetInvocationList())
                try { handler(this); } catch (Exception ex) { EmberDebug.LogWarning("Game.RedDot", "ObserverFault: " + ex.Message); }
        }

        #endregion

        // --------------------------------------------------------

        #region 外部方法

        internal RedDotNode(RedDotUIItemData config, IEmberRedDotService service, EmberRedDotNodeId id, Action<RedDotType, int> write)
        {
            _config = new RedDotUIItemData { itemType = config.itemType, showAsNormal = config.showAsNormal,
                showAsNum = config.showAsNum, showAsText = config.showAsText, showAsSpec = config.showAsSpec }; _write = write;
            var pending = new SingleAssignmentDisposable(); _subscription = pending;
            pending.Disposable = service.Observe(id).Subscribe(state =>
            { if (!_valid) return; State = state; int next = Project(state); if (_num == next) return; _num = next; Notify(); });
        }
        internal void AttachParent(RedDotNode parent) { Parent = parent; parent._children.Add(this); }
        internal Action EndGeneration()
        {
            if (!_valid) return null; _valid = false; _subscription?.Dispose(); _subscription = null; _num = 0;
            State = EmberRedDotState.Closed(State.NodeId, EmberRedDotStatus.Unavailable, "Inactive", "Legacy facade generation ended.");
            var handlers = NumChanged; NumChanged = null;
            return () => Notify(handlers);
        }
        public void SetNum(RedDotType type, int value) { if (_valid) _write(type, value); }

        #endregion
    }
}

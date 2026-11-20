using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Ember.Basic;
using UniRx;
using UniRx.Triggers;
using UnityEngine;

namespace Ember.RedDot.UI
{
    /// <summary>父 Logic 持有，初始暂停。隐藏 Badge 不解绑；同槽替换以对象身份隔离旧租约。</summary>
    public sealed class EUIRedDotBindingScope : IDisposable
    {
        #region 内部参数

        private sealed class Slot
        {
            internal string Id;
            internal EmberRedDotNodeId Node;
            internal IEmberRedDotPresenter Presenter;
            internal IEmberRedDotPresentationPolicy Policy;
            internal EmberRedDotDisplayOptions Options;
            internal IDisposable Subscription, Destruction;
            internal int Epoch;
            internal bool Destroying;
        }
        private static readonly Dictionary<GameObject, Slot> Leases = new();
        private readonly Dictionary<string, Slot> _slots = new(StringComparer.Ordinal);
        private readonly int _thread = Thread.CurrentThread.ManagedThreadId;
        private readonly GameObject _owner;
        private IEmberRedDotService _service;
        private bool _suspended = true, _disposed;
        public int BindingCount => _slots.Count;
        public bool IsSuspended => _suspended;

        #endregion

        // --------------------------------------------------------

        #region 内部方法

        private void Check() { if (_thread != Thread.CurrentThread.ManagedThreadId) throw new InvalidOperationException("RedDot UI requires its creating main thread."); }
        private bool Owns(Slot slot) => _slots.TryGetValue(slot.Id, out var current) && ReferenceEquals(current, slot);
        private void Safe(Action action)
        { try { action(); } catch (Exception ex) { EmberDebug.LogWarning("RedDot.UI", "PresenterFault: " + ex); } }
        private EmberRedDotState Current(Slot slot) => _service?.Query(slot.Node) ?? EmberRedDotState.Closed(slot.Node, EmberRedDotStatus.Unavailable, "ServiceMissing", "No RedDot service supplied.");
        private void Apply(Slot slot, int epoch, EmberRedDotState state)
        {
            Check(); if (_disposed || _suspended || !Owns(slot) || epoch != slot.Epoch) return;
            if (!slot.Presenter.IsAlive) { Unbind(slot.Id); return; }
            EmberRedDotPresentation presentation;
            try { presentation = slot.Policy.Present(state, slot.Options); }
            catch (Exception ex) { EmberDebug.LogWarning("RedDot.UI", "PresentationPolicyFault: " + ex); presentation = EmberRedDotPresentation.None; }
            // A custom policy can reenter: recheck ownership before writing the target.
            bool Current() => !_disposed && !_suspended && Owns(slot) && epoch == slot.Epoch;
            if (Current()) Safe(() =>
            {
                if (slot.Presenter is EUIRedDotTarget target) target.Present(presentation, Current);
                else slot.Presenter.Present(presentation);
            });
        }
        private void Start(Slot slot)
        {
            if (_disposed || _suspended || !Owns(slot)) return; int epoch = slot.Epoch;
            if (slot.Subscription == null && _service != null)
            {
                var pending = new SingleAssignmentDisposable(); slot.Subscription = pending;
                pending.Disposable = _service.Observe(slot.Node).Subscribe(s => Apply(slot, epoch, s));
            }
            else Apply(slot, epoch, Current(slot));
        }
        private void Stop(Slot slot)
        { ++slot.Epoch; var old = slot.Subscription; slot.Subscription = null; old?.Dispose(); }
        private void Release(Slot slot)
        {
            Stop(slot); slot.Destruction?.Dispose(); slot.Destruction = null;
            var root = slot.Presenter.Root;
            if (!ReferenceEquals(root, null) && Leases.TryGetValue(root, out var owner) && ReferenceEquals(owner, slot))
            {
                Leases.Remove(root);
                if (!slot.Destroying && slot.Presenter.IsAlive) Clear(slot, () => !Leases.ContainsKey(root));
            }
        }
        private void Clear(Slot slot, Func<bool> owns)
        { Safe(() => { if (slot.Presenter is EUIRedDotTarget target) target.Clear(owns); else if (owns()) slot.Presenter.Clear(); }); }

        #endregion

        // --------------------------------------------------------

        #region 外部方法

        public EUIRedDotBindingScope(IEmberRedDotService service, GameObject ownerRoot)
        { _service = service; _owner = ownerRoot ? ownerRoot : throw new ArgumentNullException(nameof(ownerRoot)); }
        public IDisposable Bind(string slotId, EmberRedDotNodeId nodeId, IEmberRedDotPresenter presenter,
            IEmberRedDotPresentationPolicy policy = null, EmberRedDotDisplayOptions options = null)
        {
            Check(); if (_disposed) throw new ObjectDisposedException(nameof(EUIRedDotBindingScope));
            if (string.IsNullOrWhiteSpace(slotId) || !nodeId.IsValid || presenter == null || !presenter.IsAlive) throw new ArgumentException("A stable slot/node and live presenter are required.");
            var root = presenter.Root;
            if (root == _owner || _owner.transform.IsChildOf(root.transform) || !root.transform.IsChildOf(_owner.transform))
                throw new ArgumentException("Badge must be a descendant of its owner; it cannot hide the root/ancestor.");
            if (Leases.TryGetValue(root, out var owner) && (!Owns(owner) || owner.Id != slotId)) throw new InvalidOperationException("Badge already has a RedDot property owner.");
            Unbind(slotId);
            // Clear stale Unity object identities without introducing a global updater.
            foreach (var key in Leases.Keys.Where(k => !k).ToArray()) Leases.Remove(key);
            var slot = new Slot { Id = slotId, Node = nodeId, Presenter = presenter, Policy = policy ?? EmberRedDotDefaultPresentationPolicy.Instance, Options = options ?? EmberRedDotDisplayOptions.Default };
            _slots.Add(slotId, slot); Leases.Add(root, slot);
            slot.Destruction = root.OnDestroyAsObservable().Subscribe(_ => { slot.Destroying = true; if (Owns(slot)) Unbind(slotId); });
            // Enable UniRx's never-activated target monitor without registering this listener for
            // pre-notification disposal: ObservableDestroyTrigger disposes AddTo leases before OnNext.
            if (!root.activeInHierarchy && !root.GetComponent<ObservableDestroyTrigger>().IsActivated) Disposable.Empty.AddTo(root);
            Clear(slot, () => Owns(slot)); Start(slot);
            return Disposable.Create(() => { Check(); if (Owns(slot)) Unbind(slotId); });
        }
        public void Unbind(string slotId)
        { Check(); if (!_slots.TryGetValue(slotId, out var slot)) return; _slots.Remove(slotId); Release(slot); }
        public void SetService(IEmberRedDotService service)
        {
            Check(); if (_disposed || ReferenceEquals(_service, service)) return;
            foreach (var slot in _slots.Values.ToArray()) Stop(slot); _service = service;
            foreach (var slot in _slots.Values.ToArray()) Start(slot);
        }
        public void Refresh() { Check(); foreach (var slot in _slots.Values.ToArray()) Apply(slot, slot.Epoch, Current(slot)); }
        public void Suspend()
        {
            Check(); if (_disposed || _suspended) return; _suspended = true;
            foreach (var slot in _slots.Values.ToArray())
            {
                if (!_suspended || !Owns(slot)) continue;
                Stop(slot); int epoch = slot.Epoch;
                if (slot.Presenter.IsAlive) Clear(slot, () => _suspended && Owns(slot) && slot.Epoch == epoch);
            }
        }
        public void Resume()
        { Check(); if (_disposed) return; _suspended = false; foreach (var slot in _slots.Values.ToArray()) Start(slot); }
        public void Dispose()
        { Check(); if (_disposed) return; _disposed = true; var slots = _slots.Values.ToArray(); _slots.Clear(); foreach (var slot in slots) Release(slot); _service = null; }

        #endregion
    }
}

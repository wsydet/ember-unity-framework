using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Ember.Basic;
using Ember.UIExtension;
using UniRx;
using UniRx.Triggers;
using UnityEngine;
using UnityEngine.UI;

namespace Ember.FeatureGate.UI
{
    public enum EUIFeaturePresentation { Hide, Disable, Custom }

    /// <summary>父 Logic 持有作用域；目标被 gate 隐藏不会释放监听。所有访问在创建线程执行。</summary>
    public sealed class EUIFeatureBindingScope : IDisposable
    {
        #region 内部参数

        private sealed class Slot
        {
            internal string Id;
            internal EmberFeatureId Feature;
            internal EUIFeatureTarget Target;
            internal EUIFeaturePresentation Mode;
            internal Action<EmberFeatureState> Present;
            internal Action Restore;
            internal bool BaseVisible, BaseInteractable;
            internal bool BaseEnhancedButtonInteractable;
            internal float BaseAlpha;
            internal IDisposable Subscription;
            internal IDisposable Destruction;
            internal int Epoch;
            internal bool Destroying;
        }
        private static readonly Dictionary<GameObject, Slot> Leases = new();
        private readonly Dictionary<string, Slot> _slots = new(StringComparer.Ordinal);
        private readonly int _thread = Thread.CurrentThread.ManagedThreadId;
        private readonly GameObject _ownerRoot;
        private IEmberFeatureGate _service;
        private bool _suspended = true, _disposed;
        public int BindingCount => _slots.Count;
        public bool IsSuspended => _suspended;

        #endregion

        // --------------------------------------------------------

        #region 内部方法

        private void CheckThread()
        {
            if (Thread.CurrentThread.ManagedThreadId != _thread) throw new InvalidOperationException("EUI feature bindings require the Unity main thread.");
        }
        private bool Owns(Slot slot) => _slots.TryGetValue(slot.Id, out var current) && ReferenceEquals(current, slot);
        private void Release(Slot slot)
        {
            ++slot.Epoch; slot.Subscription?.Dispose(); slot.Subscription = null;
            slot.Destruction?.Dispose(); slot.Destruction = null;
            if (!ReferenceEquals(slot.Target.GameObject, null) && Leases.TryGetValue(slot.Target.GameObject, out var owner) && ReferenceEquals(owner, slot))
            {
                Leases.Remove(slot.Target.GameObject);
                if (slot.Target.IsAlive && !slot.Destroying)
                {
                    if (slot.Mode == EUIFeaturePresentation.Hide) slot.Target.GameObject.SetActive(slot.BaseVisible);
                    else if (slot.Mode == EUIFeaturePresentation.Disable)
                    { slot.Target.SetInteractable(slot.BaseInteractable);
                        // Only EUIButtonEx has an input-hit baseline independent of its business EnableState.
                        if (slot.Target.Selectable is EUIButtonEx enhanced) enhanced.interactable = slot.BaseEnhancedButtonInteractable;
                        if (slot.Target.Visual) slot.Target.Visual.alpha = slot.BaseAlpha; }
                    else Safe(slot.Restore);
                }
            }
            slot.Present = null; slot.Restore = null;
        }
        private void Apply(Slot slot, int epoch, EmberFeatureState state)
        {
            CheckThread();
            if (_disposed || _suspended || !Owns(slot) || epoch != slot.Epoch) return;
            if (!slot.Target.IsAlive) { Unbind(slot.Id); return; }
            if (slot.Mode == EUIFeaturePresentation.Hide) slot.Target.GameObject.SetActive(slot.BaseVisible && state.IsOpen);
            else if (slot.Mode == EUIFeaturePresentation.Disable)
            {
                slot.Target.SetInteractable(slot.BaseInteractable && state.IsOpen);
                if (slot.Target.Visual) slot.Target.Visual.alpha = slot.BaseAlpha * (state.IsOpen ? 1f : slot.Target.LockedAlpha);
            }
            Safe(() => slot.Present?.Invoke(state));
        }
        private void Safe(Action action)
        {
            try { action?.Invoke(); }
            catch (Exception ex) { EmberDebug.LogWarning("FeatureGate.UI", "PresenterFault: " + ex); }
        }
        private EmberFeatureState Current(EmberFeatureId id) => _service?.Query(id) ??
            EmberFeatureState.Closed(id, EmberFeatureStatus.Unavailable, "ServiceMissing", "FeatureGate is not registered.");
        private void Start(Slot slot)
        {
            if (_suspended || _disposed || !Owns(slot)) return;
            int epoch = slot.Epoch;
            if (slot.Subscription == null && _service != null)
            {
                var pending = new SingleAssignmentDisposable(); slot.Subscription = pending;
                pending.Disposable = _service.Observe(slot.Feature).Subscribe(s => Apply(slot, epoch, s));
            }
            else Apply(slot, epoch, Current(slot.Feature));
        }

        #endregion

        // --------------------------------------------------------

        #region 外部方法

        /// <param name="ownerRoot">传父页面或 Item 根，用于拒绝 Hide 根或祖先。</param>
        public EUIFeatureBindingScope(IEmberFeatureGate service, GameObject ownerRoot)
        { _service = service; _ownerRoot = ownerRoot ? ownerRoot : throw new ArgumentNullException(nameof(ownerRoot)); }

        public IDisposable Bind(string slotId, EmberFeatureId featureId, EUIFeatureTarget target, EUIFeaturePresentation presentation,
            Action<EmberFeatureState> present = null, Action restore = null)
        {
            CheckThread(); if (_disposed) throw new ObjectDisposedException(nameof(EUIFeatureBindingScope));
            if (string.IsNullOrWhiteSpace(slotId) || target == null || !target.IsAlive) throw new ArgumentException("A stable slot and live target are required.");
            if (presentation == EUIFeaturePresentation.Hide && (_ownerRoot == target.GameObject || _ownerRoot.transform.IsChildOf(target.GameObject.transform)))
                throw new ArgumentException("Hide may only control a child of the owner, never its root or ancestor.");
            if (presentation == EUIFeaturePresentation.Disable && !target.CanDisable) throw new ArgumentException("Disable requires an EUIButton or Selectable.");
            if (presentation == EUIFeaturePresentation.Custom && (present == null || restore == null)) throw new ArgumentException("Custom requires both presenter and restore callbacks.");
            if (Leases.TryGetValue(target.GameObject, out var owner) && (!Owns(owner) || owner.Id != slotId))
                throw new InvalidOperationException("Target is already owned by a feature binding. Use one presenter for its properties.");
            Unbind(slotId);
            // Purge destroyed keys when a new binding is created; no global updater or Manager.
            foreach (var key in Leases.Keys.Where(k => !k).ToArray()) Leases.Remove(key);
            var slot = new Slot { Id = slotId, Feature = featureId, Target = target, Mode = presentation, Present = present, Restore = restore,
                BaseVisible = target.GameObject.activeSelf, BaseInteractable = target.Interactable,
                BaseEnhancedButtonInteractable = target.Selectable is EUIButtonEx enhanced && enhanced.interactable, BaseAlpha = target.Visual ? target.Visual.alpha : 1f };
            _slots.Add(slotId, slot); Leases.Add(target.GameObject, slot);
            slot.Destruction = target.GameObject.OnDestroyAsObservable().Subscribe(_ => { slot.Destroying = true; if (Owns(slot)) Unbind(slotId); });
            Start(slot);
            return Disposable.Create(() => { CheckThread(); if (Owns(slot)) Unbind(slotId); });
        }
        public void Unbind(string slotId)
        {
            CheckThread(); if (!_slots.TryGetValue(slotId, out var slot)) return;
            _slots.Remove(slotId); Release(slot);
        }
        public void SetService(IEmberFeatureGate service)
        {
            CheckThread(); if (_disposed) return;
            if (ReferenceEquals(service, _service)) return;
            foreach (var slot in _slots.Values.ToArray()) { ++slot.Epoch; slot.Subscription?.Dispose(); slot.Subscription = null; }
            _service = service;
            foreach (var slot in _slots.Values.ToArray()) Start(slot);
        }
        public void SetBaseVisible(string slotId, bool visible)
        { CheckThread(); var slot = _slots[slotId]; slot.BaseVisible = visible; Apply(slot, slot.Epoch, Current(slot.Feature)); }
        public void SetBaseInteractable(string slotId, bool interactable)
        { CheckThread(); var slot = _slots[slotId]; slot.BaseInteractable = interactable; Apply(slot, slot.Epoch, Current(slot.Feature)); }
        public void Refresh()
        { CheckThread(); foreach (var slot in _slots.Values.ToArray()) Apply(slot, slot.Epoch, Current(slot.Feature)); }
        public void Suspend()
        {
            CheckThread(); if (_disposed || _suspended) return; _suspended = true;
            foreach (var slot in _slots.Values.ToArray()) { ++slot.Epoch; slot.Subscription?.Dispose(); slot.Subscription = null; }
        }
        public void Resume()
        { CheckThread(); if (_disposed) return; _suspended = false; foreach (var slot in _slots.Values.ToArray()) Start(slot); }
        public void Dispose()
        {
            CheckThread(); if (_disposed) return; _disposed = true;
            var slots = _slots.Values.ToArray(); _slots.Clear(); foreach (var slot in slots) Release(slot); _service = null;
        }

        #endregion
    }

    public sealed class EUIFeatureTarget
    {
        public GameObject GameObject { get; }
        public EUIComponent Component { get; }
        public EUIButton Button { get; }
        public Selectable Selectable { get; }
        public CanvasGroup Visual { get; }
        public float LockedAlpha { get; }
        public bool CanClickWhenLocked { get; }
        public bool IsAlive => GameObject && (Component == null || !Component.IsDisposed);
        internal bool CanDisable => Button != null || Selectable;
        internal bool Interactable => Button != null ? Button.Enable : Selectable is EUIButtonEx ex ? ex.EnableState : Selectable ? Selectable.interactable : true;
        public EUIFeatureTarget(GameObject gameObject, Selectable selectable = null, CanvasGroup visual = null, float lockedAlpha = 0.4f, bool canClickWhenLocked = false)
        {
            if (canClickWhenLocked && selectable is not EUIButtonEx) throw new ArgumentException("Locked clicks require EUIButtonEx.");
            GameObject = gameObject; Selectable = selectable; Visual = visual; LockedAlpha = lockedAlpha; CanClickWhenLocked = canClickWhenLocked;
        }
        public EUIFeatureTarget(EUIComponent component, CanvasGroup visual = null, float lockedAlpha = 0.4f)
        { Component = component; GameObject = component?.GameObject; Button = component as EUIButton; Visual = visual; LockedAlpha = lockedAlpha; }
        internal void SetInteractable(bool value)
        { if (Button != null) Button.Enable = value; else if (Selectable is EUIButtonEx ex) ex.SetEnabled(value, CanClickWhenLocked); else if (Selectable) Selectable.interactable = value; }
    }
}

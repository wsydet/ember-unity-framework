using System;
using System.Collections.Generic;
using System.Threading;
using UniRx;

namespace Ember.RedDot
{
    /// <summary>业务当前读取和变化流的委托适配；不接管业务对象生命周期。</summary>
    public sealed class EmberRedDotSource : IEmberRedDotSource
    {
        private readonly Func<string, EmberRedDotSample> _read;
        public string SourceId { get; }
        public bool IsStatic { get; }
        public IObservable<EmberRedDotChange> Changes { get; }
        public EmberRedDotSource(string sourceId, Func<string, EmberRedDotSample> read, IObservable<EmberRedDotChange> changes, bool isStatic = false)
        { SourceId = sourceId; _read = read ?? throw new ArgumentNullException(nameof(read)); Changes = changes; IsStatic = isStatic; }
        public EmberRedDotSample Read(string key) => _read(key);
    }

    public sealed class EmberRedDotManualSource : IEmberRedDotSource, IDisposable
    {
        #region 内部参数

        private readonly Dictionary<string, EmberRedDotValue> _values = new(StringComparer.Ordinal);
        private readonly Subject<EmberRedDotChange> _changes = new();
        private readonly int _thread = Thread.CurrentThread.ManagedThreadId;
        private EmberRedDotStatus _status = EmberRedDotStatus.Ready;
        private bool _disposed;
        public string SourceId { get; }
        public bool IsStatic => false;
        public IObservable<EmberRedDotChange> Changes => _changes;

        #endregion

        // --------------------------------------------------------

        #region 内部方法

        private void Check()
        {
            if (Thread.CurrentThread.ManagedThreadId != _thread) throw new InvalidOperationException("RedDot sources require their creating main thread.");
            if (_disposed) throw new ObjectDisposedException(nameof(EmberRedDotManualSource));
        }

        #endregion

        // --------------------------------------------------------

        #region 外部方法

        public EmberRedDotManualSource(string sourceId) { SourceId = sourceId; }
        public EmberRedDotSample Read(string key)
        {
            Check(); if (key == null) throw new ArgumentNullException(nameof(key));
            if (_status == EmberRedDotStatus.NotReady) return EmberRedDotSample.NotReady();
            if (_status == EmberRedDotStatus.Unavailable) return EmberRedDotSample.Unavailable();
            if (_status == EmberRedDotStatus.InvalidConfiguration) return EmberRedDotSample.InvalidConfiguration("Manual source invalid.");
            return EmberRedDotSample.Ready(_values.TryGetValue(key, out var value) ? value : EmberRedDotValue.Empty);
        }
        public void Set(string key, EmberRedDotValue value)
        {
            Check(); if (key == null || value == null) throw new ArgumentNullException(key == null ? nameof(key) : nameof(value));
            if ((_values.TryGetValue(key, out var old) ? old : EmberRedDotValue.Empty).Equals(value)) return;
            if (value.Equals(EmberRedDotValue.Empty)) _values.Remove(key); else _values[key] = value;
            _changes.OnNext(EmberRedDotChange.KeyChanged(key));
        }
        public void Clear(string key) => Set(key, EmberRedDotValue.Empty);
        public void SetReadiness(EmberRedDotStatus status)
        { Check(); if (_status == status) return; _status = status; _changes.OnNext(EmberRedDotChange.ReadinessChanged); }
        public void Dispose()
        { if (_disposed) return; Check(); _disposed = true; _values.Clear(); _changes.OnCompleted(); _changes.Dispose(); }

        #endregion
    }
}

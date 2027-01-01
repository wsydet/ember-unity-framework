#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using Unity.Profiling;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Ember.RuntimeBlueprint.Editor.Tests")]
[assembly: InternalsVisibleTo("Ember.Resource.PlayModeTests")]
[assembly: InternalsVisibleTo("Ember.Scene.Transitions.PlayModeTests")]
[assembly: InternalsVisibleTo("Ember.Scene.Runtime")]
[assembly: InternalsVisibleTo("Ember.UI.Runtime")]

namespace Ember.Core
{
    // 只记录主线程值。域重载、Play 边界和新启动均换代，迟到的请求不能写入下一代。
    internal static class EmberDiagnostics
    {
        #region 内部参数
        internal sealed class History
        {
            internal readonly Queue<string> Rows = new();
            internal long Lost;
            internal void Add(string text)
            {
                if (Rows.Count == 256) { Rows.Dequeue(); Lost++; }
                Rows.Enqueue($"+{Elapsed(_start):F1} ms   " + (text.Length > 512 ? text.Substring(0, 512) + "…" : text));
            }
            internal void Clear() { Rows.Clear(); Lost = 0; }
        }

        internal sealed class EventCounts
        {
            internal long Sent, Failed, Consumed, Posted;
        }

        internal sealed class Sample
        {
            internal long Count, Allocations, MaxAllocations;
            internal double Total, Peak;
        }

        private sealed class Stamp
        {
            internal readonly long Id = ++_serial;
            internal readonly long Start = Stopwatch.GetTimestamp();
            internal long Backend;
        }

        internal static readonly History Startup = new(), Resources = new(), Scenes = new(), Errors = new();
        internal static readonly Dictionary<int, EventCounts> Events = new();
        internal static readonly Dictionary<string, Sample> Samples = new();
        private static ConditionalWeakTable<object, Stamp> _ids = new();
        private static long _serial, _start;
        private static int _thread;
        private static bool _details;
        private static AllocationReader _allocated;
        internal static int Interval { get; private set; }
        internal static long Dropped { get; private set; }
        internal static bool Available => _thread == Environment.CurrentManagedThreadId;
        internal static bool Enabled => _details && Available;
        internal static long Generation { get; private set; }
        internal static long Missed { get; private set; }
        internal static bool AllocationAvailable => _allocated != null;
        internal static double Since { get; private set; }
        #endregion

        // --------------------------------------------------------
        #region 内部方法
        private static double Elapsed(long start) => 1000d * (Stopwatch.GetTimestamp() - start) / Stopwatch.Frequency;

        // 私有记录器，不改共享 Recorder 的 enabled 或线程筛选。每个样本独立计数。
        private sealed class AllocationReader : IDisposable
        {
            private const int CAPACITY = 4096;
            private ProfilerRecorder _recorder;
            internal static AllocationReader Create()
            {
                var reader = new AllocationReader();
                try
                {
                    reader._recorder = new ProfilerRecorder(ProfilerCategory.Memory, "GC.Alloc", CAPACITY,
                        ProfilerRecorderOptions.CollectOnlyOnCurrentThread);
                    if (reader._recorder.Valid)
                    {
                        reader.Start();
                        var control = new byte[1024];
                        int blocks = reader.Stop();
                        GC.KeepAlive(control);
                        if (blocks > 0) return reader;
                    }
                }
                catch { /* 计数器不可用时仍采集耗时。 */ }
                reader.Dispose();
                return null;
            }

            internal void Start()
            {
                _recorder.Reset();
                _recorder.Start();
            }

            internal int Stop()
            {
                _recorder.Stop();
                return _recorder.Count >= CAPACITY ? -1 : _recorder.Count;
            }

            public void Dispose()
            {
                if (_recorder.Valid) _recorder.Dispose();
            }
        }
        #endregion

        // --------------------------------------------------------
        #region 外部方法
        internal static void Reset(bool active)
        {
            _thread = active ? Environment.CurrentManagedThreadId : 0;
            _start = Stopwatch.GetTimestamp();
            Generation++;
            Startup.Clear();
            Collect(active && _details);
        }

        internal static void Collect(bool enabled)
        {
            _details = enabled;
            Since = Elapsed(_start);
            _ids = new();
            _serial = Missed = 0;
            Events.Clear();
            Samples.Clear();
            Resources.Clear();
            Scenes.Clear();
            Errors.Clear();
            Interval++;
            Dropped = 0;
            _allocated?.Dispose();
            _allocated = enabled ? AllocationReader.Create() : null;
        }

        internal static void Step(object item, string stage, string reason = null)
        {
            if (!Available || item == null) return;
            if (stage is "Initializing" or "Destroying") _ids.Remove(item);
            var stamp = _ids.GetOrCreateValue(item);
            Startup.Add($"{item.GetType().FullName}  {stage}  {Elapsed(stamp.Start):F3} ms  {reason}");
        }

        internal static EventCounts Event(int key)
        {
            if (!Events.TryGetValue(key, out var counts))
            {
                if (Events.Count == 256) { Missed++; return null; }
                Events.Add(key, counts = new());
            }
            return counts;
        }

        internal static void Failure(int key, EventCounts counts, Exception error)
        {
            if (counts == null || !Enabled || !Events.TryGetValue(key, out var current) || counts != current) return;
            string reason;
            try { reason = error.Message; }
            catch { reason = "异常消息不可读取"; }
            if (!Enabled || !Events.TryGetValue(key, out current) || counts != current) return;
            counts.Failed++;
            Errors.Add($"键 {key}  {error.GetType().Name}  {reason}");
        }

        internal static void Discard(int interval, int count)
        {
            if (Enabled && Interval == interval) Dropped += count;
        }

        internal static void Resource(object item, string path, string stage, object backend = null, bool begin = false)
        {
            if (!Enabled || item == null) return;
            if (begin) _ids.GetOrCreateValue(item);
            if (!_ids.TryGetValue(item, out var stamp)) { Missed++; return; }
            if (backend != null && _ids.TryGetValue(backend, out var batch)) stamp.Backend = batch.Id;
            string link = stamp.Backend == 0 ? "" : $" → 后端 #{stamp.Backend}";
            Resources.Add($"#{stamp.Id}{link}  {path}  {stage}  {Elapsed(stamp.Start):F2} ms");
        }

        internal static void Scene(EmberTransitionOperation op, string stage, bool begin = false)
        {
            if (!Enabled || op == null) return;
            if (begin) _ids.GetOrCreateValue(op);
            if (!_ids.TryGetValue(op, out var stamp)) { Missed++; return; }
            Scenes.Add($"请求 #{op.RequestId} · {stamp.Id}  {stage}  {Elapsed(stamp.Start):F2} ms");
        }

        internal readonly struct Measure : IDisposable
        {
            private readonly Sample _sample;
            private readonly long _ticks;
            private readonly AllocationReader _recorder;
            internal Measure(string name)
            {
                _sample = null;
                _ticks = 0;
                _recorder = null;
                if (!Enabled) return;
                if (!Samples.TryGetValue(name, out _sample)) Samples.Add(name, _sample = new());
                _recorder = _allocated;
                _recorder?.Start();
                _ticks = Stopwatch.GetTimestamp();
            }
            public void Dispose()
            {
                if (_sample == null) return;
                double ms = Elapsed(_ticks);
                if (_recorder != _allocated) return;
                int blocks = _recorder?.Stop() ?? 0;
                if (blocks < 0)
                {
                    _allocated.Dispose();
                    _allocated = null;
                }
                _sample.Count++;
                _sample.Total += ms;
                _sample.Peak = Math.Max(ms, _sample.Peak);
                _sample.Allocations += blocks;
                _sample.MaxAllocations = Math.Max(blocks, _sample.MaxAllocations);
            }
        }
        #endregion
    }
}
#endif

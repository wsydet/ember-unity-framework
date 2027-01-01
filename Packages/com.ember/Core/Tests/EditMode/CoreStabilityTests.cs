using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Constraints;
using Bus = Ember.Core.EmberEventBus;

namespace Ember.Core.Fsm.Tests
{
    public sealed class CoreStabilityTests
    {
        private const int KEY = -91341;

        [Test]
        public void PostPreservesTypesAndNextBatch()
        {
            var seen = new List<string>();
            using var zero = Bus.Subscribe(KEY, () => { seen.Add("zero"); Bus.PostNext(KEY, 7); Bus.FlushPostQueue(); });
            using var one = Bus.Subscribe<int>(KEY, value => seen.Add(value.ToString()));
            using var two = Bus.Subscribe<string, int>(KEY, (s, n) => seen.Add(s + n));
            using var three = Bus.Subscribe<int, string, bool>(KEY, (n, s, b) => seen.Add(n + s + b));
            using var four = Bus.Subscribe<int, string, int, object>(KEY, (a, b, c, d) => seen.Add(a + b + c + d));
            using var nullable = Bus.Subscribe<string>(KEY - 1, seen.Add);
            Bus.PostNext(KEY);
            Bus.PostNext<int>(KEY, 42);
            Bus.PostNext(KEY, "x", 2);
            Bus.PostNext(KEY, 1, "y", true);
            Bus.PostNext<int, string, int, object>(KEY, 1, "z", 3, "!");
            Bus.PostNext<string>(KEY - 1, null);
            Bus.FlushPostQueue();
            var first = seen.ToArray();
            Bus.FlushPostQueue();
            CollectionAssert.AreEqual(new[] { "zero", "42", "x2", "1yTrue", "1z3!", null }, first);
            CollectionAssert.AreEqual(new[] { "zero", "42", "x2", "1yTrue", "1z3!", null, "7" }, seen);
        }

        [Test]
        public void SameKeyDefersRemovalUntilOutermostReturn()
        {
            int calls = 0;
            Action<int> handler = null;
            handler = depth =>
            {
                calls++;
                Bus.Unsubscribe(KEY, handler);
                if (depth == 0) Bus.OnNext(KEY, 1);
            };
            using var token = Bus.Subscribe(KEY, handler);
            Bus.OnNext(KEY, 0);
            Bus.OnNext(KEY, 2);
            Assert.AreEqual(2, calls);
        }

        [Test]
        public void EmptyPendingOpsAllocateNothing()
        {
            using var token = Bus.Subscribe<int>(KEY, _ => { });
            Bus.OnNext(KEY, 0);
            Assert.That(() =>
            {
                for (int i = 0; i < 1024; i++) Bus.OnNext(KEY, i);
            }, UnityEngine.TestTools.Constraints.Is.Not.AllocatingGCMemory());
        }

        [Test]
        public void ClearThenAddDefersNewTimer()
        {
            var timers = new EmberTimerManager();
            var update = (IEmberUpdate)timers;
            var calls = new List<int>();
            timers.Delay(() =>
            {
                calls.Add(1);
                timers.ClearAll();
                timers.Delay(() => calls.Add(3), 0);
            }, 0);
            timers.Delay(() => calls.Add(2), 0);
            update.Update();
            CollectionAssert.AreEqual(new[] { 1 }, calls);
            Assert.AreEqual(1, timers.ActiveCount);
            update.Update();
            CollectionAssert.AreEqual(new[] { 1, 3 }, calls);
            Assert.AreEqual(0, timers.ActiveCount);
        }

        [Test]
        public void TimerCancellationAndStableOrder()
        {
            var timers = new EmberTimerManager();
            var update = (IEmberUpdate)timers;
            var calls = new List<int>();
            int self = 0, other = 0;
            self = timers.Interval(() => { timers.Cancel(self); timers.Cancel(other); }, 0);
            other = timers.Delay(() => calls.Add(-1), 0);
            for (int i = 0; i < 256; i++)
                timers.Interval(calls.Add, i, 0f, i % 2 + 1);
            update.Update();
            Assert.AreEqual(128, timers.ActiveCount);
            update.Update();
            Assert.AreEqual(0, timers.ActiveCount);
            Assert.AreEqual(384, calls.Count);
            for (int i = 0; i < calls.Count; i++)
                Assert.AreEqual(i < 256 ? i : (i - 256) * 2 + 1, calls[i]);
        }

        private sealed class Probe : IEmberManager
        {
            public static Probe Instance => null;
            internal Action Start, Stop;
            public void Init() => Start();
            public void Destroy() => Stop();
        }

        [Test]
        public void RollbackOnlyEnteredManagersAndRestart()
        {
            var collector = new EmberManagerCollector();
            var calls = new List<string>();
            var failure = new Exception("init probe");
            var a = new Probe { Start = () => calls.Add("A"), Stop = () => calls.Add("-A") };
            var b = new Probe
            {
                Start = () => { calls.Add("B"); throw failure; },
                Stop = () => { calls.Add("-B"); throw new Exception("cleanup probe"); }
            };
            var c = new Probe { Start = () => calls.Add("C"), Stop = () => calls.Add("-C") };
            var batch = new List<(IEmberManager, int)> { (a, 1), (b, 2), (c, 3) };
            LogAssert.Expect(LogType.Error, new Regex("Error initializing manager Probe: init probe"));
            Assert.AreSame(failure, Assert.Throws<Exception>(() => collector.InitializeCollected(batch)));
            Assert.AreEqual("Initialized", collector.Outcome(a));
            Assert.AreEqual("InitFailed", collector.Outcome(b));
            Assert.AreEqual("Pending", collector.Outcome(c));
            LogAssert.Expect(LogType.Error, new Regex("Error destroying manager Probe: cleanup probe"));
            Assert.Throws<AggregateException>(collector.DestroyAll);
            collector.DestroyAll();
            CollectionAssert.AreEqual(new[] { "A", "B", "-B", "-A" }, calls);
            calls.Clear();
            b.Start = () => calls.Add("B");
            b.Stop = () => { calls.Add("-B"); collector.DestroyAll(); };
            collector.InitializeCollected(batch);
            Assert.IsTrue(collector.BatchInitialized);
            collector.DestroyAll();
            collector.DestroyAll();
            CollectionAssert.AreEqual(new[] { "A", "B", "C", "-C", "-B", "-A" }, calls);
        }
    }
}

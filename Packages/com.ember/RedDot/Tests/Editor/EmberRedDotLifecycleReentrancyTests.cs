using System;
using System.Collections.Generic;
using System.Linq;
using Ember.RedDot.UI;
using NUnit.Framework;
using TMPro;
using UniRx;
using UnityEngine;

namespace Ember.RedDot.Tests
{
    public sealed class EmberRedDotLifecycleReentrancyTests
    {
        private readonly EmberRedDotNodeId _node = new("entry");
        private EmberRedDotDefinition Definition() => new(new[] { new EmberRedDotNodeDefinition(_node) },
            new[] { new EmberRedDotContributionDefinition(new("c"), _node, "data", "") });

        [TestCase("Activate", "Dispose")] [TestCase("Activate", "Activate")] [TestCase("Activate", "Deactivate")]
        [TestCase("Deactivate", "Dispose")] [TestCase("Deactivate", "Activate")] [TestCase("Deactivate", "Deactivate")]
        [TestCase("Invalidate", "Dispose")] [TestCase("Invalidate", "Activate")] [TestCase("Invalidate", "Deactivate")]
        [TestCase("Dispose", "Dispose")] [TestCase("Dispose", "Activate")] [TestCase("Dispose", "Deactivate")]
        public void RD_A01_SourceReleaseUsesNewestLifecycleAndDisposeIsTerminal(string outer, string inner)
        {
            using var host = new EmberRedDotHost(); var definition = Definition(); int oldLeases = 0, newLeases = 0, callbacks = 0;
            var next = new EmberRedDotSource("data", _ => EmberRedDotSample.Ready(new(7)), Observable.Create<EmberRedDotChange>(_ =>
            { newLeases++; return Disposable.Create(() => newLeases--); }));
            var previous = new EmberRedDotSource("data", _ => EmberRedDotSample.Ready(new(3)), Observable.Create<EmberRedDotChange>(_ =>
            {
                oldLeases++;
                return Disposable.Create(() =>
                {
                    oldLeases--; callbacks++;
                    if (inner == "Activate")
                    {
                        if (outer == "Dispose") Assert.Throws<ObjectDisposedException>(() => host.Activate(definition, new[] { next }));
                        else Assert.True(host.Activate(definition, new[] { next }).Succeeded);
                    }
                    else if (inner == "Dispose") host.Dispose(); else host.Deactivate();
                });
            }));
            Assert.True(host.Activate(definition, new[] { previous }).Succeeded);
            EmberRedDotActivationResult result = null;
            if (outer == "Activate") result = host.Activate(definition, new[] { next });
            else if (outer == "Invalidate") result = host.InvalidateConfiguration(new[] { new EmberRedDotDiagnostic("InvalidConfiguration", "fixture") });
            else if (outer == "Deactivate") host.Deactivate(); else host.Dispose();
            Assert.AreEqual(1, callbacks); Assert.AreEqual(0, oldLeases);
            bool active = outer != "Dispose" && inner == "Activate";
            Assert.AreEqual(active, host.IsActive); Assert.AreEqual(active ? 1 : 0, newLeases);
            Assert.AreEqual(active ? 1 : 0, host.SourceSubscriptionCount);
            Assert.AreEqual(active ? (long?)7 : null, host.Query(_node).TotalCount);
            if (result != null) Assert.False(result.Succeeded, "The superseded outer activation/import must not claim success.");
            host.Dispose(); Assert.False(host.IsActive); Assert.AreEqual(0, newLeases); Assert.AreEqual(0, host.SourceSubscriptionCount);
        }

        [Test] public void RD_A01_SubscriptionCanDisposeBeforeReturningItsLease()
        {
            using var host = new EmberRedDotHost(); int leases = 0;
            var source = new EmberRedDotSource("data", _ => EmberRedDotSample.Ready(new(9)), Observable.Create<EmberRedDotChange>(_ =>
            { leases++; host.Dispose(); return Disposable.Create(() => leases--); }));
            Assert.False(host.Activate(Definition(), new[] { source }).Succeeded);
            Assert.False(host.IsActive); Assert.AreEqual(0, leases); Assert.AreEqual(0, host.SourceSubscriptionCount);
            Assert.AreEqual("Disposed", host.Query(_node).Diagnostics.Single().Code);
        }

        [Test] public void RD_A01_SourceTerminationReleaseCanActivateNewGeneration()
        {
            using var host = new EmberRedDotHost(); using var changes = new Subject<EmberRedDotChange>(); var def = Definition(); int old = 0, nextCount = 0;
            var next = new EmberRedDotSource("data", _ => EmberRedDotSample.Ready(new(7)), Observable.Create<EmberRedDotChange>(_ =>
            { nextCount++; return Disposable.Create(() => nextCount--); }));
            var source = new EmberRedDotSource("data", _ => EmberRedDotSample.Ready(new(3)), Observable.Create<EmberRedDotChange>(observer =>
            { old++; var lease = changes.Subscribe(observer); return Disposable.Create(() => { old--; lease.Dispose(); host.Activate(def, new[] { next }); }); }));
            host.Activate(def, new[] { source }); changes.OnError(new Exception("source ended"));
            Assert.AreEqual(0, old); Assert.AreEqual(1, nextCount); Assert.True(host.IsActive); Assert.AreEqual(7, host.Query(_node).TotalCount);
            host.Dispose(); Assert.AreEqual(0, nextCount);
        }

        [TestCase("Special", "Dispose")] [TestCase("Special", "Suspend")] [TestCase("Special", "SameTarget")] [TestCase("Special", "NewTarget")]
        [TestCase("Text", "Dispose")] [TestCase("Text", "Suspend")] [TestCase("Text", "SameTarget")] [TestCase("Text", "NewTarget")]
        [TestCase("Number", "Dispose")] [TestCase("Number", "Suspend")] [TestCase("Number", "SameTarget")] [TestCase("Number", "NewTarget")]
        public void RD_A02_StandardTargetCallbacksCannotWriteAfterOwnershipChanges(string kind, string operation)
        {
            var owner = new GameObject("owner");
            var badge = new GameObject("badge"); badge.transform.SetParent(owner.transform);
            var dot = new GameObject("dot"); dot.transform.SetParent(badge.transform);
            var special = new GameObject("special"); special.transform.SetParent(badge.transform);
            var number = new GameObject("number", typeof(RectTransform), typeof(TextMeshProUGUI)); number.transform.SetParent(badge.transform);
            var text = new GameObject("text", typeof(RectTransform), typeof(TextMeshProUGUI)); text.transform.SetParent(badge.transform);
            var numberLabel = number.GetComponent<TMP_Text>(); var textLabel = text.GetComponent<TMP_Text>();
            using var source = new EmberRedDotManualSource("data"); using var host = new EmberRedDotHost();
            source.Set("", kind == "Special" ? EmberRedDotValue.Special("claim") : kind == "Text" ? EmberRedDotValue.Text("fresh") : new(7));
            host.Activate(Definition(), new[] { source });
            using var scope = new EUIRedDotBindingScope(host, owner); EUIRedDotTarget target = null; bool acted = false; int calls = 0;
            void Callback()
            {
                calls++; if (acted) return; acted = true;
                if (operation == "Dispose") scope.Dispose();
                else if (operation == "Suspend") scope.Suspend();
                else
                {
                    var replacement = operation == "SameTarget" ? target : new EUIRedDotTarget(badge, dot, numberLabel, textLabel, special);
                    scope.Bind("entry", _node, replacement, options: new EmberRedDotDisplayOptions(number: false, text: false, special: false));
                }
            }
            target = new EUIRedDotTarget(badge, dot, numberLabel, textLabel, special, _ => { Callback(); return "STALE"; }, _ => Callback(), _ => { Callback(); return "STALE"; });
            try
            {
                var old = scope.Bind("entry", _node, target); scope.Resume(); Assert.AreEqual(1, calls);
                bool replaced = operation is "SameTarget" or "NewTarget";
                Assert.AreEqual(replaced, badge.activeSelf); Assert.AreEqual(replaced, dot.activeSelf);
                Assert.False(special.activeSelf); Assert.False(number.activeSelf); Assert.False(text.activeSelf);
                Assert.AreEqual("", numberLabel.text); Assert.AreEqual("", textLabel.text);
                Assert.AreEqual(replaced ? 1 : 0, host.ObserverCount);
                if (replaced) { old.Dispose(); Assert.True(dot.activeSelf); Assert.AreEqual(1, scope.BindingCount); }
                if (operation == "Suspend") { scope.Resume(); Assert.True(badge.activeSelf); Assert.AreEqual(1, host.ObserverCount); }
            }
            finally { scope.Dispose(); UnityEngine.Object.DestroyImmediate(owner); }
        }
    }
}

using System;
using Ember.RedDot.UI;
using NUnit.Framework;
using UnityEngine;

namespace Ember.RedDot.Tests
{
    public sealed class EmberRedDotScopeTests
    {
        private sealed class Presenter : IEmberRedDotPresenter
        {
            public GameObject Root { get; }
            public bool IsAlive => Root;
            internal Action Callback;
            internal int Presents, Clears;
            public Presenter(GameObject root) { Root = root; }
            public void Present(EmberRedDotPresentation presentation) { Presents++; Callback?.Invoke(); }
            public void Clear() { Clears++; }
        }
        [Test] public void FirstSynchronousPresentationRebindPreservesReplacementAndOldLeaseCannotClearIt()
        {
            var owner = new GameObject("scope owner"); var badge = new GameObject("badge"); badge.transform.SetParent(owner.transform);
            using var source = new EmberRedDotManualSource("data"); using var host = new EmberRedDotHost();
            var node = new EmberRedDotNodeId("node"); host.Activate(new(new[] { new EmberRedDotNodeDefinition(node) },
                new[] { new EmberRedDotContributionDefinition(new("c"), node, "data", "") }), new[] { source });
            using var scope = new EUIRedDotBindingScope(host, owner); var first = new Presenter(badge); var next = new Presenter(badge);
            bool replaced = false; IDisposable replacement = null;
            first.Callback = () => { if (replaced) return; replaced = true; replacement = scope.Bind("entity", node, next); };
            try
            {
                scope.Resume(); var old = scope.Bind("entity", node, first); Assert.AreEqual(1, host.ObserverCount);
                int clears = next.Clears; old.Dispose(); Assert.AreEqual(clears, next.Clears);
                source.Set("", new(3)); Assert.AreEqual(2, next.Presents); Assert.AreEqual(1, scope.BindingCount);
                replacement.Dispose(); Assert.AreEqual(0, host.ObserverCount); Assert.AreEqual(clears + 1, next.Clears);
            }
            finally { scope.Dispose(); UnityEngine.Object.DestroyImmediate(owner); }
        }
        [Test] public void OwnerRootAncestorOutsideAndDuplicateOwnerAreRejected()
        {
            var owner = new GameObject("owner"); var badge = new GameObject("badge"); badge.transform.SetParent(owner.transform);
            var outsider = new GameObject("outside"); using var scope = new EUIRedDotBindingScope(null, owner); using var other = new EUIRedDotBindingScope(null, owner);
            try
            {
                Assert.Throws<ArgumentException>(() => scope.Bind("root", new("n"), new Presenter(owner)));
                Assert.Throws<ArgumentException>(() => scope.Bind("outside", new("n"), new Presenter(outsider)));
                scope.Bind("entry", new("n"), new Presenter(badge));
                Assert.Throws<InvalidOperationException>(() => other.Bind("entry", new("n"), new Presenter(badge)));
                scope.Unbind("entry"); other.Bind("entry", new("n"), new Presenter(badge)); Assert.AreEqual(1, other.BindingCount);
            }
            finally { scope.Dispose(); other.Dispose(); UnityEngine.Object.DestroyImmediate(owner); UnityEngine.Object.DestroyImmediate(outsider); }
        }
    }
}

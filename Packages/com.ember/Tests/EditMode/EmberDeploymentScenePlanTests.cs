using System;
using System.Linq;
using Ember.Core.Editor;
using NUnit.Framework;
using Entry = Ember.Core.Editor.EmberBuildSceneDeclarations.Entry;

namespace Ember.UI.Tests
{
    public sealed class EmberDeploymentScenePlanTests
    {
        private const string Sample = "Assets/Scenes/SampleScene.unity";
        private const string Custom = "Assets/GameOther/Customer.unity";
        private const string Disabled = "Assets/Scenes/Disabled.unity";
        private const string Managed = "Assets/Game/Scenes/Old.unity";
        private static readonly (string Path, string Guid, bool Enabled)[] Source =
        {
            (Sample, "10000000000000000000000000000001", true),
            (Managed, "20000000000000000000000000000002", true),
            (Disabled, "30000000000000000000000000000003", false),
            (Custom, "40000000000000000000000000000004", true)
        };

        private static string ResolvePath(string guid) => Source.FirstOrDefault(r => r.Guid == guid).Path;
        private static string ResolveGuid(string path) => Source.FirstOrDefault(r => r.Path == path).Guid;

        [Test]
        public void FullReplacementPreviewsEachDisableAndPreservesExternalOrderAndIdentity()
        {
            var source = Source.ToArray();
            var plan = EmberSceneModeService.ReviewDeploymentRows(source, Array.Empty<Entry>(), ResolvePath, ResolveGuid);
            CollectionAssert.AreEqual(new[] { Sample, Custom }, plan.DecisionPaths);
            StringAssert.Contains(Sample, plan.Message);
            StringAssert.Contains(Custom, plan.Message);
            StringAssert.DoesNotContain(Disabled, plan.Message);
            var retained = plan.Retained;
            CollectionAssert.AreEqual(new[] { Sample, Disabled, Custom }.Select(ResolveGuid), retained.Select(r => r.guid.ToString()));
            Assert.IsTrue(retained.All(r => !r.enabled));
            CollectionAssert.AreEqual(Source, source);
        }

        [Test]
        public void DeclaredExternalAndMovedOwnerCannotBeSilentlyDisabled()
        {
            var owners = new[]
            {
                new Entry { owner = "customer", guid = ResolveGuid(Custom), lastPath = Custom, enabled = true },
                new Entry { owner = "moved", guid = ResolveGuid(Sample), lastPath = Managed, enabled = true }
            };
            var plan = EmberSceneModeService.ReviewDeploymentRows(Source, owners, ResolvePath, ResolveGuid);
            var error = Assert.Throws<InvalidOperationException>(() => plan.RequireValid());
            StringAssert.Contains("customer", error.Message);
            StringAssert.Contains("moved", error.Message);
            Assert.Throws<InvalidOperationException>(() => { _ = plan.Retained; });
        }

        [Test]
        public void CollectsBrokenReferencesBeforeReplacementAndIgnoresRetiredManagedRows()
        {
            var source = Source.Append(Source[0]).ToArray();
            var plan = EmberSceneModeService.ReviewDeploymentRows(source,
                new[] { new Entry { owner = "retired", guid = ResolveGuid(Managed), lastPath = Managed } },
                id => id == ResolveGuid(Managed) || id == ResolveGuid(Disabled) ? "" : ResolvePath(id),
                path => path == Custom ? ResolveGuid(Sample) : ResolveGuid(path));
            var error = Assert.Throws<InvalidOperationException>(() => plan.RequireValid());
            foreach (var path in new[] { Sample, Custom, Disabled }) StringAssert.Contains(path, error.Message);
            StringAssert.DoesNotContain(Managed, error.Message);
        }
    }
}

using System.Collections;
using System.Diagnostics;
using Ember.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Ember.Resource.Tests
{
    public sealed class ResourcesProviderTests
    {
        private const string PATH = "LineBreaking Leading Characters";

        private static void RequireSample()
        {
            if (!Resources.Load<TextAsset>(PATH))
                Assert.Ignore("This project does not include the TMP line breaking sample.");
        }

        [UnityTest]
        public IEnumerator ManagerReadyBeforeAsyncDeliveryAndStandaloneHandleOutlivesRegistration()
        {
            RequireSample();
            Assert.IsFalse(EmberServiceLocator.IsRegistered<IResourceProvider>());
            var manager = new EmberResourceManager();
            var provider = new ResourcesProvider(true);
            try
            {
                Assert.IsFalse(manager.IsInitialized);
                manager.Initialize(provider);
                Assert.IsTrue(manager.IsInitialized);
                using var file = manager.LoadFileAsync(PATH);
                using var asset = manager.LoadAssetHandle<TextAsset>(PATH);
                Assert.IsFalse(asset.IsDone || file.IsDone);
                Assert.AreEqual(1, provider.StartedRequestCount);
                yield return Wait(provider);
                Assert.IsTrue(asset.Succeeded && file.Succeeded);
                ((IEmberManager)manager).Destroy();
                Assert.IsFalse(manager.IsInitialized);
                CollectionAssert.AreEqual(asset.Asset.bytes, file.GetBytes());
            }
            finally { ((IEmberManager)manager).Destroy(); }
        }

        [Test]
        public void DefaultAndInvalidPathsRemainInline()
        {
            var provider = new ResourcesProvider();
            bool called = false;
            provider.LoadAssetAsync<TextAsset>(PATH, _ => called = true);
            Assert.IsTrue(called);
            using var asset = provider.LoadAssetHandle<TextAsset>(PATH);
            using var file = provider.LoadFileAsync(PATH);
            Assert.IsTrue(asset.IsDone && file.IsDone);
            Assert.Zero(provider.StartedRequestCount);
            provider = new ResourcesProvider(true);
            using var invalid = provider.LoadFileAsync("");
            Assert.IsTrue(invalid.IsDone && !invalid.Succeeded);
            Assert.Zero(provider.PendingRequestCount);
        }

        [UnityTest]
        public IEnumerator AssetFileAndCallbackShareOneRequestWithIndependentCancellation()
        {
            RequireSample();
            var provider = new ResourcesProvider(true);
            int calls = 0;
            TextAsset result = null;
            using var cancelled = provider.LoadAssetHandle<TextAsset>(PATH);
            using var disposed = provider.LoadFileAsync(PATH);
            using var file = provider.LoadFileAsync(PATH);
            using var other = provider.LoadAssetHandle<TextAsset>(PATH);
            provider.LoadAssetAsync<TextAsset>(PATH, value => { result = value; calls++; });
            Assert.IsFalse(file.IsDone || other.IsDone);
            Assert.AreEqual(1, provider.StartedRequestCount);
            cancelled.Cancel();
            disposed.Dispose();
            Assert.IsTrue(cancelled.IsCancelled && disposed.IsCancelled && disposed.IsDisposed);
            Assert.AreEqual(1, provider.PendingRequestCount);
            yield return Wait(provider);
            Assert.AreEqual(1, calls);
            Assert.IsNull(cancelled.Asset);
            Assert.IsFalse(disposed.Succeeded);
            Assert.IsTrue(other.Succeeded && file.Succeeded, file.Error);
            Assert.AreSame(result, other.Asset);
            CollectionAssert.AreEqual(result.bytes, file.GetBytes());
            file.Dispose();
            Assert.IsTrue(other.Succeeded);
        }

        [UnityTest]
        public IEnumerator LastCancellationAndDifferentTypesCreateFreshRequests()
        {
            RequireSample();
            var provider = new ResourcesProvider(true);
            using var abandoned = provider.LoadFileAsync(PATH);
            int callbacks = 0;
            abandoned.Completed += _ => callbacks++;
            abandoned.Cancel();
            Assert.Zero(provider.PendingRequestCount);
            using var retry = provider.LoadFileAsync(PATH);
            using var generic = provider.LoadAssetHandle<Object>(PATH);
            Assert.AreEqual(3, provider.StartedRequestCount);
            Assert.AreEqual(2, provider.PendingRequestCount);
            yield return Wait(provider);
            Assert.AreEqual(1, callbacks);
            Assert.IsTrue(abandoned.IsCancelled && !abandoned.Succeeded);
            Assert.IsTrue(retry.Succeeded && generic.Asset is TextAsset);
        }

        [UnityTest]
        public IEnumerator MissingFileCanRetryInsideCompletion()
        {
            const string missing = "EmberTests/__missing_resource_6f08";
            var provider = new ResourcesProvider(true);
            using var file = provider.LoadFileAsync(missing);
            EmberFileHandle retry = null;
            try
            {
                file.Completed += _ => retry = provider.LoadFileAsync(missing);
                yield return Wait(provider);
                Assert.AreEqual(2, provider.StartedRequestCount);
                Assert.IsTrue(file.IsDone && !file.Succeeded);
                Assert.IsTrue(retry != null && retry.IsDone && !retry.Succeeded);
            }
            finally { retry?.Dispose(); }
        }

        [UnityTest]
        public IEnumerator ReentrantCancellationDoesNotDrainNewRequest()
        {
            RequireSample();
            var provider = new ResourcesProvider(true);
            using var asset = provider.LoadAssetHandle<TextAsset>(PATH);
            using var file = provider.LoadFileAsync(PATH);
            EmberFileHandle later = null;
            asset.Completed += _ =>
            {
                later = provider.LoadFileAsync(PATH);
                file.Cancel();
            };
            try
            {
                yield return Wait(provider);
                Assert.IsTrue(file.IsCancelled);
                Assert.IsTrue(later != null && later.Succeeded);
                Assert.AreEqual(2, provider.StartedRequestCount);
            }
            finally { later?.Dispose(); }
        }

        private static IEnumerator Wait(ResourcesProvider provider)
        {
            var timer = Stopwatch.StartNew();
            while (provider.PendingRequestCount > 0 && timer.Elapsed.TotalSeconds < 10)
                yield return null;
            Assert.Zero(provider.PendingRequestCount, "ResourceRequest timeout");
        }
    }
}

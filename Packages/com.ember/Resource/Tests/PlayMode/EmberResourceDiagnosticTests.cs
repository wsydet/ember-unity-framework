#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using D = Ember.Core.EmberDiagnostics;

namespace Ember.Resource.Tests
{
    public sealed class EmberResourceDiagnosticTests
    {
        [UnityTest]
        public IEnumerator SharedBatchHasIndependentReceipts()
        {
            const string PATH = "LineBreaking Leading Characters";
            if (!Resources.Load<TextAsset>(PATH)) Assert.Ignore("TMP sample unavailable");
            D.Reset(true);
            D.Collect(true);
            try
            {
                var provider = new ResourcesProvider(true);
                using var first = provider.LoadAssetHandle<TextAsset>(PATH);
                using var second = provider.LoadFileAsync(PATH);
                first.Cancel();
                Assert.AreEqual(1, provider.PendingRequestCount);
                Assert.AreEqual(1, provider.StartedRequestCount);
                Assert.IsFalse(D.Resources.Rows.Any(r => r.Contains("释放")));
                for (int i = 0; i < 180 && !second.IsDone; i++) yield return null;
                Assert.IsTrue(second.Succeeded);
                first.Dispose();
                second.Dispose();
                Assert.AreEqual(1, D.Resources.Rows.Count(r => r.Contains("后端完成")));
                Assert.AreEqual(2, D.Resources.Rows.Count(r => r.Contains("释放句柄")));
                Assert.IsTrue(D.Resources.Rows.Any(r => r.Contains("合并")));
                TestContext.WriteLine(string.Join("\n", D.Resources.Rows));
            }
            finally { D.Reset(false); }
        }
    }
}
#endif

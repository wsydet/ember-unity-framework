using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ember.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Ember.RuntimeBlueprint.Tests
{
    public sealed class EmberDevelopmentTests
    {
        #region 内部方法
        private static EmberCreationPlan.Request Module(string name) => new()
        {
            Name = name, Type = name + "Module", Space = "Game." + name, Purpose = "隔离验证", Order = 1
        };
        #endregion

        #region 外部方法
        [TestCase(true)]
        [TestCase(false)]
        public void WizardSerializesOnlyDraftAndOriginalScope(bool manager)
        {
            var request = Module("Draft");
            request.Manager = request.Shared = manager;
            request.Enabled = !manager;
            request.Order = manager ? 650 : 3;
            var window = ScriptableObject.CreateInstance<EmberCreationWizard>();
            var restored = ScriptableObject.CreateInstance<EmberCreationWizard>();
            try
            {
                const System.Reflection.BindingFlags FLAGS =
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var type = typeof(EmberCreationWizard);
                var input = type.GetField("_input", FLAGS);
                var scope = type.GetField("_scope", FLAGS);
                input.SetValue(window, request);
                scope.SetValue(window, "original-scope");
                type.GetField("_message", FLAGS).SetValue(window, "stale");
                var json = EditorJsonUtility.ToJson(window);
                StringAssert.DoesNotContain("\"_plan\"", json);
                StringAssert.DoesNotContain("\"_message\"", json);
                StringAssert.DoesNotContain("\"_scroll\"", json);
                EditorJsonUtility.FromJsonOverwrite(json, restored);
                Assert.AreEqual(request, input.GetValue(restored));
                Assert.AreEqual("original-scope", scope.GetValue(restored));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(window);
                UnityEngine.Object.DestroyImmediate(restored);
            }
        }

        [Test]
        public void CompiledSourcesAndPartial()
        {
            foreach (var type in new[] { typeof(EmberTimeManager), typeof(EmberNode), typeof(EmberCanvas) })
            {
                var hits = EmberSourceIndex.Find(new EmberNode(1, 1, type));
                if (type == typeof(EmberCanvas)) Assert.Greater(hits.Length, 1);
                Assert.IsNotEmpty(hits);
                foreach (var h in hits)
                {
                    Assert.AreEqual(h.Path, AssetDatabase.GUIDToAssetPath(h.Guid));
                    StringAssert.Contains(type.Name, File.ReadLines(h.Path).ElementAt(h.Line - 1));
                    TestContext.WriteLine($"{type.FullName} {h.Path}:{h.Line}");
                }
            }
        }

        [Test]
        public void ExplicitTraceMethodHasCompiledDeclaration()
        {
            var hit = EmberSourceIndex.TraceRecord();
            StringAssert.Contains("void Record(", File.ReadLines(hit.Path).ElementAt(hit.Line - 1));
            TestContext.WriteLine($"{hit.Path}:{hit.Line} {hit.Signature}");
        }

        [Test]
        public void AssemblyAndNamespaceCannotFallBack()
        {
            Assert.Throws<IOException>(() => EmberSourceIndex.Resolve("Ember.Core.Runtime", typeof(EmberCanvas).FullName));
            Assert.Throws<IOException>(() => EmberSourceIndex.Resolve("unloaded", typeof(EmberCanvas).FullName));
            Assert.Throws<IOException>(() => EmberSourceIndex.Find(new EmberNode(1, 1, typeof(string))));
            string code = "namespace One { class A {} } namespace Two {\n#if ENABLED\npartial class A {}\n#endif\n}";
            var hits = EmberDeclarations.Parse(code, new[] { "ENABLED" }).ToArray();
            CollectionAssert.AreEqual(new[] { "One.A", "Two.A" }, hits.Select(x => x.name));
            Assert.AreEqual(1, EmberDeclarations.Parse(code, Array.Empty<string>()).Count());
        }

        [TestCase("../Outside")]
        [TestCase("class")]
        [TestCase("NUL")]
        [TestCase("Bad Name")]
        [TestCase("Editor")]
        [TestCase("Test\n")]
        public void RejectIllegalTargets(string name)
        {
            Assert.Throws<InvalidOperationException>(() => EmberCreationPlan.Validate(Module(name)));
        }

        [Test]
        public void DefaultOffAndReservedPhase()
        {
            var r = Module("Sandbox");
            Assert.IsFalse(r.Enabled);
            EmberCreationPlan.Validate(r);
            r.Order = ModulePhase.Framework;
            Assert.Throws<InvalidOperationException>(() => EmberCreationPlan.Validate(r));
            r.Manager = true;
            r.Order = 650;
            r.Type = "EmberSandboxManager";
            r.Space = "Ember.Sandbox";
            Assert.Throws<InvalidOperationException>(() => EmberCreationPlan.Validate(r));
            r.Shared = true;
            EmberCreationPlan.Validate(r);
        }

        [Test]
        public void ConsumerCanNeverRequestManager()
        {
            EmberCreationPlan.CheckRole(false, false);
            Assert.Throws<InvalidOperationException>(() => EmberCreationPlan.CheckRole(true, false));
        }

        [Test]
        public void PartialFailurePreservesExternalChanges()
        {
            string stage = "Library/EmberCreate-" + Guid.NewGuid().ToString("N");
            Assert.IsFalse(Directory.Exists(stage));
            Directory.CreateDirectory(stage);
            string first = stage + "/first", second = stage + "/second";
            using (var stream = File.Open(first, FileMode.CreateNew)) stream.WriteByte(1);
            using (var stream = File.Open(second, FileMode.CreateNew)) stream.WriteByte(2);
            Assert.Throws<IOException>(() => File.Open(first, FileMode.CreateNew));
            EmberCreationPlan.Recover(stage, new Dictionary<string, byte[]> { [first] = new byte[] { 1 }, [second] = new byte[] { 1 } });
            Assert.IsFalse(File.Exists(first));
            CollectionAssert.AreEqual(new byte[] { 2 }, File.ReadAllBytes(second));
            EmberCreationPlan.Recover(stage, new Dictionary<string, byte[]> { [second] = new byte[] { 2 } });
            Assert.IsFalse(Directory.Exists(stage));
        }
        #endregion
    }
}

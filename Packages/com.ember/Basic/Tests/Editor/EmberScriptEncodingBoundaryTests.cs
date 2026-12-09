// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.IO;
using System.Text;
using NUnit.Framework;

namespace Ember.Basic.Editor.Tests
{
    public sealed class EmberScriptEncodingBoundaryTests
    {
        #region 内部参数
        private string _root;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private string CreateScript(string relative)
        {
            string path = Path.Combine(_root, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, "// 保留原字节\n", new UTF8Encoding(false));
            return path;
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        [SetUp] public void Setup()
        {
            _root = Path.Combine(Path.GetTempPath(), "EmberEncodingBoundary-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
        }

        [TearDown] public void Teardown()
        {
            if (Directory.Exists(_root)) Directory.Delete(_root, true);
        }

        [TestCase("Assets/Game/Module/Example.cs")]
        [TestCase("Assets/GameResource/Generated/Example.cs")]
        [TestCase("Assets/Editor/Example.cs")]
        [TestCase("Assets/Ember/Editor/Example.cs")]
        public void ExplicitProjectRootsAllowExistingScriptsWithoutWriting(string relative)
        {
            string path = CreateScript(relative);
            byte[] before = File.ReadAllBytes(path);
            Assert.IsTrue(ScriptEncodingPostprocessor.TryResolveOwnedScript(relative, _root, null, out string actual));
            Assert.AreEqual(Path.GetFullPath(path), actual);
            CollectionAssert.AreEqual(before, File.ReadAllBytes(path));
        }

        [TestCase("Packages/other.package/Editor/Example.cs")]
        [TestCase("Library/PackageCache/com.ember@hash/Example.cs")]
        [TestCase("Assets/ThirdParty/Example.cs")]
        [TestCase("Assets/Plugins/Example.cs")]
        [TestCase("Assets/Unknown/Example.cs")]
        [TestCase("Assets/GameElsewhere/Example.cs")]
        [TestCase("Packages/com.ember/Templates~/base/Example.cs")]
        [TestCase("Assets/Game/.hidden/Example.cs")]
        public void UnknownDependenciesAndSnapshotsKeepOriginalBytes(string relative)
        {
            string path = CreateScript(relative);
            byte[] before = File.ReadAllBytes(path);
            Assert.IsFalse(ScriptEncodingPostprocessor.TryResolveOwnedScript(relative, _root,
                Path.Combine(_root, "Packages", "com.ember"), out _));
            CollectionAssert.AreEqual(before, File.ReadAllBytes(path));
        }

        [Test] public void FrameworkRequiresEmbeddedIdentityAndExactInProjectLocation()
        {
            const string relative = "Packages/com.ember/Basic/Example.cs";
            string path = CreateScript(relative);
            Assert.IsFalse(ScriptEncodingPostprocessor.TryResolveOwnedScript(relative, _root, null, out _),
                "Local/Git/Registry package identities must not supply an Embedded root.");
            Assert.IsFalse(ScriptEncodingPostprocessor.TryResolveOwnedScript(relative, _root,
                Path.Combine(_root, "External", "com.ember"), out _));
            Assert.IsTrue(ScriptEncodingPostprocessor.TryResolveOwnedScript(relative, _root,
                Path.Combine(_root, "Packages", "com.ember"), out string actual));
            Assert.AreEqual(Path.GetFullPath(path), actual);
        }

        [TestCase("Assets/Game/../ThirdParty/Example.cs")]
        [TestCase("Assets/Game/./Example.cs")]
        [TestCase("Assets\\Game\\Example.cs")]
        [TestCase("Assets/Game//Example.cs")]
        [TestCase("Assets/Game/Example.txt")]
        [TestCase("Assets/Game/Missing.cs")]
        public void AmbiguousOrMissingPathsAreRejected(string relative)
        {
            Assert.IsFalse(ScriptEncodingPostprocessor.TryResolveOwnedScript(relative, _root, null, out _));
        }

        [Test] public void AbsolutePathIsRejected()
        {
            string path = CreateScript("Assets/Game/Example.cs");
            Assert.IsFalse(ScriptEncodingPostprocessor.TryResolveOwnedScript(path, _root, null, out _));
        }
        #endregion
    }
}

using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Ember.Core.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Ember.UI.Tests
{
    public sealed class EmberProjectFontDirtyEditTests
    {
        [Test]
        public void SnapshotOnlyActionsKeepImportedFontTextureReadOnlyAndRejectAuthorAssets()
        {
            const string source = "Assets/GameResource/Resources/UI/Common/Fonts/DefaultLight/LiberationSans.ttf";
            string root = "Assets/EmberFontDirtyContract" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", Path.GetFileName(root));
            try
            {
                string path = root + "/Font.ttf";
                Assert.That(AssetDatabase.CopyAsset(source, path), Is.True);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                var font = AssetDatabase.LoadMainAssetAtPath(path);
                var texture = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Texture2D>().Single();
                string bytes = Convert.ToBase64String(File.ReadAllBytes(path));
                string meta = Convert.ToBase64String(File.ReadAllBytes(path + ".meta"));
                EditorUtility.SetDirty(texture);
                var type = typeof(EmberProjectOperationService).Assembly.GetType("Ember.Core.Editor.EmberProjectDirtyAssets", true);
                var readOnly = type.GetMethod("ReadOnlyFor", BindingFlags.Static | BindingFlags.NonPublic);
                var describe = type.GetMethod("Describe", BindingFlags.Static | BindingFlags.NonPublic);
                foreach (string action in new[] { "bump", "parent_sync" })
                    Assert.That(readOnly.Invoke(null, new object[] { texture, action, "base" }), Is.EqualTo(true), action);
                string description = (string)describe.Invoke(null, new object[] { texture });
                Assert.That(description, Does.Contain("GlobalObjectId").And.Contain(":pixels:").And.Contain(":backing:").And.Contain(":meta:"));
                Assert.That(EditorUtility.IsDirty(texture), Is.True);
                Assert.That(Convert.ToBase64String(File.ReadAllBytes(path)), Is.EqualTo(bytes));
                Assert.That(Convert.ToBase64String(File.ReadAllBytes(path + ".meta")), Is.EqualTo(meta));
                EditorUtility.SetDirty(font);
                foreach (string action in new[] { "bump", "parent_sync" })
                    Assert.That(readOnly.Invoke(null, new object[] { texture, action, "base" }), Is.EqualTo(false), "Author font dirty: " + action);
                var authorTexture = new Texture2D(2, 2);
                try
                {
                    foreach (string action in new[] { "bump", "parent_sync" })
                        Assert.That(readOnly.Invoke(null, new object[] { authorTexture, action, "base" }), Is.EqualTo(false), "Author texture: " + action);
                }
                finally { UnityEngine.Object.DestroyImmediate(authorTexture); }
            }
            finally { AssetDatabase.DeleteAsset(root); }
        }
    }
}

using System.Linq;
using Ember.LevelAuthoring.Editor;
using NUnit.Framework;
using UnityEngine;

namespace Ember.LevelAuthoring.Tests
{
    internal sealed class EmberWorkbenchGUITests
    {
        #region 外部方法
        [TestCase(1f)]
        [TestCase(1.5f)]
        [TestCase(2f)]
        public void ThumbnailKeepsLogicalSizeAndPadding(float scale)
        {
            var row = new Rect(8, 10, 200, 46);
            var thumbnail = EmberWorkbenchGUI.Thumbnail(row, scale);
            Assert.AreEqual(36 * scale, thumbnail.width * scale);
            Assert.AreEqual(thumbnail.width, thumbnail.height);
            Assert.AreEqual(row.center.y, thumbnail.center.y, .5f / scale + .001f);
            Assert.AreEqual(Mathf.Round(thumbnail.y * scale), thumbnail.y * scale, .001f);
            Assert.GreaterOrEqual((thumbnail.x - row.x) * scale, 6);
            Assert.LessOrEqual(EmberWorkbenchGUI.Thumbnail(new Rect(0, 0, 64, 24), scale).height, 16);
        }

        [Test]
        public void NativeControlsRequireNoOdinAssembly()
        {
            var references = typeof(EmberWorkbenchGUI).Assembly.GetReferencedAssemblies();
            Assert.IsFalse(references.Any(a => a.Name.Contains("Sirenix") || a.Name.Contains("Odin")));
        }
        #endregion
    }
}

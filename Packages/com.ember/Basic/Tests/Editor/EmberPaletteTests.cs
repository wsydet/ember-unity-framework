// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
// Package: com.ember

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Ember.Basic.Editor.Tests
{
    public class EmberPaletteTests
    {
        [Test]
        public void DefaultsMatchReference()
        {
            var pairs = EmberPaletteWindow.Defaults();
            Assert.AreEqual(14, pairs.Length);
            var colors = pairs.SelectMany(p => new[] { p.a, p.b }).Select(ColorUtility.ToHtmlStringRGB);
            Assert.AreEqual("5BCEFA F5A9B8 B3D7ED 643521 555D50 F4C2C3 F16258 A6CF7E 1ABFD5 FE8B43 " +
                "0A0C0F C88FFF 93B5DB 74070E E3ADBF 43454A 000000 50C4D3 E5BF67 4A7C4D " +
                "9B1C22 11599D 6F3B57 F5EACC 7AA6C7 3D221C 012DA6 FBD53C", string.Join(" ", colors));
        }

        [Test]
        public void FormatsAndPersonalLibraryRoundTrip()
        {
            var pair = EmberPaletteWindow.Defaults()[1].Copy();
            pair.favorite = true;
            var data = new EmberPaletteWindow.Library();
            data.custom.Add(pair);
            data.stars.Add("B3D7ED643521");
            var loaded = JsonUtility.FromJson<EmberPaletteWindow.Library>(JsonUtility.ToJson(data));
            Assert.IsTrue(loaded.custom[0].favorite);
            Assert.AreEqual("海盐蓝", loaded.custom[0].first);
            Assert.AreEqual(data.stars, loaded.stars);
            var color = loaded.custom[0].a;
            Assert.AreEqual("#B3D7ED", EmberPaletteWindow.Format(color, 0));
            Assert.AreEqual("rgb(179, 215, 237)", EmberPaletteWindow.Format(color, 1));
            Assert.AreEqual("new Color32(179, 215, 237, 255)", EmberPaletteWindow.Format(color, 2));
        }

        [Test]
        public void MixedTargetsPreserveAlphaAndUndoTogether()
        {
            var a = new GameObject("Image", typeof(RectTransform));
            var b = new GameObject("Text", typeof(RectTransform));
            try
            {
                Assert.IsNull(EmberPaletteWindow.Target(a));
                var image = a.AddComponent<Image>();
                var text = b.AddComponent<TextMeshProUGUI>();
                image.color = new Color(1, 1, 1, .25f);
                text.color = new Color(1, 1, 1, .75f);
                var targets = new List<Graphic> { EmberPaletteWindow.Target(a), EmberPaletteWindow.Target(b) };
                Undo.IncrementCurrentGroup();
                Assert.AreEqual(2, EmberPaletteWindow.Apply(targets, Color.red));
                Assert.AreEqual(new Color(1, 0, 0, .25f), image.color);
                Assert.AreEqual(new Color(1, 0, 0, .75f), text.color);
                Assert.AreEqual(0, EmberPaletteWindow.Apply(targets, Color.red));
                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                Assert.AreEqual(new Color(1, 1, 1, .25f), image.color);
                Assert.AreEqual(new Color(1, 1, 1, .75f), text.color);
            }
            finally
            {
                Object.DestroyImmediate(a);
                Object.DestroyImmediate(b);
            }
        }
    }
}

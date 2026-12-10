using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace Ember.UI.Tests
{
    /// <summary>
    /// 弹窗毛玻璃遮罩的过渡契约：透明度走遮罩自身的 CanvasGroup（玻璃面颜色保持恒定，
    /// shader 的 tint/模糊混合比例才不会随透明度漂移），模糊强度单独从 0 拉起。
    /// 这里覆盖可同步断言的接线，逐帧节奏靠 PlayMode 自检。
    /// </summary>
    public sealed class EUIBackdropMaskFadeEditTests
    {
        private static readonly System.Type SessionType = typeof(EUIPage).Assembly.GetType("Ember.UI.EUIBackdropMaskSession");
        private static readonly Color Tint = new(0f, 0f, 0f, 0.5f);

        private sealed class FakeBlurLease : IEUIBackdropLease, IEUIBackdropBlurControl
        {
            public Texture Texture => Texture2D.whiteTexture;
            public bool IsReady => true;
            public bool IsDisposed { get; private set; }
            public int Generation => 1;
            public int TextureVersion => 1;
            public string Diagnostic => "Test lease";
            public float BlurScale { get; set; } = 1f;
            public int Invalidations;
            public void Invalidate() { Invalidations++; }
            public void Freeze() { }
            public void Dispose() { IsDisposed = true; }
        }

        private sealed class FakeBlurProvider : IEUIBackdropProvider
        {
            public readonly FakeBlurLease Lease = new();
            public IEUIBackdropLease Acquire(in EUIBackdropRequest request) => Lease;
            public void MarkOrderDirty() { }
        }

        private static GameObject NewMask(out Component session)
        {
            var mask = new GameObject("Pooled mask", typeof(RectTransform), typeof(Image));
            session = mask.AddComponent(SessionType);
            return mask;
        }

        private static void Configure(Component session, Color tint)
        {
            SessionType.GetMethod("Configure").Invoke(session,
                new object[] { null, 1500, EUIMaskEffect.Solid, null, tint });
        }

        private static float CanvasAlpha(GameObject mask)
        {
            var group = mask.GetComponent<CanvasGroup>();
            return group ? group.alpha : 1f;
        }

        [Test]
        public void Configure_AppliesFullTintAndFullAlpha_ForInstantShowPaths()
        {
            var mask = NewMask(out var session);
            try
            {
                Configure(session, Tint);
                Assert.That(mask.GetComponent<Image>().color.a, Is.EqualTo(Tint.a).Within(0.001f));
                Assert.That(CanvasAlpha(mask), Is.EqualTo(1f).Within(0.001f),
                    "没有显式占位的遮罩（刷新/重新显示）必须保持原来的即时显隐");
            }
            finally { Object.DestroyImmediate(mask); }
        }

        [Test]
        public void AlphaFade_UsesCanvasGroup_SoGlassTintAndBlurMixStayConstant()
        {
            var mask = NewMask(out var session);
            try
            {
                Configure(session, Tint);
                SessionType.GetMethod("SetAlpha").Invoke(session, new object[] { 0f });
                Assert.That(CanvasAlpha(mask), Is.Zero, "打开前必须整体透明占位");

                SessionType.GetMethod("SetAlpha").Invoke(session, new object[] { 0.4f });
                Assert.That(CanvasAlpha(mask), Is.EqualTo(0.4f).Within(0.001f));
                Assert.That(mask.GetComponent<Image>().color.a, Is.EqualTo(Tint.a).Within(0.001f),
                    "玻璃面颜色必须保持恒定，否则 shader 会随透明度改变 tint/模糊的混合比例");
            }
            finally { Object.DestroyImmediate(mask); }
        }

        [Test]
        public void ZeroDurationFade_ConvergesImmediately_SoOptOutStaysInstant()
        {
            var mask = NewMask(out var session);
            try
            {
                Configure(session, Tint);
                SessionType.GetMethod("SetAlpha").Invoke(session, new object[] { 0f });
                SessionType.GetMethod("FadeAsync").Invoke(session, new object[] { 1f, 0f });
                Assert.That(CanvasAlpha(mask), Is.EqualTo(1f).Within(0.001f),
                    "PopupMaskFadeDuration = 0 且页面无过渡时长时必须立即恢复满不透明");
            }
            finally { Object.DestroyImmediate(mask); }
        }

        [Test]
        public void BlurStrength_IsRampedSeparately_AndForcesRecapture()
        {
            var previous = EUIBackdrop.Provider;
            var provider = new FakeBlurProvider();
            EUIBackdrop.Provider = provider;
            var mask = new GameObject("Blur mask", typeof(RectTransform), typeof(Image));
            var session = mask.AddComponent(SessionType);
            try
            {
                SessionType.GetMethod("Configure").Invoke(session,
                    new object[] { null, 1500, EUIMaskEffect.Blur, null, Tint });
                Assert.That(provider.Lease.BlurScale, Is.EqualTo(1f).Within(0.001f));

                SessionType.GetMethod("SetBlur").Invoke(session, new object[] { 0.25f });
                Assert.That(provider.Lease.BlurScale, Is.EqualTo(0.25f).Within(0.001f),
                    "模糊强度必须能独立于透明度降低，画面才是逐渐虚化而不是叠一张糊图");

                int before = provider.Lease.Invalidations;
                SessionType.GetMethod("FadeAsync").Invoke(session, new object[] { 1f, 0f });
                Assert.That(provider.Lease.BlurScale, Is.EqualTo(1f).Within(0.001f));
                Assert.That(provider.Lease.Invalidations, Is.GreaterThan(before),
                    "半径变化后必须请求重新抓屏，否则画面还停在旧模糊度");
            }
            finally
            {
                Object.DestroyImmediate(mask);
                EUIBackdrop.Provider = previous;
            }
        }

        [Test]
        public void Release_RestoresFullAlpha_SoPoolReuseNeverReappearsTransparent()
        {
            var mask = NewMask(out var session);
            try
            {
                Configure(session, Tint);
                SessionType.GetMethod("SetAlpha").Invoke(session, new object[] { 0f });
                SessionType.GetMethod("Release").Invoke(session, null);
                Configure(session, Tint);
                Assert.That(CanvasAlpha(mask), Is.EqualTo(1f).Within(0.001f),
                    "回池后重新借用必须从满不透明开始，除非打开路径再次显式占位");
            }
            finally { Object.DestroyImmediate(mask); }
        }

        [Test]
        public void PageWithoutOpenAnimation_IsReportedAsInstant_SoMaskHardCutsWithIt()
        {
            var root = new GameObject("Page", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
            try
            {
                var page = new EUIPage(root);
                page.SetTransition(true, false, false, false, 0f, 0f);
                Assert.That(page.HasAnimatedOpen, Is.False, "fadeInTime 为 0 的弹窗没有打开动画，遮罩不能单独淡入");
                Assert.That(page.HasAnimatedClose, Is.False);
                page.SetTransition(true, false, false, false, 0.3f, 0.2f);
                Assert.That(page.HasAnimatedOpen, Is.True);
                Assert.That(page.HasAnimatedClose, Is.True);
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}

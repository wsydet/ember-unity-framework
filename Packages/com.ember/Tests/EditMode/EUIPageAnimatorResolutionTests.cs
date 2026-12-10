// Copyright (c) 2026 Ember Unity Framework. All rights reserved.

using System.Collections.Generic;
using System.Reflection;

using NUnit.Framework;

using UnityEngine;
using UnityEngine.UI;

namespace Ember.UI.Tests
{
    /// <summary>
    /// 页面过渡层 Animator 解析：多个 Animator 时优先层级中第一个自身带 CanvasGroup 的节点，
    /// 避免按钮动画等无关 Animator 顶替内容容器，导致 CompleteShow 无法恢复内容层射线。
    /// </summary>
    public sealed class EUIPageAnimatorResolutionTests
    {
        private static GameObject CreatePageRoot(string name)
        {
            return new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        }

        private static Animator CreateAnimator(Transform parent, string name, bool withCanvasGroup)
        {
            var gameObject = new GameObject(name, typeof(RectTransform), typeof(Animator));
            if (withCanvasGroup)
                gameObject.AddComponent<CanvasGroup>();
            gameObject.transform.SetParent(parent, false);
            return gameObject.GetComponent<Animator>();
        }

        private static void CompleteShow(EUIPage page)
        {
            var method = typeof(EUIPage).GetMethod("CompleteShow",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(method);
            method.Invoke(page, null);
        }

        private static CanvasGroup GetTransitionGroup(EUIPage page)
        {
            var method = typeof(EUIPage).GetMethod("GetTransitionCanvasGroup",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(method);
            return (CanvasGroup)method.Invoke(page, null);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void CompleteShow_RestoresContentGroup_RegardlessOfSiblingOrder(bool contentFirst)
        {
            var root = CreatePageRoot("AnimatorOrderPage");
            try
            {
                Animator content;
                if (contentFirst)
                {
                    content = CreateAnimator(root.transform, "Animator", withCanvasGroup: true);
                    CreateAnimator(root.transform, "ButtonMotion", withCanvasGroup: false);
                }
                else
                {
                    CreateAnimator(root.transform, "ButtonMotion", withCanvasGroup: false);
                    content = CreateAnimator(root.transform, "Animator", withCanvasGroup: true);
                }

                var contentGroup = content.GetComponent<CanvasGroup>();
                contentGroup.blocksRaycasts = false;
                contentGroup.interactable = false;

                var page = new EUIPage(root);
                page.SetTransition(false, false, false, false, 0f, 0f);
                CompleteShow(page);

                Assert.IsTrue(contentGroup.blocksRaycasts,
                    "CompleteShow 必须恢复内容容器的射线，否则整页控件不可点");
                Assert.IsTrue(contentGroup.interactable);
                Assert.IsTrue(root.GetComponent<CanvasGroup>().blocksRaycasts);
                Assert.IsTrue(root.GetComponent<CanvasGroup>().interactable);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void SingleAnimatorWithoutCanvasGroup_FallsBackToRootGroup_AndKeepsLegacyAnimator()
        {
            var root = CreatePageRoot("LegacyFallbackPage");
            try
            {
                var motion = CreateAnimator(root.transform, "MotionOnly", withCanvasGroup: false);
                var page = new EUIPage(root);
                page.SetTransition(true, false, false, false, 0f, 0f);

                Assert.That(motion.enabled, Is.False,
                    "没有 CanvasGroup 时应沿用旧解析结果，由 SetTransition 管理该 Animator");

                CompleteShow(page);

                var rootGroup = root.GetComponent<CanvasGroup>();
                Assert.IsTrue(rootGroup.blocksRaycasts);
                Assert.IsTrue(rootGroup.interactable);
                Assert.That(GetTransitionGroup(page), Is.SameAs(rootGroup));
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void AfterCompleteShow_TransitionGroupIsContentGroup_NotRootGroup()
        {
            var root = CreatePageRoot("TransitionTargetPage");
            try
            {
                CreateAnimator(root.transform, "ButtonMotion", withCanvasGroup: false);
                var content = CreateAnimator(root.transform, "Animator", withCanvasGroup: true);
                var contentGroup = content.GetComponent<CanvasGroup>();
                contentGroup.blocksRaycasts = false;
                contentGroup.interactable = false;

                var page = new EUIPage(root);
                page.SetTransition(true, false, false, false, 0f, 0f);
                CompleteShow(page);

                var transitionGroup = GetTransitionGroup(page);
                Assert.That(transitionGroup, Is.SameAs(contentGroup));
                Assert.That(transitionGroup, Is.Not.SameAs(root.GetComponent<CanvasGroup>()));
                Assert.IsTrue(transitionGroup.blocksRaycasts);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void AnimatorsWithoutCanvasGroup_LogOneActionableWarning_AndFallBackToRoot()
        {
            var root = CreatePageRoot("WarningPage");
            var warnings = new List<string>();
            void Observe(string message, string stack, LogType type)
            {
                if (type == LogType.Warning && message.Contains("WarningPage"))
                    warnings.Add(message);
            }

            Application.logMessageReceived += Observe;
            try
            {
                CreateAnimator(root.transform, "ButtonMotionA", withCanvasGroup: false);
                CreateAnimator(root.transform, "ButtonMotionB", withCanvasGroup: false);

                var page = new EUIPage(root);
                page.SetTransition(false, false, false, false, 0f, 0f);

                Assert.That(warnings, Has.Count.EqualTo(1), "同一页面只应输出一次解析警告");
                Assert.That(warnings[0], Does.Contain("2 个 Animator"));
                Assert.That(warnings[0], Does.Contain("没有一个带 CanvasGroup"));
                Assert.That(warnings[0], Does.Contain("回退根 CanvasGroup"));
                Assert.That(GetTransitionGroup(page), Is.SameAs(root.GetComponent<CanvasGroup>()));
            }
            finally
            {
                Application.logMessageReceived -= Observe;
                Object.DestroyImmediate(root);
            }
        }
    }
}

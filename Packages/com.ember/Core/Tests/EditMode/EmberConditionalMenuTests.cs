using System;
using System.Reflection;
using Ember.Core.Editor;
using NUnit.Framework;
using UnityEditor;

namespace Ember.Core.Fsm.Tests
{
    public sealed class EmberConditionalMenuTests
    {
        private static bool Exists(string path) => (bool)typeof(EditorApplication).Assembly.GetType("UnityEditor.Menu")
            .GetMethod("MenuItemExists", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { path });

        [TestCase("base", "基础模板")]
        [TestCase("ui-game", "UI 游戏")]
        [TestCase("hidden-object", "寻物游戏")]
        [TestCase("lane-defense-2d", "2D 横向分路塔防")]
        [TestCase("platformer-2d", "2D 平台跳跃")]
        [TestCase("topdown-2d", "2D 俯视")]
        [TestCase("source3d-2p5d", "3D → 2.5D 视觉模板")]
        [TestCase("visual-novel", "视觉小说")]
        public void OnlyFormalOwnerCanRouteToCurrentDisplayName(string id, string root)
        {
            var templates = EmberProjectSetup.CachedTemplates;
            var identity = new EmberProjectSetup.TemplateIdentity { Id = id };
            identity.Ancestors.Add("base");
            Assert.AreEqual(root + "/工具", EmberConditionalMenu.TemplatePath("base", "工具", identity, templates));
            Assert.IsNull(EmberConditionalMenu.TemplatePath("unrelated", "工具", identity, templates));
            identity.Id = "unknown";
            Assert.IsNull(EmberConditionalMenu.TemplatePath("base", "工具", identity, templates));
        }

        private static bool _allowed;
        private static int _calls;
        private static bool CanRun() => _allowed;
        private static void Run() => _calls++;

        [Test]
        public void MigrationPreservesValidationRestoresAfterRebuildAndLeavesNeighbors()
        {
            var type = typeof(EmberConditionalMenuTests);
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
            var methods = new System.Collections.Generic.List<(MethodInfo, bool)>
                { (type.GetMethod(nameof(CanRun), flags), true), (type.GetMethod(nameof(Run), flags), false) };
            var (execute, enabled) = EmberConditionalMenu.Bind(methods, type.FullName, type.Assembly.GetName().Name);
            methods.Add(methods[1]);
            Assert.Throws<InvalidOperationException>(() => EmberConditionalMenu.Bind(methods, type.FullName, type.Assembly.GetName().Name));
            string root = "Tools/MenuTest" + Guid.NewGuid().ToString("N");
            string old = root + "/Old", target = root + "/New", next = root + "/Next";
            var menu = typeof(EditorApplication).Assembly.GetType("UnityEditor.Menu");
            void AddOld() => menu.GetMethod("AddMenuItem", flags).Invoke(null,
                new object[] { old, "", false, 100, execute, enabled });
            _allowed = false;
            _calls = 0;
            using (EmberConditionalMenu.Register(next, () => true, () => { }))
            {
                using (EmberConditionalMenu.Track(old, () => target, () => true, execute, enabled, 100, true))
                {
                    AddOld();
                    EmberConditionalMenu.Refresh();
                    Assert.IsFalse(Exists(old));
                    EditorApplication.ExecuteMenuItem(target);
                    Assert.AreEqual(0, _calls);
                    _allowed = true;
                    AddOld();
                    menu.GetMethod("RemoveMenuItem", flags).Invoke(null, new object[] { target });
                    EmberConditionalMenu.Refresh();
                    EmberConditionalMenu.Refresh();
                    Assert.IsFalse(Exists(old));
                    EditorApplication.ExecuteMenuItem(target);
                    Assert.AreEqual(1, _calls);
                }
                Assert.IsFalse(Exists(target));
                Assert.IsTrue(Exists(next));
            }
        }

        [Test]
        public void LegacySupplementRunsOnlyWhenVisibleAndNotAlreadySubscribed()
        {
            int common = 0, novel = 0;
            Action subscriber = () => common++;
            Action extra = () => novel++;
            EmberConditionalMenu.InvokeDistinct(subscriber, extra, () => false);
            Assert.AreEqual(0, novel);
            EmberConditionalMenu.InvokeDistinct(subscriber, extra, () => true);
            Assert.AreEqual(1, novel);
            EmberConditionalMenu.InvokeDistinct(subscriber + extra, extra, () => true);
            Assert.AreEqual(2, novel);
            EmberConditionalMenu.InvokeDistinct(subscriber + extra, null, null);
            Assert.AreEqual(3, novel);
            Assert.AreEqual(4, common);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void DirectRegistrationWinsRegardlessOfOrderAndReleasesRedirect(bool customFirst)
        {
            string root = "Tools/MenuTest" + Guid.NewGuid().ToString("N");
            string old = root + "/Old", target = root + "/New";
            bool enabled = true, visible = true, customVisible = true;
            int customCalls = 0, templateCalls = 0;
            IDisposable custom = null, template = null;
            void RegisterCustom() => custom = EmberConditionalMenu.Register(target, () => customVisible, () => customCalls++);
            void RegisterTemplate() => template = EmberConditionalMenu.Track(old, () => target,
                () => visible, () => templateCalls++, () => enabled, 100, false);
            try
            {
                if (customFirst) RegisterCustom(); else RegisterTemplate();
                EmberConditionalMenu.Refresh();
                Assert.IsTrue(Exists(target));
                if (customFirst) RegisterTemplate(); else RegisterCustom();
                EmberConditionalMenu.Refresh();
                EmberConditionalMenu.Refresh();
                Assert.IsTrue(Exists(old));
                EditorApplication.ExecuteMenuItem(old);
                EditorApplication.ExecuteMenuItem(target);
                Assert.AreEqual(1, templateCalls);
                Assert.AreEqual(1, customCalls);
                enabled = false;
                EditorApplication.ExecuteMenuItem(old);
                Assert.AreEqual(1, templateCalls);
                enabled = true;
                visible = false;
                EmberConditionalMenu.Refresh();
                Assert.IsFalse(Exists(old));
                Assert.IsTrue(Exists(target));
                visible = true;
                customVisible = false;
                EmberConditionalMenu.Refresh();
                Assert.IsFalse(Exists(old));
                EditorApplication.ExecuteMenuItem(target);
                Assert.AreEqual(2, templateCalls);
                customVisible = true;
                EmberConditionalMenu.Refresh();
                Assert.IsTrue(Exists(old));
                custom.Dispose();
                EmberConditionalMenu.Refresh();
                Assert.IsFalse(Exists(old));
                EditorApplication.ExecuteMenuItem(target);
                Assert.AreEqual(3, templateCalls);
                Assert.AreEqual(1, customCalls);
            }
            finally
            {
                custom?.Dispose();
                template?.Dispose();
            }
            Assert.IsFalse(Exists(target));
            Assert.IsFalse(Exists(old));
        }

        [Test]
        public void OccupiedTargetPreservesBothRegistrationsUntilReleased()
        {
            string root = "Tools/MenuTest" + Guid.NewGuid().ToString("N");
            string old = root + "/Old", target = root + "/New";
            int calls = 0;
            var menu = typeof(EditorApplication).Assembly.GetType("UnityEditor.Menu");
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
            using (EmberConditionalMenu.Register(target, () => true, () => calls++))
            {
                using (EmberConditionalMenu.Track(old, () => target, () => true, () => { }, null, 100, true))
                {
                    menu.GetMethod("AddMenuItem", flags).Invoke(null,
                        new object[] { old, "", false, 100, (Action)Run, (Func<bool>)CanRun });
                    try
                    {
                        EmberConditionalMenu.Refresh();
                        Assert.IsTrue(Exists(old));
                        EditorApplication.ExecuteMenuItem(target);
                        Assert.AreEqual(1, calls);
                    }
                    finally
                    {
                        if (Exists(old)) menu.GetMethod("RemoveMenuItem", flags).Invoke(null, new object[] { old });
                    }
                }
                Assert.IsTrue(Exists(target));
            }
        }

        [Test]
        public void UnrelatedRegistrationWithSamePathIsUntouched()
        {
            const string path = "Ember/HiddenObject/寻物制作中心";
            int priority = 500;
            Assert.AreEqual(path, EmberConditionalMenu.Route(path, GetType(), ref priority)());
            Assert.AreEqual(500, priority);
        }

        [Test]
        public void VisibilityActuallyAddsAndRemovesMenuAndDisposalRemovesEntry()
        {
            string path = "Tools/Ember/ConditionalMenuTest_" + Guid.NewGuid().ToString("N");
            bool visible = false;
            using (EmberConditionalMenu.Register(path, () => visible, () => { }))
            {
                EmberConditionalMenu.Refresh(); Assert.That(Exists(path), Is.False);
                visible = true; EmberConditionalMenu.Refresh(); Assert.That(Exists(path), Is.True);
                visible = false; EmberConditionalMenu.Refresh(); Assert.That(Exists(path), Is.False);
                visible = true; EmberConditionalMenu.Refresh(); Assert.That(Exists(path), Is.True);
            }
            Assert.That(Exists(path), Is.False);
        }

        [Test]
        public void ExecutionRechecksVisibilityAndModuleConditionBeforeAction()
        {
            string path = "Tools/Ember/ConditionalMenuTest_" + Guid.NewGuid().ToString("N");
            bool visible = true, enabled = true; int calls = 0;
            using (EmberConditionalMenu.Register(path, () => visible, () => calls++, () => enabled))
            {
                EmberConditionalMenu.Refresh(); Assert.That(Exists(path), Is.True);
                EditorApplication.ExecuteMenuItem(path); Assert.That(calls, Is.EqualTo(1));
                enabled = false; EditorApplication.ExecuteMenuItem(path); Assert.That(calls, Is.EqualTo(1));
                Assert.That(Exists(path), Is.True, "模块禁用与模板隐藏不同");
                enabled = true; visible = false;
                EditorApplication.ExecuteMenuItem(path); Assert.That(calls, Is.EqualTo(1), "移除前的陈旧入口也不得执行");
            }
        }
    }
}

using System;
using System.IO;
using System.Linq;
using Ember.Core.Editor;
using Ember.LevelAuthoring.Editor;
using Ember.LevelAuthoring.Editor.Editing;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Tests
{
    internal sealed class EmberIndependentMakingTests
    {
        #region 内部参数
        private static EmberExtensionTestScope _scope;
        private static string _slot;
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        [Test]
        public void SampleHasSeparateSupportAndMovableBlock()
        {
            using var scope=new EmberExtensionTestScope(EmberExtensionProject.LevelAuthoring,EmberExtensionProject.LevelTrial);
            using var source=new EmberWorkbenchSample("-"+Guid.NewGuid().ToString("N"));
            EmberLevelAdapters.Register(source,"",()=>true);
            Assert.IsInstanceOf<IEmberIndependentMakingSource>(source);
            var key=source.Rooms.First().key;
            var doc=source.Read(key).document;
            var start=source.ResolveStart(key,"main",doc,new Vector2(4,4));
            Assert.AreEqual("底座",start.support);
            var block=doc.Get("独立方块");
            Assert.AreEqual(new Vector2(21,9),block.anchor);
            block.anchor+=Vector2.left*4;
            Assert.IsTrue(Codec.Equal(start,source.ResolveStart(key,"main",doc,start.feet)));
            Assert.IsFalse(source.Frame(key,doc).issues.Any());
        }

        // 用实际 Play 手动分步验证，不能在 TestRunner 临时场景中运行。
        // 仅在未配置扩展的维护工程中短时持有已有测试作用域。布局由调用者单独往返。
        internal static void Begin()
        {
            if (_scope!=null || File.Exists(EmberExtensionProject.ConfigurationPath) ||
                EditorApplication.isPlayingOrWillChangePlaymode || EmberWorkbenchSession.Shared.Room!=null ||
                !EditorSettings.enterPlayModeOptionsEnabled ||
                EditorSettings.enterPlayModeOptions!=EnterPlayModeOptions.DisableDomainReload)
                throw new InvalidOperationException("请核对扩展配置、当前会话和 Play 设置");
            _scope=new EmberExtensionTestScope(EmberExtensionProject.LevelAuthoring,EmberExtensionProject.LevelTrial);
            _slot="trial-"+Guid.NewGuid().ToString("N");
            AssemblyReloadEvents.beforeAssemblyReload+=Release;
            EditorApplication.quitting+=Release;
        }

        internal static string Open()
        {
            if (_scope==null || EmberWorkbenchSession.Shared.Room!=null) throw new InvalidOperationException();
            var panel=EmberLevelWorkbench.OpenPanel(EmberLevelPanelRole.Room);
            panel.OpenExample();
            var sample=(EmberWorkbenchSample)panel.Current.Source;
            sample.SelectHost(EmberWorkbenchSample.Hosts().First().id);
            panel.ShowRoom(panel.Current.Key,_slot,"");
            panel.Current.StartPoint=new Vector2(4,4);
            return sample.HostId+" "+EmberLevelDraftStore.DraftPath(panel.Current.Key,_slot);
        }

        internal static void End()
        {
            if (_scope==null || EditorApplication.isPlayingOrWillChangePlaymode || EmberLevelTrialSession.Active ||
                EmberWorkbenchSession.Shared.Room is { } room && room.Session.Slot!=_slot)
                throw new InvalidOperationException("请先结束本轮试玩并核对当前槽");
            EmberWorkbenchSession.Shared.Close();
            Release();
        }
        #endregion
        // --------------------------------------------------------
        private static void Release()
        {
            AssemblyReloadEvents.beforeAssemblyReload-=Release;
            EditorApplication.quitting-=Release;
            _scope?.Dispose();
            _scope=null;
        }
    }
}

/*=============================================================
 * author       : Bingo
 * prefab name  : RedDotFixtureRowItem
 * ui role      : Item
 * create date  : 2026/11/20 17:13:38
==============================================================*/
using System;
using Ember.RedDot;
using Ember.RedDot.UI;

namespace Game.UI
{
    public partial class RedDotFixtureRowItem
    {
        private EUIRedDotBindingScope _redDots;
        public int InitCount { get; private set; }
        public int OpenCount { get; private set; }
        public int SlotCount => _redDots?.BindingCount ?? 0;
        public bool BadgeVisible => Badge && Badge.gameObject.activeSelf;
        public string NumberText => BadgeNumber.text;
        public string MarkerText => BadgeText.text;
        public EUIRedDotBindingScope Scope => _redDots;
        // ── UI 配置 ──



        // ── 生命周期钩子（在此文件中填充业务逻辑） ──

        public override void OnInit()
        {
            // 在此处初始化业务数据和事件绑定
            base.OnInit();
            InitCount++; _redDots = new EUIRedDotBindingScope(null, Item.GameObject); TrackDisposable(_redDots);
        }

        public override void OnOpen(object param)
        {
            // UI 开始一次使用，处理传入参数
            base.OnOpen(param);
            OpenCount++; if (param is RedDotFixtureRowData data) SetEntity(data);
        }

        public override void OnShow()
        {
            // UI 变为可见
            base.OnShow();
            _redDots.Resume();
        }

        public override void OnHide()
        {
            // UI 被隐藏
            _redDots?.Suspend(); base.OnHide();
        }

        public override void OnClose()
        {
            // UI 结束本次使用
            _redDots?.Suspend(); _redDots?.Unbind("entity"); base.OnClose();
        }

        public override void OnDispose()
        {
            // 清理：注销事件、释放引用
            _redDots?.Dispose(); _redDots = null; base.OnDispose();
        }
        public IDisposable SetEntity(RedDotFixtureRowData data)
        {
            _redDots.SetService(data.Service);
            return _redDots.Bind("entity", data.Node, new EUIRedDotTarget(Badge.gameObject, BadgeDot.gameObject, BadgeNumber, BadgeText, BadgeSpecial.gameObject,
                token => token == "fresh" ? "NEW" : token));
        }
        // EUIItem calls OnReset after OnOpen. The entity chosen by OnOpen must survive that reset.
        public override void OnResetDefault() { base.OnResetDefault(); }
    }

    public sealed class RedDotFixtureRowData
    {
        public IEmberRedDotService Service { get; }
        public EmberRedDotNodeId Node { get; }
        public RedDotFixtureRowData(IEmberRedDotService service, EmberRedDotNodeId node) { Service = service; Node = node; }
    }
}

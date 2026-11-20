/*=============================================================
 * author       : Bingo
 * prefab name  : RedDotFixturePage
 * ui role      : Page (RedDotFixturePage)
 * create date  : 2026/11/20 17:13:37
==============================================================*/
using System;
using Ember.Core;
using Ember.RedDot;
using Ember.RedDot.UI;
using Ember.UI;
using Ember.UIExtension;
using Game.RedDotFixture;
using UnityEngine;

namespace Game.UI
{
    public partial class RedDotFixturePage
    {
        private EUIRedDotBindingScope _redDots;
        private IEmberRedDotService _service;
        private EUIItem _row;
        private GameObject _rowObject;
        private EmberRedDotNodeId _inboxNode = RedDotFixtureModule.InboxA;
        public int SlotCount => _redDots?.BindingCount ?? 0;
        public bool InboxVisible => Inbox && Inbox.gameObject.activeSelf;
        public string InboxNumberText => InboxNumber.text;
        public string ObjectiveSpecialText => ObjectiveSpecial.text;
        public string MaximumNumberText => MaximumNumber.text;
        public GameObject InboxBadge => Inbox.gameObject;
        public EUIItem Row => _row;
        public RedDotFixtureRowItem RowLogic => _row?.Logic as RedDotFixtureRowItem;
        public EUIRedDotBindingScope Scope => _redDots;
        // ── UI 配置 ──



        // ── 生命周期钩子（在此文件中填充业务逻辑） ──

        public override void OnInit()
        {
            // 在此处初始化业务数据和事件绑定
            base.OnInit();
            _service = EmberServiceLocator.TryResolve<IEmberRedDotService>();
            _redDots = new EUIRedDotBindingScope(_service, Page.GameObject); TrackDisposable(_redDots);
            _redDots.Bind("summary", RedDotFixtureModule.Root, new EUIRedDotTarget(Summary.gameObject, SummaryDot.gameObject, SummaryNumber, SummaryText, SummarySpecial.gameObject));
            _redDots.Bind("objective", RedDotFixtureModule.Objective, new RedDotFixtureSpecialPresenter(
                new EUIRedDotTarget(Objective.gameObject, ObjectiveDot.gameObject, ObjectiveNumber, ObjectiveText, ObjectiveSpecial.gameObject), ObjectiveSpecial));
            _redDots.Bind("maximum", RedDotFixtureModule.Max, new EUIRedDotTarget(Maximum.gameObject, MaximumDot.gameObject, MaximumNumber, MaximumText, MaximumSpecial.gameObject));
            BindInbox(_inboxNode);
            var prefab = Resources.Load<GameObject>("UI/Module/RedDotFixture/Prefabs/RedDotFixtureRowItem");
            _rowObject = UnityEngine.Object.Instantiate(prefab, RowHost, false);
            if (!EUIItemFactory.TryCreate(_rowObject, out _row, out string error)) throw new InvalidOperationException(error);
        }

        public override void OnOpen(object param)
        {
            // UI 开始一次使用，处理传入参数
            base.OnOpen(param);
            _inboxNode = param is EmberRedDotNodeId id ? id : RedDotFixtureModule.InboxA;
            BindInbox(_inboxNode); _row.BeginUse(new RedDotFixtureRowData(_service, _inboxNode));
            RowLogic.SetEntity(new(_service, _inboxNode));
        }

        public override void OnShow()
        {
            // UI 变为可见
            base.OnShow();
            _redDots.Resume(); _row.Show();
        }

        public override void OnHide()
        {
            // UI 被隐藏
            _redDots?.Suspend(); _row?.Hide(); base.OnHide();
        }

        public override void OnClose()
        {
            // UI 结束本次使用
            _redDots?.Suspend(); _row?.ResetForPool(); base.OnClose();
        }

        public override void OnDispose()
        {
            // 清理：注销事件、释放引用
            _row?.Dispose(); _row = null;
            if (_rowObject) UnityEngine.Object.Destroy(_rowObject); _rowObject = null;
            _redDots?.Dispose(); _redDots = null; _service = null; base.OnDispose();
        }
        public IDisposable BindInbox(EmberRedDotNodeId node)
        {
            _inboxNode = node;
            return _redDots.Bind("inbox", node, new EUIRedDotTarget(Inbox.gameObject, InboxDot.gameObject, InboxNumber, InboxText, InboxSpecial.gameObject));
        }
        public override void OnReopen(object param)
        {
            base.OnReopen(param); if (param is EmberRedDotNodeId node) _inboxNode = node;
            BindInbox(_inboxNode); RowLogic.SetEntity(new(_service, _inboxNode)); _redDots.Refresh();
        }
        public override void OnResume() { base.OnResume(); _redDots?.Refresh(); }
    }
}

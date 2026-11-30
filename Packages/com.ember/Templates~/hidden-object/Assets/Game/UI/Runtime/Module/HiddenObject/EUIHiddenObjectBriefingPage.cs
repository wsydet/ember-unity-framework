/*=============================================================
 * author       : Bingo
 * prefab name  : EUIHiddenObjectBriefingPage
 * ui role      : Page (EUIHiddenObjectBriefingPage)
 * create date  : 2026/11/26 10:46:16
==============================================================*/
using System;
using Cysharp.Threading.Tasks;
using Game.HiddenObject;
using UnityEngine;

namespace Game.UI
{
    public partial class EUIHiddenObjectBriefingPage
    {
        private HiddenObjectStartRequest _request;
        private HiddenObjectItemOwner _owner;

        public override void OnInit()
        {
            base.OnInit();
            Begin.onClick.AddListener(Confirm);
            Back.onClick.AddListener(Return);
        }

        public override void OnOpen(object param)
        {
            base.OnOpen(param); Release();
            _request = param as HiddenObjectStartRequest;
            if (!HiddenObjectNavigation.IsBriefingCurrent(_request)) return;
            var plan = _request.Plan;
            Title.SetSource(plan.Title + " · " + plan.LevelId);
            Details.SetSource("初始时限 " + Math.Ceiling(plan.InitialSeconds).ToString("0") + " 秒  ·  " +
                (plan.Mode == HiddenObjectQueueMode.Refill ? "完成目标后自动补位" : "完成本组后进入下一组") + "  ·  共 " + plan.Tasks.Count + " 项任务");
            Status.SetSource("请查看本局首批目标，准备好后点击确认开始。阅读和入场准备不计时。");
            _owner = new HiddenObjectItemOwner();
            var roots = new[] { Task0, Task1, Task2 };
            for (int slot = 0; slot < roots.Length; slot++)
            {
                bool visible = slot < _request.FirstTasks.Count;
                roots[slot].gameObject.SetActive(visible);
                if (!visible) continue;
                var task = plan.Tasks[_request.FirstTasks[slot]];
                _owner.Add<EUIHiddenObjectTaskItem>(roots[slot]).Bind(task.Presentation, 0, task.Required);
            }
            Begin.interactable = true; Back.interactable = true;
        }

        public override void OnClose()
        {
            Release();
            base.OnClose();
        }

        public override void OnDispose()
        {
            Release(); Begin.onClick.RemoveListener(Confirm); Back.onClick.RemoveListener(Return);
            base.OnDispose();
        }

        private void Confirm()
        {
            if (!HiddenObjectNavigation.IsBriefingCurrent(_request) || _request.IsConfirmed) return;
            Begin.interactable = false; Back.interactable = false;
            Status.SetSource("正在准备场景与操作界面，此时不计时……");
            HiddenObjectNavigation.ConfirmAsync(_request).Forget();
        }
        private void Return() => HiddenObjectNavigation.CancelBriefing(_request, true);
        private void Release()
        {
            HiddenObjectNavigation.CancelBriefing(_request, false);
            _owner?.Dispose(); _owner = null; _request = null;
        }
    }
}

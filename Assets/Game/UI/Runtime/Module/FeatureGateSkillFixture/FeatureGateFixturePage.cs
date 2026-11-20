using System.Linq;
using Ember.Core;
using Ember.FeatureGate;
using Ember.FeatureGate.UI;
using Ember.UIExtension;
using Game.FeatureGateSkillFixture;
using UniRx;
using UnityEngine;

namespace Game.UI
{
    // 技能接入的用户文件；Binding 保持 UI 中心生成，门槛与组合只在表里。
    public partial class FeatureGateFixturePage
    {
        private EUIFeatureBindingScope _features;
        private IEmberFeatureGate _service;
        public int PresentationUpdates { get; private set; }
        public int BusinessOperations { get; private set; }
        public int LockedHints { get; private set; }
        public string CurrentReason { get; private set; }
        public bool PlayerVisible => PlayerInfo && PlayerInfo.gameObject.activeSelf;
        public bool GreyEnabled => LockedInfo && ((EUIButtonEx)LockedInfo).EnableState;
        public int SlotCount => _features?.BindingCount ?? 0;

        public override void OnInit()
        {
            base.OnInit();
            _service = EmberServiceLocator.TryResolve<IEmberFeatureGate>();
            _features = new EUIFeatureBindingScope(_service, Page.GameObject);
            TrackDisposable(_features);
            BindFeatureSlots();
            PlayerInfo.onClick.AddListener(OnEnter);
            LockedInfo.onClick.AddListener(OnEnter);
            Plain.onClick.AddListener(OnEnter);
            TrackDisposable(Disposable.Create(() => {
                if (PlayerInfo) PlayerInfo.onClick.RemoveListener(OnEnter);
                if (LockedInfo) LockedInfo.onClick.RemoveListener(OnEnter);
                if (Plain) Plain.onClick.RemoveListener(OnEnter);
            }));
        }
        public void BindFeatureSlots()
        {
            _features.Bind("player-info", FixtureFeatures.PLAYER_INFO, new EUIFeatureTarget(PlayerInfo.gameObject), EUIFeaturePresentation.Hide);
            _features.Bind("player-info-grey", FixtureFeatures.PLAYER_INFO,
                new EUIFeatureTarget(LockedInfo.gameObject, LockedInfo, LockedInfo.GetComponent<CanvasGroup>(), canClickWhenLocked: true), EUIFeaturePresentation.Disable, Present);
            _features.Bind("player-info-plain", FixtureFeatures.PLAYER_INFO,
                new EUIFeatureTarget(Plain.gameObject, Plain, Plain.GetComponent<CanvasGroup>()), EUIFeaturePresentation.Disable);
        }
        private void Present(EmberFeatureState state)
        {
            PresentationUpdates++;
            CurrentReason = state.IsOpen ? "Open" : string.Join(" | ", state.Leaves.Where(l => !l.State.Satisfied).Select(l => l.State.Fact));
            if (string.IsNullOrEmpty(CurrentReason)) CurrentReason = state.Status.ToString();
            Reason.text = CurrentReason;
            Lock.gameObject.SetActive(!state.IsOpen);
        }
        private void OnEnter() => TryBusinessEntry();
        public bool TryBusinessEntry()
        {
            if (_features == null || _service == null || !_service.Query(FixtureFeatures.PLAYER_INFO).IsOpen) { LockedHints++; return false; }
            BusinessOperations++; return true;
        }
        public override void OnShow()
        {
            base.OnShow();
            _service = EmberServiceLocator.TryResolve<IEmberFeatureGate>(); _features.SetService(_service); _features.Resume();
        }
        public override void OnReopen(object param) { base.OnReopen(param); _features?.Refresh(); }
        public override void OnHide() { _features?.Suspend(); base.OnHide(); }
        public override void OnClose() { _features?.Suspend(); base.OnClose(); }
        public override void OnDispose() { _features?.Dispose(); _features = null; _service = null; base.OnDispose(); }
    }
}

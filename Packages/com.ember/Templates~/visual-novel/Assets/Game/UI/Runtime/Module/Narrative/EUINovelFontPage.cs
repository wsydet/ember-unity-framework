using System;
using Ember.UI;
using Ember.Core;
using Ember.UIExtension;
using Game.Narrative;
using UnityEngine;

namespace Game.UI
{
    public partial class EUINovelFontPage
    {
        private IDisposable _pause;
        private IDisposable _languageSubscription;
        private float _previewFontSize;
        private Game.NovelSave.NovelSaveModule _save;
        private void ClosePage() => EUIManager.Instance.ClosePage(Page);
        private void SetSmall() => SelectSize(0);
        private void SetMedium() => SelectSize(1);
        private void SetLarge() => SelectSize(2);
        private void SelectSize(int size)
        {
            _save?.SaveReadingDisplay(size, Mathf.Clamp(_save.Account.ReadingMultiplier, 1, 3)); Refresh();
        }
        private void Refresh()
        {
            int selected = Mathf.Clamp(_save?.Account?.FontSize ?? 1, 0, 2);
            var buttons = new[] { Small, Medium, Large };
            var labels = new[] { NovelLocalization.Runtime("ui.font.Small.Label", "小"),
                NovelLocalization.Runtime("ui.font.Medium.Label", "中"), NovelLocalization.Runtime("ui.font.Large.Label", "大") };
            for (int i = 0; i < buttons.Length; i++)
            {
                var button = buttons[i];
                SetCaption(button.GetComponentInChildren<TMPro.TMP_Text>(true), labels[i]);
                button.targetGraphic.color = i == selected ? button.colors.selectedColor : Color.clear;
            }
            float scale = NovelReadingUI.FontScaleFor(selected);
            SetCaption(Preview, NovelLocalization.Runtime("ui.font.Preview", "即时预览") + $"  {Mathf.RoundToInt(scale * 100)}%");
            Preview.fontSize = _previewFontSize * scale;
        }
        private static void SetCaption(TMPro.TMP_Text label, string caption)
        {
            if (label is TMPEx localized) localized.SetSource(caption);
            else label.text = caption;
        }
        public override void OnInit()
        {
            base.OnInit(); _previewFontSize = Preview.fontSize; Close.onClick.AddListener(ClosePage);
            Small.onClick.AddListener(SetSmall); Medium.onClick.AddListener(SetMedium); Large.onClick.AddListener(SetLarge);
            NovelSkin.Apply(this, "EUINovelFontPage");
            // 黄圆只表示已保存的字号，不能随悬停、按下或失焦改变。
            foreach (var button in new[] { Small, Medium, Large })
            {
                button.transition = UnityEngine.UI.Selectable.Transition.None;
                button.targetGraphic.CrossFadeColor(Color.white, 0f, true, true);
            }
        }
        public override void OnOpen(object param)
        {
            base.OnOpen(param); var session = param as NovelSession;
            if (session == null || session.IsDisposed) { ClosePage(); return; }
            _pause = session.AcquirePause("FontPopup"); _save = NovelSaveUI.Module;
            _languageSubscription = EmberEventBus.Subscribe<string>(EmberBroadcastEvent.LanguageChanged, _ => Refresh());
            if (_save != null) _save.Changed += Refresh; Refresh();
        }
        public override void OnClose()
        {
            _languageSubscription?.Dispose(); _languageSubscription = null;
            if (_save != null) _save.Changed -= Refresh; _save = null;
            _pause?.Dispose(); _pause = null; base.OnClose();
        }
        public override void OnDispose()
        {
            OnClose(); Close.onClick.RemoveListener(ClosePage);
            Small.onClick.RemoveListener(SetSmall); Medium.onClick.RemoveListener(SetMedium); Large.onClick.RemoveListener(SetLarge); base.OnDispose();
        }
    }
}

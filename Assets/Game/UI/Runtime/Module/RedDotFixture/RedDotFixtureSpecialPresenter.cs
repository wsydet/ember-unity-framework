using Ember.RedDot;
using Ember.RedDot.UI;
using TMPro;
using UnityEngine;

namespace Game.UI
{
    /// <summary>公开扩展点的实际使用：特殊 token 映射为 ! 与颜色，不修改内核/生成器。</summary>
    public sealed class RedDotFixtureSpecialPresenter : IEmberRedDotPresenter
    {
        private readonly EUIRedDotTarget _target;
        private readonly TMP_Text _special;
        public GameObject Root => _target.Root;
        public bool IsAlive => _target.IsAlive;
        public string LastToken { get; private set; }
        public RedDotFixtureSpecialPresenter(EUIRedDotTarget target, TMP_Text special) { _target = target; _special = special; }
        public void Clear() { LastToken = null; _target.Clear(); }
        public void Present(EmberRedDotPresentation presentation)
        {
            _target.Present(presentation);
            if (presentation.Kind != EmberRedDotPresentationKind.Special) { LastToken = null; return; }
            LastToken = presentation.Token; _special.text = "!";
            _special.color = presentation.Token == "claim" ? Color.yellow : Color.cyan;
        }
    }
}

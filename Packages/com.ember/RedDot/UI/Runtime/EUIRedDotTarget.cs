using System;
using System.Globalization;
using Ember.UIExtension;
using TMPro;
using UnityEngine;

namespace Ember.RedDot.UI
{
    /// <summary>呈现者只拥有此 Badge 子树的 active/文本/图标属性；Root 用于所有权及存活检查。</summary>
    public interface IEmberRedDotPresenter
    {
        GameObject Root { get; }
        bool IsAlive { get; }
        void Present(EmberRedDotPresentation presentation);
        void Clear();
    }

    public sealed class EUIRedDotTarget : IEmberRedDotPresenter
    {
        #region 内部参数

        private readonly GameObject _dot, _number, _text, _special;
        private readonly TMP_Text _numberLabel, _textLabel;
        private readonly EUIComponent _component;
        private readonly Func<long, string> _formatNumber;
        private readonly Func<string, string> _mapText;
        private readonly Action<string> _mapSpecial;
        private int _revision;
        public GameObject Root { get; }
        public bool IsAlive => Root && (_component == null || !_component.IsDisposed);

        #endregion

        // --------------------------------------------------------

        #region 外部方法

        public EUIRedDotTarget(GameObject badgeRoot, GameObject dot = null, TMP_Text number = null, TMP_Text text = null,
            GameObject special = null, Func<string, string> mapText = null, Action<string> mapSpecial = null, Func<long, string> formatNumber = null,
            EUIComponent component = null)
        {
            Root = badgeRoot ? badgeRoot : throw new ArgumentNullException(nameof(badgeRoot));
            _dot = dot; _numberLabel = number; _number = number ? number.gameObject : null;
            _textLabel = text; _text = text ? text.gameObject : null; _special = special;
            _mapText = mapText; _mapSpecial = mapSpecial; _formatNumber = formatNumber; _component = component;
            foreach (var child in new[] { _dot, _number, _text, _special })
                if (child && (child == Root || !child.transform.IsChildOf(Root.transform))) throw new ArgumentException("Badge controls must be distinct descendants of its root.");
        }
        public void Clear()
            => Clear(null);
        private bool CanWrite(int revision, Func<bool> owns) => revision == _revision && IsAlive && (owns == null || owns());
        internal void Clear(Func<bool> owns)
        {
            int revision = ++_revision;
            if (!CanWrite(revision, owns)) return;
            Root.SetActive(false);
            foreach (var child in new[] { _dot, _number, _text, _special })
            { if (!CanWrite(revision, owns)) return; if (child) child.SetActive(false); }
            if (!CanWrite(revision, owns)) return; if (_numberLabel) _numberLabel.text = "";
            if (!CanWrite(revision, owns)) return; if (_textLabel) _textLabel.text = "";
        }
        public void Present(EmberRedDotPresentation presentation)
            => Present(presentation, null);
        internal void Present(EmberRedDotPresentation presentation, Func<bool> owns)
        {
            int revision = _revision + 1; Clear(owns);
            if (!CanWrite(revision, owns) || presentation == null || presentation.Kind == EmberRedDotPresentationKind.None) return;
            switch (presentation.Kind)
            {
                case EmberRedDotPresentationKind.Dot: if (_dot) _dot.SetActive(true); break;
                case EmberRedDotPresentationKind.Number:
                    if (_number)
                    {
                        string number = (_formatNumber?.Invoke(presentation.Number) ?? presentation.Number.ToString(CultureInfo.InvariantCulture)) + (presentation.OverLimit ? "+" : "");
                        if (!CanWrite(revision, owns)) return; _numberLabel.text = number;
                        if (!CanWrite(revision, owns)) return; _number.SetActive(true);
                    }
                    break;
                case EmberRedDotPresentationKind.Text:
                    if (_text)
                    {
                        string text = _mapText?.Invoke(presentation.Token) ?? presentation.Token;
                        if (!CanWrite(revision, owns)) return; _textLabel.text = text;
                        if (!CanWrite(revision, owns)) return; _text.SetActive(true);
                    }
                    break;
                case EmberRedDotPresentationKind.Special:
                    _mapSpecial?.Invoke(presentation.Token);
                    if (!CanWrite(revision, owns)) return; if (_special) _special.SetActive(true); break;
            }
            if (!CanWrite(revision, owns)) return;
            Root.SetActive(true);
        }

        #endregion
    }
}

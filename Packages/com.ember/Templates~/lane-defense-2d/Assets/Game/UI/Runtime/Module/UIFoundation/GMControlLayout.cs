#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;
using UnityEngine.UI;

namespace Game.UI
{
    /// <summary>GM 专用响应布局，只定位正式制作节点，不影响其它 ConstrainedPanel。</summary>
    public sealed class GMControlLayout : MonoBehaviour
    {
        #region 编辑器面板参数
        [SerializeField] private RectTransform _title, _drag, _close, _state, _time, _frame, _viewport, _actions, _notice;
        #endregion
        #region 内部参数
        private RectTransform _rect, _parent;
        private Vector2 _parentSize;
        private bool _placed;
        private int _actionCount = -1;

        #endregion
        #region 生命周期
        private void OnEnable()
        {
            if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) return;
            _rect = (RectTransform)transform;
            _parent = _rect.parent as RectTransform;
            Refresh();
        }

        private void LateUpdate()
        {
            if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled || !_parent) return;
            // 延迟销毁的旧操作项在下一帧才离开布局。
            if (_parent.rect.size != _parentSize || _actionCount != _actions.childCount) Refresh();
        }
        #endregion

        #region 内部方法
        private static void Box(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
        }

        private void LayoutActions(float inner)
        {
            const float gap = 10;
            const float rowHeight = 84;
            int columns = Mathf.Clamp(Mathf.FloorToInt((inner + gap) / 74), 2, 4);
            var grid = _actions.GetComponent<GridLayoutGroup>();
            grid.constraintCount = columns;
            grid.spacing = Vector2.one * gap;
            grid.cellSize = new Vector2((inner + gap) / columns - gap, rowHeight);
            _actionCount = _actions.childCount;
            int rows = (_actionCount + columns - 1) / columns;
            float content = Mathf.Max(0, rows * (rowHeight + gap) - gap);
            _actions.sizeDelta = new Vector2(0, content);

        }
        #endregion

        #region 外部方法
        public void Refresh()
        {
            if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled || !_parent) return;
            _parentSize = _parent.rect.size;
            if (_parentSize.x <= 24 || _parentSize.y <= 24) return;

            bool portrait = _parentSize.y > _parentSize.x;
            const float height = 494;
            const float top = 282;
            const float footer = 34;
            float scale = Mathf.Min(1, (_parentSize.x - 24) / 284, (_parentSize.y - 24) / height);
            float width = Mathf.Min((_parentSize.x - 24) / scale,
                Mathf.Clamp(_parentSize.x * (portrait ? .85f : .28f), 320, 380));
            float inner = width - 32;
            LayoutActions(inner);
            _rect.anchorMin = _rect.anchorMax = _rect.pivot = Vector2.one * .5f;
            _rect.sizeDelta = new Vector2(width, height);
            _rect.localScale = Vector3.one * scale;

            var limit = Vector2.Max(Vector2.zero, (_parentSize - _rect.sizeDelta * scale) * .5f - Vector2.one * 12);
            var position = _placed ? _rect.anchoredPosition : new Vector2(limit.x, portrait ? -limit.y : limit.y);
            _rect.anchoredPosition = Vector2.Min(limit, Vector2.Max(-limit, position));
            _placed = true;

            Box(_title, 18, 12, inner - 94, 34);
            Box(_drag, width - 94, 12, 34, 34);
            Box(_close, width - 50, 12, 34, 34);
            float cardWidth = inner - 124;
            Box(_state, 16, 54, cardWidth, 56);
            Box(_frame, 16 + cardWidth + 12, 54, 112, 56);
            Box(_time, 16 + cardWidth + 12, 120, 112, 104);
            Box((RectTransform)_time.Find("RateCard"), -cardWidth - 12, 0, cardWidth, 104);
            Box((RectTransform)_time.Find("TimeScale/Value"), -cardWidth - 12, 42, cardWidth, 40);
            Box((RectTransform)transform.Find("Tabs"), 16, 232, inner, 40);
            Box((RectTransform)transform.Find("GeneralControls"), 16, top, inner, height - top - footer);
            _viewport.anchorMin = Vector2.zero;
            _viewport.anchorMax = Vector2.one;
            _viewport.offsetMin = new Vector2(16, footer);
            _viewport.offsetMax = new Vector2(-16, -top);
            Box(_notice, 16, height - 32, inner, 24);
        }

        public void RefreshActions() => Refresh();

        #endregion
    }
}

#else
using UnityEngine; using UnityEngine.UI; using UnityEngine.EventSystems; using Ember.UIExtension; using TMPro; namespace Game.UI { public sealed class GMControlLayout : MonoBehaviour {
[SerializeField] private RectTransform _title, _drag, _close, _state, _time, _frame, _viewport, _actions, _notice;
private void Awake() { GMReleaseView.Suppress(gameObject); enabled=false; }
private void OnEnable() { GMReleaseView.Suppress(gameObject); enabled=false; }
public void Refresh() {} public void RefreshActions() {}
} }
#endif

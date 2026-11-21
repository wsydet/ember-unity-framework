// Copyright (c) 2026 Ember Unity Framework. All rights reserved.

using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Ember.UI
{
    /// <summary>
    /// UI 拖拽组件 —— 挂到任意 UI 节点（Button 等 Selectable）上，使其可被拖拽移动。
    ///
    /// <para>拖拽期间会临时禁用 Selectable，避免松手时误触发 onClick；
    /// 纯点击（未超过拖拽阈值）不会进入 OnBeginDrag，按钮点击行为不受影响。</para>
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public class DraggableUI : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        #region 内部参数

        private RectTransform _rect;
        private Selectable _control;
        [SerializeField] private bool _constrainToViewport;
        private readonly Vector3[] _corners = new Vector3[4];
        public bool ConstrainToViewport { get => _constrainToViewport; set => _constrainToViewport = value; }

        #endregion

        // --------------------------------------------------------

        #region 生命周期

        private void Awake()
        {
            _rect = transform as RectTransform;
            _control = GetComponent<Selectable>();
        }

        private void LateUpdate() { if (_constrainToViewport) ClampToViewport(); }

        private void ClampToViewport()
        {
            if (!_rect) _rect = transform as RectTransform;
            var canvas = GetComponentInParent<Canvas>();
            var root = canvas ? canvas.rootCanvas.transform as RectTransform : null;
            if (!_rect || !root) return;
            var bounds = root.rect;
            var provider = GetComponentInParent<IEmberViewportGeometryProvider>();
            if (provider != null && provider.Geometry.Full.width > 0) bounds = provider.Geometry.Content;
            else
            {
                RectTransformUtility.ScreenPointToLocalPointInRectangle(root, Screen.safeArea.min, canvas.worldCamera, out var min);
                RectTransformUtility.ScreenPointToLocalPointInRectangle(root, Screen.safeArea.max, canvas.worldCamera, out var max);
                bounds = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            }
            _rect.GetWorldCorners(_corners);
            var low = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            var high = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            foreach (var corner in _corners)
            { var p = (Vector2)root.InverseTransformPoint(corner); low = Vector2.Min(low, p); high = Vector2.Max(high, p); }
            var delta = Vector2.zero;
            delta.x = high.x - low.x > bounds.width ? bounds.center.x - (low.x + high.x) * .5f : low.x < bounds.xMin ? bounds.xMin - low.x : high.x > bounds.xMax ? bounds.xMax - high.x : 0;
            delta.y = high.y - low.y > bounds.height ? bounds.center.y - (low.y + high.y) * .5f : low.y < bounds.yMin ? bounds.yMin - low.y : high.y > bounds.yMax ? bounds.yMax - high.y : 0;
            _rect.position += root.TransformVector(delta);
        }

        #endregion

        // --------------------------------------------------------

        #region 外部方法

        public void OnBeginDrag(PointerEventData eventData)
        {
            // 拖拽期间禁用按钮，防止松手时触发 onClick
            if (_control) _control.enabled = false;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!_rect) return;

            // ScreenSpaceCamera / Overlay 通用：把屏幕坐标转成世界坐标再移动
            if (RectTransformUtility.ScreenPointToWorldPointInRectangle(
                    _rect, eventData.position, eventData.pressEventCamera, out var world))
            {
                _rect.position = world;
                if (_constrainToViewport) ClampToViewport();
            }
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (_control) _control.enabled = true;
        }

        #endregion
    }
}

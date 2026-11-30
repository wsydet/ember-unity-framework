#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Game.UI
{
    /// <summary>短按、右键、长按互斥；移动后将拖动继续交给扩展 ScrollRect。</summary>
    public sealed class GMActionGesture : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler,
        IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, ICancelHandler, ISubmitHandler
    {
        #region 内部参数
        private int _pointer = int.MinValue;
        private Vector2 _start;
        private float _pressedAt, _lastFavorite = -1;
        private bool _consumed;
        private ScrollRect _scroll;
        public Action ShortPressed, FavoriteRequested;
        #endregion
        #region 生命周期
        private void Update()
        { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }
            if (_pointer == int.MinValue || _consumed || Time.unscaledTime - _pressedAt < .55f) return;
            _consumed = true; Favorite();
        }
        private void OnDisable() => Cancel();
        private void OnApplicationFocus(bool focus) { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }  if (!focus) Cancel(); }
        #endregion
        #region 内部方法
        private void Cancel() { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }  _pointer = int.MinValue; _consumed = true; }
        private void Favorite() { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }  if (Time.unscaledTime - _lastFavorite < .4f) return; _lastFavorite = Time.unscaledTime; FavoriteRequested?.Invoke(); }
        #endregion
        #region 外部方法
        public void OnPointerDown(PointerEventData e)
        { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }
            if (e.button == PointerEventData.InputButton.Right) { Cancel(); Favorite(); return; }
            if (e.button != PointerEventData.InputButton.Left) return;
            if(_pointer!=int.MinValue){if(e.pointerId!=_pointer)Cancel();return;}
            _pointer = e.pointerId; _start = e.position; _pressedAt = Time.unscaledTime; _consumed = false;
            _scroll = GetComponentInParent<ScrollRect>();
        }
        public void OnPointerUp(PointerEventData e)
        { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }
            if (e.pointerId != _pointer) return;
            bool execute = !_consumed; Cancel(); if (execute) ShortPressed?.Invoke();
        }
        public void OnPointerClick(PointerEventData e) { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }  }
        public void OnPointerExit(PointerEventData e) { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }  if (e.pointerId == _pointer) Cancel(); }
        public void OnBeginDrag(PointerEventData e) { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }  _consumed = true; if (_scroll) _scroll.OnBeginDrag(e); }
        public void OnDrag(PointerEventData e)
        { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }
            if ((e.position - _start).magnitude >= 8 * (GetComponentInParent<Canvas>()?.scaleFactor ?? 1)) _consumed = true;
            if (_scroll) _scroll.OnDrag(e);
        }
        public void OnEndDrag(PointerEventData e) { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }  Cancel(); if (_scroll) _scroll.OnEndDrag(e); }
        public void OnCancel(BaseEventData e) => Cancel();
        public void OnSubmit(BaseEventData e) => ShortPressed?.Invoke();
        #endregion
    }
}

#else
using UnityEngine; using UnityEngine.UI; using UnityEngine.EventSystems; using Ember.UIExtension; using TMPro; namespace Game.UI { public sealed class GMActionGesture : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler, IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, ICancelHandler, ISubmitHandler {

private void Awake() { GMReleaseView.Suppress(gameObject); enabled=false; }
private void OnEnable() { GMReleaseView.Suppress(gameObject); enabled=false; }
public System.Action ShortPressed { get => null; set {} } public System.Action FavoriteRequested { get => null; set {} } public void OnPointerDown(PointerEventData e) {} public void OnPointerUp(PointerEventData e) {} public void OnPointerExit(PointerEventData e) {} public void OnPointerClick(PointerEventData e) {} public void OnBeginDrag(PointerEventData e) {} public void OnDrag(PointerEventData e) {} public void OnEndDrag(PointerEventData e) {} public void OnCancel(BaseEventData e) {} public void OnSubmit(BaseEventData e) {}
} }
#endif

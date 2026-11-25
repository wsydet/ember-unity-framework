#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Game.UI
{
    /// <summary>快捷钮的同心透明命中圆；几何求解使用相同直径。</summary>
    public sealed class GMCircleHit : MonoBehaviour, ICanvasRaycastFilter, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler, IPointerExitHandler, IBeginDragHandler, ICancelHandler
    {
        #region 内部参数
        private Button _button;
        private float _diameter;
        private int _pointer = int.MinValue;
        private bool _shortcut;
        #endregion
        #region 生命周期
        private void OnDisable() { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }  _pointer = int.MinValue; }
        private void OnApplicationFocus(bool focused) { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }  if (!focused) _pointer = int.MinValue; }
        #endregion
        #region 外部方法
        public void Configure(Button button, float hit, float visible)
        { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }  _shortcut = true; _button = button; _diameter = hit; GetComponent<Image>().raycastTarget = true; }
        public bool IsRaycastLocationValid(Vector2 screen, Camera camera)
        { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return false; }
            if (!_shortcut) return true;
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, screen, camera, out var local);
            return local.sqrMagnitude <= _diameter * _diameter * .25f;
        }
        public void OnPointerDown(PointerEventData e) { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }  if (_shortcut && e.button == PointerEventData.InputButton.Left && _pointer == int.MinValue) _pointer = e.pointerId; }
        public void OnPointerUp(PointerEventData e)
        { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }
            if (e.pointerId != _pointer) return;
            _pointer = int.MinValue;
            if (_button && _button.interactable && IsRaycastLocationValid(e.position, e.pressEventCamera)) GetComponentInChildren<GMActionGesture>(true)?.ShortPressed?.Invoke();
        }
        public void OnPointerClick(PointerEventData e) { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }  }
        public void OnPointerExit(PointerEventData e) { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }  _pointer=int.MinValue; }
        public void OnBeginDrag(PointerEventData e) { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }  _pointer=int.MinValue; }
        public void OnCancel(BaseEventData e) { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }  _pointer=int.MinValue; }
        #endregion
    }
}

#else
using UnityEngine; using UnityEngine.UI; using UnityEngine.EventSystems; using Ember.UIExtension; using TMPro; namespace Game.UI { public sealed class GMCircleHit : MonoBehaviour, ICanvasRaycastFilter, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler, IPointerExitHandler, IBeginDragHandler, ICancelHandler {

private void Awake() { GMReleaseView.Suppress(gameObject); enabled=false; }
private void OnEnable() { GMReleaseView.Suppress(gameObject); enabled=false; }
public void Configure(Button button, float hit, float visible) {} public bool IsRaycastLocationValid(Vector2 screen, Camera camera) => false; public void OnPointerDown(PointerEventData e) {} public void OnPointerUp(PointerEventData e) {} public void OnPointerClick(PointerEventData e) {} public void OnPointerExit(PointerEventData e) {} public void OnBeginDrag(PointerEventData e) {} public void OnCancel(BaseEventData e) {}
} }
#endif

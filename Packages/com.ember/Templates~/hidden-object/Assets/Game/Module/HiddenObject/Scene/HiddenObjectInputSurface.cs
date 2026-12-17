using System;
using Cysharp.Threading.Tasks;
using Ember.Basic;
using Ember.Camera;
using Ember.Core;
using Game.Input;
using Game.SceneFlow;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace Game.HiddenObject
{
    public sealed class HiddenObjectInputSurface : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler, IInitializePotentialDragHandler, ICancelHandler, ICanvasRaycastFilter
    {
        #region 内部参数
        private RectTransform _rect;
        private Canvas _canvas;
        private readonly Vector3[] _corners=new Vector3[4];
        private readonly System.Collections.Generic.List<RaycastResult> _raycasts = new(16);
        private PointerEventData _readinessPointer;
        private HiddenObjectRectWindowProvider _rawProvider;
        #endregion
        #region 生命周期
        private void Awake(){_rect=(RectTransform)transform;_canvas=GetComponentInParent<Canvas>();}
        private void OnDisable(){var world=HiddenObjectWorld.Current;if(world!=null&&world.OwnsInputSurface(this))world.CancelGesture();}
        #endregion
        #region 外部方法
        public Rect ScreenRect()
        {
            var world=HiddenObjectWorld.Current;if(world!=null&&world.OwnsInputSurface(this))return world.PlayableScreenRect;
            return TryGetRawScreenRect(out var rect)?rect:default;
        }
        public bool TryGetRawScreenRect(out Rect rect)
        {if(_rect==null)_rect=transform as RectTransform;_rawProvider??=new HiddenObjectRectWindowProvider(_rect,"ui.input.coverage");var context=new HiddenObjectWindowContext(new Vector2(Screen.width,Screen.height),Screen.safeArea,0,0);bool valid=_rawProvider.TryResolve(context,out var result);rect=result.RawRect;return valid;}
        public bool IsRaycastLocationValid(Vector2 point,Camera camera)
        {var world=HiddenObjectWorld.Current;return world!=null&&world.OwnsInputSurface(this)&&world.WindowValid&&world.PlayableScreenRect.Contains(point);}
        public bool IsReadyForPlay()
        {
            if (!isActiveAndEnabled || EventSystem.current == null) return false;
            var rect = ScreenRect(); if (rect.width <= 1 || rect.height <= 1) return false;
            return ReceivesPoint(rect.center);
        }
        internal bool ReceivesPoint(Vector2 point)
        {
            if(!isActiveAndEnabled||EventSystem.current==null)return false;
            _readinessPointer ??= new PointerEventData(EventSystem.current);
            _readinessPointer.position = point; _raycasts.Clear();
            EventSystem.current.RaycastAll(_readinessPointer, _raycasts);
            return _raycasts.Count > 0 && _raycasts[0].gameObject.GetComponentInParent<HiddenObjectInputSurface>() == this;
        }
        private HiddenObjectWorld EventOwner(){var world=HiddenObjectWorld.Current;return world!=null&&world.OwnsInputSurface(this)?world:null;}
        public void OnPointerDown(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left) EventOwner()?.PointerDown(e.pointerId, e.position); }
        public void OnPointerUp(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left) EventOwner()?.PointerUp(e.pointerId, e.position); }
        public void OnDrag(PointerEventData e) => EventOwner()?.PointerMove(e.pointerId, e.position);
        public void OnInitializePotentialDrag(PointerEventData e) => e.useDragThreshold = false;
        public void OnCancel(BaseEventData e) => EventOwner()?.CancelGesture();
        #endregion
    }
}

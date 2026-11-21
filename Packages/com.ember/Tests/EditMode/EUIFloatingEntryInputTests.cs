using System;
using System.Reflection;
using Ember.UIExtension;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using Object = UnityEngine.Object;

namespace Ember.UI.Tests
{
    public sealed class EUIFloatingEntryInputTests
    {
        #region 内部参数
        private GameObject _root, _object;
        private EUIFloatingEntry _entry;
        private RectTransform _rect;
        private string _key;
        private Vector2 _center;
        private int _primary, _secondary, _long, _drag;
        #endregion

        #region 外部方法
        [SetUp]
        public void Setup()
        {
            _primary = _secondary = _long = _drag = 0;
            _root = new GameObject("Input test canvas", typeof(RectTransform), typeof(Canvas));
            _root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            _object = new GameObject("Circle entry", typeof(RectTransform)); _object.SetActive(false);
            _rect = (RectTransform)_object.transform; _rect.SetParent(_root.transform, false); _rect.sizeDelta = new Vector2(76, 76);
            _object.AddComponent<EUIBackdropGraphic>().Radius = 38;
            _entry = _object.AddComponent<EUIFloatingEntry>(); _key = "Ember.Tests.Floating." + Guid.NewGuid().ToString("N");
            typeof(EUIFloatingEntry).GetField("_positionKey", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_entry, _key);
            _object.SetActive(true); Canvas.ForceUpdateCanvases(); Lifecycle("OnEnable");
            _center = RectTransformUtility.WorldToScreenPoint(null, _rect.position);
            _entry.Activated += () => _primary++; _entry.SecondaryActivated += () => _secondary++;
            _entry.LongPressed += () => _long++; _entry.DragStarted += () => _drag++;
        }

        [TearDown]
        public void Teardown()
        {
            Object.DestroyImmediate(_root);
            PlayerPrefs.DeleteKey(_key + ".Right"); PlayerPrefs.DeleteKey(_key + ".Y");
        }

        [Test]
        public void DefaultConsumerIgnoresRightAndRetainsPrimaryActivation()
        {
            var right = Pointer(PointerEventData.InputButton.Right); _entry.OnPointerDown(right); _entry.OnPointerUp(right);
            var left = Pointer(PointerEventData.InputButton.Left); _entry.OnPointerDown(left); _entry.OnPointerUp(left);
            Assert.That((_primary, _secondary, _long), Is.EqualTo((1, 0, 0)));
        }

        [Test]
        public void CompleteRightClickIsSecondaryOnlyAndDuplicateReleaseIsIgnored()
        {
            _entry.SecondaryActivationEnabled = _entry.LongPressEnabled = true;
            var right = Pointer(PointerEventData.InputButton.Right); _entry.OnPointerDown(right); _entry.OnPointerDown(right);
            ElapseLongPress(); _entry.OnPointerUp(right); _entry.OnPointerUp(right);
            Assert.That((_primary, _secondary, _long, _drag), Is.EqualTo((0, 1, 0, 0)));
        }

        [Test]
        public void SharedMouseIdRightEventsCannotEndOrDragAnActiveLeftGesture()
        {
            _entry.SecondaryActivationEnabled = true;
            var left = Pointer(PointerEventData.InputButton.Left); var right = Pointer(PointerEventData.InputButton.Right);
            _entry.OnPointerDown(left); _entry.OnPointerDown(right); right.position += Vector2.right * 30;
            _entry.OnDrag(right); _entry.OnEndDrag(right); _entry.OnPointerUp(right);
            Assert.That((_primary, _secondary, _drag), Is.EqualTo((0, 0, 0)));
            _entry.OnPointerUp(left); Assert.That((_primary, _secondary), Is.EqualTo((1, 0)));
        }

        [Test]
        public void SharedMouseIdLeftEventsCannotEndOrDragAnActiveRightGesture()
        {
            _entry.SecondaryActivationEnabled = true;
            var right = Pointer(PointerEventData.InputButton.Right); var left = Pointer(PointerEventData.InputButton.Left);
            _entry.OnPointerDown(right); _entry.OnPointerDown(left); left.position += Vector2.right * 30;
            _entry.OnDrag(left); _entry.OnEndDrag(left); _entry.OnPointerUp(left);
            Assert.That((_primary, _secondary, _drag), Is.EqualTo((0, 0, 0)));
            _entry.OnPointerUp(right); Assert.That((_primary, _secondary), Is.EqualTo((0, 1)));
        }

        [Test]
        public void RightDragNeverMovesDocksOrInvokesAnyActivation()
        {
            _entry.SecondaryActivationEnabled = true; var before = _rect.anchoredPosition;
            var right = Pointer(PointerEventData.InputButton.Right); _entry.OnPointerDown(right); right.position += Vector2.right * 30;
            _entry.OnDrag(right); _entry.OnPointerUp(right); _entry.OnEndDrag(right);
            Assert.That((_primary, _secondary, _long, _drag), Is.EqualTo((0, 0, 0, 0)));
            Assert.That(_rect.anchoredPosition, Is.EqualTo(before));
            Assert.That(PlayerPrefs.HasKey(_key + ".Right") || PlayerPrefs.HasKey(_key + ".Y"), Is.False);
        }

        [Test]
        public void RightPressAndReleaseRespectTheCircleRatherThanItsBoundingBox()
        {
            _entry.SecondaryActivationEnabled = true;
            var right = Pointer(PointerEventData.InputButton.Right); _entry.OnPointerDown(right);
            right.position = RectTransformUtility.WorldToScreenPoint(null, _rect.TransformPoint(_rect.rect.max - Vector2.one));
            _entry.OnPointerUp(right); _entry.OnPointerDown(right); right.position = _center; _entry.OnPointerUp(right);
            Assert.That((_primary, _secondary), Is.EqualTo((0, 0)));
        }

        [Test]
        public void LeftLongPressFiresOnceAndReleaseDoesNotActivatePrimary()
        {
            _entry.SecondaryActivationEnabled = _entry.LongPressEnabled = true;
            var left = Pointer(PointerEventData.InputButton.Left); _entry.OnPointerDown(left); ElapseLongPress(); ElapseLongPress();
            _entry.OnPointerUp(left); Assert.That((_primary, _secondary, _long), Is.EqualTo((0, 0, 1)));
        }

        [TestCase("cancel")]
        [TestCase("focus")]
        [TestCase("disable")]
        public void CancelledRightCannotToggleOnLateReleaseAndNextClickStillWorks(string reason)
        {
            _entry.SecondaryActivationEnabled = true;
            var right = Pointer(PointerEventData.InputButton.Right); _entry.OnPointerDown(right);
            if (reason == "cancel") _entry.OnCancel(null);
            else if (reason == "focus") typeof(EUIFloatingEntry).GetMethod("OnApplicationFocus", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(_entry, new object[] { false });
            else { Lifecycle("OnDisable"); _object.SetActive(false); }
            _entry.OnPointerUp(right); Assert.That(_secondary, Is.Zero);
            _object.SetActive(true); Lifecycle("OnEnable"); _entry.OnPointerDown(right); _entry.OnPointerUp(right); Assert.That(_secondary, Is.EqualTo(1));
        }

        [Test]
        public void SecondaryCallbackReentryCannotConsumeTheSameReleaseTwice()
        {
            _entry.SecondaryActivationEnabled = true; var right = Pointer(PointerEventData.InputButton.Right);
            _entry.SecondaryActivated += () => _entry.OnPointerUp(right);
            _entry.OnPointerDown(right); _entry.OnPointerUp(right); Assert.That(_secondary, Is.EqualTo(1));
        }

        [Test]
        public void DisablingOptInWhilePressedSuppressesThePendingSecondary()
        {
            _entry.SecondaryActivationEnabled = true; var right = Pointer(PointerEventData.InputButton.Right);
            _entry.OnPointerDown(right); _entry.SecondaryActivationEnabled = false; _entry.OnPointerUp(right);
            Assert.That((_primary, _secondary), Is.EqualTo((0, 0)));
        }
        #endregion

        #region 内部方法
        // A regular MonoBehaviour does not receive play lifecycle callbacks from this EditMode fixture.
        private void Lifecycle(string method) => typeof(EUIFloatingEntry).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(_entry, null);
        private PointerEventData Pointer(PointerEventData.InputButton button) => new(EventSystem.current) { pointerId = 17, button = button, position = _center };
        private void ElapseLongPress()
        {
            typeof(EUIFloatingEntry).GetField("_pressedAt", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_entry, Time.unscaledTime - 1);
            typeof(EUIFloatingEntry).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(_entry, null);
        }
        #endregion
    }
}

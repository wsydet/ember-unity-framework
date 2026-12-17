using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Ember.Core;
using Ember.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

[assembly: InternalsVisibleTo("Ember.RuntimeBlueprint.Editor.Tests")]

namespace Ember.RuntimeBlueprint
{
    // Id 只在所属会话内有效，0 表示没有可证端点。
    public readonly struct EmberNode
    {
        public readonly long Generation, Id, Presentation;
        // 页面入栈尚未证实显示时 Presentation 为 -1，不能用来定位、追踪或画送达。
        public readonly long OpenRequest, Gap;
        public readonly long? Binding;
        public readonly string Assembly, Type;
        internal EmberNode(long generation, long id, Type type, long presentation = 0,
            long openRequest = 0, long? binding = null, long gap = 0)
        {
            OpenRequest = openRequest;
            Binding = binding;
            Gap = gap;
            Generation = generation;
            Id = id;
            Type = type.FullName;
            Assembly = type.Assembly.GetName().Name;
            Presentation = presentation;
        }
    }

    public readonly struct EmberPageSnapshot
    {
        public readonly EmberNode Node, Owner;
        public readonly string Name, Group;
        public readonly int Index;
        public readonly string ObjectId, SceneHandle;
        public readonly string Context, SortSource;
        public readonly bool Overlay;
        public readonly int? LayerValue, Order, RenderOrder;
        public readonly PageState State;
        public readonly bool Blocked, Covered, PopupCover, ViewportCover, Closing, Cached, AutoDestroy, Disposed, Alive;
        public readonly bool? Takeover, Visible, InteractionIntent, Interactable, Raycasts;
        public readonly float Delay;
        public readonly float? Remaining;
        public readonly long CompletedPresentation;
        public readonly string OpenStage;
        public readonly long? Binding;
        public readonly bool Expired;

        internal EmberPageSnapshot(EmberNode node, EUIPage p, string group, int index, EmberNode owner, bool cached)
        {
            Node = node;
            Owner = owner;
            Group = group;
            Index = index;
            Name = p.Name;
            State = p.State;
            CompletedPresentation = p.CompletedPresentation;
            OpenStage = p.RouteAttempt == null ? null : p.RouteAttempt.Result ?? "Pending";
            Binding = p.DataBinding.CurrentVersion;
            Expired = cached && p.ShouldDisposeNow();
            Blocked = p.ModalInputBlocked;
            Covered = p.RenderingCovered;
            PopupCover = p.PopupCover;
            ViewportCover = p.ViewportCover;
            Takeover = p.ViewportOwner;
            Closing = p.CloseRequested || State == PageState.Hiding;
            Cached = cached;
            AutoDestroy = p.AutoDestroy;
            Delay = p.DestroyDelay;
            Remaining = cached && p.IsClosing ? Mathf.Max(0, Delay - (Time.realtimeSinceStartup - p.ClosedAt)) : null;
            Disposed = p.IsDisposed;
            var go = p.GameObject;
            Alive = go;
#if UNITY_6000_5_OR_NEWER
            ObjectId = go ? go.GetEntityId().ToString() : null;
#else
            ObjectId = go ? go.GetInstanceID().ToString() : null;
#endif
            SceneHandle = go ? EmberSources.Handle(go.scene) : null;
            var groupView = p.CanvasGroup;
            var canvas = p.Canvas;
            InteractionIntent = groupView ? p.WantsInteraction : null;
            Interactable = groupView ? groupView.interactable : null;
            Raycasts = groupView ? groupView.blocksRaycasts : null;
            // 只沿当前页的父链取有效排序源。相机身份包含其渲染目标，跨相机不推断合成次序。
            var root = canvas ? canvas.rootCanvas : null;
            var sorting = canvas;
            bool hidden = false;
            for (var t = canvas ? canvas.transform : null; t; t = t.parent)
            {
                if (t.TryGetComponent<CanvasGroup>(out var alpha) && alpha.alpha <= 0) hidden = true;
                if (t.TryGetComponent<Canvas>(out var parent))
                {
                    if (!parent.isActiveAndEnabled) hidden = true;
                    if (sorting != root && !sorting.overrideSorting) sorting = parent;
                }
            }
            Overlay = root && root.renderMode == RenderMode.ScreenSpaceOverlay;
            var camera = root ? root.worldCamera : null;
            Context = null;
            if (Overlay) Context = $"屏幕 D{root.targetDisplay}";
            else if (root && root.renderMode == RenderMode.ScreenSpaceCamera && camera)
            {
                if (!camera.isActiveAndEnabled) hidden = true;
#if UNITY_6000_5_OR_NEWER
                string id = camera.GetEntityId().ToString();
#else
                string id = camera.GetInstanceID().ToString();
#endif
                Context = $"相机 {id} " + (camera.targetTexture ? "RT " + camera.targetTexture.name : $"D{camera.targetDisplay}");
            }
            SortSource = !sorting ? "无 Canvas" : (sorting == canvas ? "自身" : "父级") +
                (sorting.overrideSorting ? "接管" : "根") + " · " + sorting.sortingLayerName;
            LayerValue = sorting && SortingLayer.IsValid(sorting.sortingLayerID)
                ? SortingLayer.GetLayerValueFromID(sorting.sortingLayerID) : null;
            Order = sorting ? sorting.sortingOrder : null;
            RenderOrder = canvas ? canvas.renderOrder : null;
            // EUI 根层显示资格。未对屏幕像素、子图透明度或射线命中作推断。
            Visible = hidden || !go || !go.activeInHierarchy || cached || Disposed || Covered || ViewportCover || PopupCover ||
                State is PageState.Closed or PageState.ViewHidden or PageState.Loaded or PageState.Loading or PageState.Unloaded
                ? false : !canvas || !groupView ? null : canvas.isActiveAndEnabled && groupView.alpha > 0;
        }
    }

    public enum EmberPauseSource { Unknown, User, Internal }

    public readonly struct EmberPauseReason
    {
        public readonly EmberPauseSource Source;
        public readonly string Owner, Code;
        public EmberPauseReason(EmberPauseSource source, string owner, string code)
        {
            Source = source;
            Owner = owner;
            Code = code;
        }
    }

    public sealed class EmberSnapshot
    {
        public long Generation { get; internal set; }
        public bool Online => Generation != 0;
        public string ActiveScene { get; internal set; }
        public string FrameworkScene { get; internal set; }
        public IReadOnlyList<(string Handle, string Name, string Path, bool Loaded)> Scenes { get; internal set; }
        public string BusinessScene { get; internal set; }
        public string BackingScene { get; internal set; }
        public EmberNode Current { get; internal set; }
        public EmberNode Previous { get; internal set; }
        public IReadOnlyList<(EmberNode Node, string Scene)> Overlays { get; internal set; }
            = Array.Empty<(EmberNode, string)>();
        public long? ActiveRequest { get; internal set; }
        public (long Request, EmberTransitionStatus Status)? LastResult { get; internal set; }
        public bool EditorPaused { get; internal set; }
        public bool? ClockPaused { get; internal set; }
        public float UnityScale { get; internal set; }
        public float? ClockScale { get; internal set; }
        public IReadOnlyList<EmberPauseReason> Reasons { get; internal set; }
        public bool? BatchInitialized { get; internal set; }
        public bool? Discovered { get; internal set; }
        public IReadOnlyList<(EmberNode Node, string Result)> Managers { get; internal set; }
            = Array.Empty<(EmberNode, string)>();
        public IReadOnlyList<(EmberNode Node, int Phase, bool Enabled, bool EverInitialized, bool Active,
            string Result, string Reset, bool TestAssembly)> Modules { get; internal set; }
            = Array.Empty<(EmberNode, int, bool, bool, bool, string, string, bool)>();
        public IReadOnlyList<EmberPageSnapshot> Pages { get; internal set; } = Array.Empty<EmberPageSnapshot>();
        public EmberNode ScenePublisher { get; internal set; }
    }
}

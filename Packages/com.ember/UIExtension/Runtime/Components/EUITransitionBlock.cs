// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
// Package: com.ember

using System;
using System.Collections.Generic;

using Cysharp.Threading.Tasks;

using DG.Tweening;

using Ember.Basic;
using Ember.Core;
using Ember.UI;

using Sirenix.OdinInspector;

using UnityEngine;
using UnityEngine.UI;

namespace Ember.UIExtension
{
    /// <summary>
    /// 方块过渡动画组件，实现 <see cref="IEUITransitionEffect"/> 接口。
    /// 选中该子物体可在 Inspector 中配置所有参数并预览动画。
    /// </summary>
    public class EUITransitionBlock : MonoBehaviour, IEUIControlledTransitionEffect, IEUITransitionHandler,
        IEUITransitionLifecycle
    {
        private const string GROUP = "L1: 方块过渡";

        #region 编辑器面板参数

#if UNITY_EDITOR
        [FoldoutGroup("$GROUP", Expanded = true)]
        [BoxGroup("$GROUP/预设", ShowLabel = false)]
        [Title("预设", "选一个预设自动填充进入/退出排布和动画类型。选「自定义」后手动微调。")]
        [OnValueChanged("ApplyPreset")]
        [ValueDropdown("GetPresetItems")]
        [SerializeField] private EUIBlockPreset _preset = EUIBlockPreset.SideWipe;
#endif

        [BoxGroup("$GROUP/单块旋转缩放", ShowLabel = false)]
        [Title("单块旋转缩放", "一整块矩形由中心旋转放大；用时使用下方进入/退出时长，调用方 duration 覆盖对应阶段。")]
        [LabelText("启用单块旋转缩放")]
        [SerializeField] private bool _singleBlockRotation;

        [BoxGroup("$GROUP/单块旋转缩放"), ShowIf("_singleBlockRotation")]
        [LabelText("进入旋转角度（°）"), MinValue(0f)]
        [SerializeField] private float _singleEnterAngle = 90f;

        [BoxGroup("$GROUP/单块旋转缩放"), ShowIf("_singleBlockRotation")]
        [LabelText("进入顺时针")]
        [SerializeField] private bool _singleEnterClockwise = true;

        [BoxGroup("$GROUP/单块旋转缩放"), ShowIf("_singleBlockRotation")]
        [LabelText("退出旋转角度（°）"), MinValue(0f)]
        [SerializeField] private float _singleExitAngle = 90f;

        [BoxGroup("$GROUP/单块旋转缩放"), ShowIf("_singleBlockRotation")]
        [LabelText("退出顺时针")]
        [SerializeField] private bool _singleExitClockwise = false;

        [BoxGroup("$GROUP/单块旋转缩放"), ShowIf("_singleBlockRotation")]
        [ShowInInspector, ReadOnly, LabelText("平均角速度")]
        private string SingleAngularSpeedDisplay =>
            $"进入 {AngularSpeedText(_singleEnterAngle, ResolveDuration(true, -1f))}；退出 {AngularSpeedText(_singleExitAngle, ResolveDuration(false, -1f))}（调用方覆盖时按实际用时计算）";

        [BoxGroup("$GROUP/方块外观", ShowLabel = false)]
        [Title("方块外观")]
        [Tooltip("方块颜色（未使用贴图时生效）")]
        [HideIf("_useBlockTexture")]
        [SerializeField] private Color _blockColor = Color.black;

        [BoxGroup("$GROUP/方块外观")]
        [Tooltip("使用贴图；网格模式按格切片，单块模式使用整张贴图。")]
        [InfoBox("图片宽高比宜与网格或单块视口比例一致，否则会拉伸；保证遮幕的贴图需完全不透明。", InfoMessageType.Warning, "_useBlockTexture")]
        [SerializeField] private bool _useBlockTexture = false;

        [BoxGroup("$GROUP/方块外观")]
        [Tooltip("方块贴图；单块模式保持视口矩形比例，整张贴图随矩形等比放大。")]
        [ShowIf("_useBlockTexture")]
        [SerializeField] private Texture2D _blockTexture;

#if UNITY_EDITOR
        [BoxGroup("$GROUP/方块外观")]
        [Tooltip("方块动画曲线预设。选一个自动填充下方 6 条曲线；选「自定义」后手动微调。")]
        [OnValueChanged("ApplyCurvePreset")]
        [ValueDropdown("GetCurvePresetItems")]
        [SerializeField] private EUIBlockCurvePreset _curvePreset = EUIBlockCurvePreset.GrowSmooth;
#endif

        [BoxGroup("$GROUP/方块外观")]
        [InlineProperty]
        [HideLabel]
        [Tooltip("6 条动画曲线。单块模式 Rotation 使用 0→1 的归一化旋转进度，由角度/方向决定实际旋转；端点固定为隐藏/覆盖。")]
        [SerializeField] private EUIBlockCurves _curveAnimation = new();

        [BoxGroup("$GROUP/网格", ShowLabel = false)]
        [HideIf("_singleBlockRotation")]
        [Title("网格")]
        [Tooltip("自动根据 Canvas 尺寸计算网格行列数")]
        [SerializeField] private bool _autoGridSize = true;

        [BoxGroup("$GROUP/网格")]
        [HideIf("_singleBlockRotation")]
        [Tooltip("固定列数（autoGridSize=false 时生效）")]
        [HideIf("_autoGridSize")]
        [SerializeField] private int _fixedColumns = 8;

        [BoxGroup("$GROUP/网格")]
        [HideIf("_singleBlockRotation")]
        [Tooltip("自动计算时每个方块的目标像素大小")]
        [ShowIf("_autoGridSize")]
        [SerializeField] private EUIBlockSize _targetBlockSize = EUIBlockSize.Size128;

        [BoxGroup("$GROUP/网格")]
        [HideIf("_singleBlockRotation")]
        [ShowInInspector]
        [ReadOnly]
        [LabelText("当前网格")]
        private string GridRatioDisplay
        {
            get
            {
                RectTransform rect = _containerRect != null ? _containerRect : GetComponent<RectTransform>();
                float cw = rect != null && rect.rect.width > 0f ? rect.rect.width : Screen.width;
                float ch = rect != null && rect.rect.height > 0f ? rect.rect.height : Screen.height;
                Vector2Int grid = ComputeGridSize(cw, ch);
                return $"{grid.x}×{grid.y}（宽高比 {grid.x}:{grid.y}）";
            }
        }

        [BoxGroup("$GROUP/进入动画", ShowLabel = false)]
        [Title("进入动画")]
        [Tooltip("进入排布模式")]
        [HideIf("_singleBlockRotation")]
        [DisableIf("IsPresetLocked")]
        [SerializeField] private EUIBlockOrderPattern _enterPattern = EUIBlockOrderPattern.SideWipe;

        [BoxGroup("$GROUP/进入动画")]
        [Tooltip("进入方向/基准角：侧扫=上下左右，螺旋/对角擦除/逐行=四角")]
        [ShowIf("ShowDirection")]
        [SerializeField] private EUIBlockDirection _enterDirection = EUIBlockDirection.Top;

        [BoxGroup("$GROUP/进入动画")]
        [Tooltip("菱形扩散方向：勾选=从中心向外扩散，不勾选=从边缘向内收缩")]
        [ShowIf("ShowDiamondParams")]
        [SerializeField] private bool _diamondOutward = true;

        [BoxGroup("$GROUP/进入动画")]
        [Tooltip("螺旋旋转方向：勾选=顺时针，不勾选=逆时针")]
        [ShowIf("ShowSpiralParams")]
        [SerializeField] private bool _spiralClockwise = true;

        [BoxGroup("$GROUP/进入动画")]
        [Tooltip("螺旋扫入方向：勾选=从中心向外，不勾选=从外向内")]
        [ShowIf("ShowSpiralParams")]
        [SerializeField] private bool _spiralCenterOut = false;

        [BoxGroup("$GROUP/进入动画")]
        [Tooltip("逐行扫描方向：勾选=水平行（自上而下），不勾选=垂直列（自左而右）。先奇数行/列、后偶数行/列，形成交错效果。")]
        [ShowIf("ShowLinesParams")]
        [SerializeField] private bool _linesHorizontal = true;

        [BoxGroup("$GROUP/进入动画")]
        [Tooltip("锯齿交错方向：勾选=锯齿线水平排布（逐行），不勾选=垂直排布（逐列）")]
        [ShowIf("ShowTeethParams")]
        [SerializeField] private bool _teethHorizontal = true;

        [BoxGroup("$GROUP/退出动画", ShowLabel = false)]
        [Title("退出动画")]
        [Tooltip("退出排布模式")]
        [HideIf("_singleBlockRotation")]
        [DisableIf("IsPresetLocked")]
        [SerializeField] private EUIBlockOrderPattern _exitPattern = EUIBlockOrderPattern.SideWipe;

        [BoxGroup("$GROUP/退出动画")]
        [Tooltip("勾选后退出动画与进入动画同向（顺放）；不勾选则退出为进入的反向（倒放，默认）。")]
        [HideIf("ShouldHideExitForward")]
        [SerializeField] private bool _exitForward = false;

        [BoxGroup("$GROUP/动画参数", ShowLabel = false)]
        [Title("动画参数")]
        [LabelText("进入时长 / 旋转用时（秒）")]
        [Tooltip("单次进入动画的总时长，同时是单块旋转与缩放用时，不含会话保持。非负 duration 参数覆盖此值。")]
        [MinValue(0f)]
        [SerializeField] private float _transitionDuration = 0.8f;

        [BoxGroup("$GROUP/动画参数")]
        [LabelText("退出时长 / 旋转用时（秒）")]
        [Tooltip("退出时长；负值沿用原过渡时长，兼容已有 Prefab。")]
        [SerializeField] private float _exitDuration = -1f;

        [BoxGroup("$GROUP/动画参数")]
        [Tooltip("方块组间错开间隔（秒）")]
        [HideIf("_singleBlockRotation")]
        [Range(0f, 0.1f)]
        [SerializeField] private float _staggerInterval = 0.03f;

        #endregion

        // --------------------------------------------------------

        #region 内部参数

        private readonly List<BlockEntry> _pool = new();
        private readonly List<List<Vector2Int>> _singleBlockOrder = new() { new() { Vector2Int.zero } };
        private int _activeCount;
        private int _animationVersion;
        private bool _routed;
        private bool _covered;
        private readonly Vector3[] _viewportCorners = new Vector3[4];
        private bool[] _occupied = Array.Empty<bool>();

        private RectTransform _containerRect;
        private Vector2Int _gridSize;
        private float _blockSize;
        private Vector2 _gridContainerSize;
        private bool _gridDirty = true;

        private OrderCache _enterCache = new();
        private OrderCache _exitCache = new();

        private const string TAG = LogTags.EmberUI;

        /// <summary>退出方向：默认取进入方向的反向（倒放）；勾选「退出顺放」后与进入同向。</summary>
        private EUIBlockDirection ExitDirection => _exitForward ? _enterDirection : Opposite(_enterDirection);

        #endregion

        // --------------------------------------------------------

        #region 生命周期

        private void Awake()
        {
            _containerRect = GetComponent<RectTransform>();
            if (_containerRect == null)
                _containerRect = gameObject.AddComponent<RectTransform>();

            _containerRect.anchorMin = Vector2.zero;
            _containerRect.anchorMax = Vector2.one;
            _containerRect.offsetMin = Vector2.zero;
            _containerRect.offsetMax = Vector2.zero;

            // 不挂独立 Canvas：方块（RawImage）直接渲染在父页面 Canvas 上，
            // 按兄弟顺序位于 Background 之后、进度条之前，从而盖住下层页面且被进度条覆盖。
            // （曾用 overrideSorting=-1 独立 Canvas，会落到所有页面之后导致方块不可见）
        }

        private void OnDestroy()
        {
            KillAllTweens();
#if UNITY_EDITOR
            if (!Application.isPlaying) DestroyPooledBlocks();
#endif
        }

        private void OnDisable() => HideAllImmediate();

        private void OnRectTransformDimensionsChange()
        {
            _gridDirty = true;
            RefreshSingleBlockGeometry();
        }

        private void LateUpdate() => RefreshSingleBlockGeometry();

        private void RefreshSingleBlockGeometry()
        {
            if (_singleBlockRotation && _activeCount > 0 && _pool[0].Rect != null)
            {
                EnsureGrid();
                _pool[0].Rect.sizeDelta = GetSingleBlockCoverSize();
            }
        }

        #endregion

        // --------------------------------------------------------

        #region IEUITransitionEffect 实现

        public bool HasActiveBlocks => _activeCount > 0;

        [HasGC]
        public void PrepareTransition(EUITransitionPlayback playback)
        {
            playback.Cancellation.ThrowIfCancellationRequested();
            HideAllImmediate();
            ValidateTransition();
            _routed = true;
        }

        [HasGC]
        public void ValidateTransition()
        {
            ResolveDuration(true, -1f);
            ResolveDuration(false, -1f);
            if (!float.IsFinite(_exitDuration) || !float.IsFinite(_staggerInterval) || _staggerInterval < 0f)
                throw new InvalidOperationException("请检查退出时长或组间隔。");
            if (transform is not RectTransform)
                throw new InvalidOperationException("方块组件需要 RectTransform。");
            if (!_singleBlockRotation && (_curveAnimation?.XScale == null || _curveAnimation.YScale == null ||
                _curveAnimation.XPosition == null || _curveAnimation.YPosition == null ||
                _curveAnimation.Rotation == null || _curveAnimation.Alpha == null))
                throw new InvalidOperationException("请补齐方块动画曲线。");
            if (!_useBlockTexture) return;
            if (_blockTexture == null) throw new InvalidOperationException("方块贴图缺失。");
            if (!UnityEngine.Experimental.Rendering.GraphicsFormatUtility.HasAlphaChannel(_blockTexture.graphicsFormat))
                return;
            if (!_blockTexture.isReadable || Array.Exists(_blockTexture.GetPixels32(), pixel => pixel.a != 255))
                throw new InvalidOperationException("遮幕贴图必须完全不透明。请移除 Alpha 通道或启用可读以检查透明度。");
        }

        public bool IsCovered
        {
            get
            {
                if (!_covered || !isActiveAndEnabled || _activeCount == 0 ||
                    _activeCount != _gridSize.x * _gridSize.y) return false;
                var canvas = GetComponentInParent<Canvas>();
                if (canvas == null || !canvas.isActiveAndEnabled) return false;
                var viewport = (RectTransform)canvas.rootCanvas.transform;
                viewport.GetWorldCorners(_viewportCorners);
                Rect bounds = _containerRect.rect;
                if (bounds.width <= 0f || bounds.height <= 0f || bounds.size != _gridContainerSize) return false;
                foreach (var corner in _viewportCorners)
                {
                    var point = _containerRect.InverseTransformPoint(corner);
                    if (point.x < bounds.xMin - .01f || point.x > bounds.xMax + .01f ||
                        point.y < bounds.yMin - .01f || point.y > bounds.yMax + .01f) return false;
                }
                for (int i = 0; i < _activeCount; i++)
                {
                    var raw = _pool[i].Raw;
                    if (raw == null || !raw.isActiveAndEnabled || raw.color.a != 1f ||
                        raw.canvasRenderer.GetInheritedAlpha() < .9999f) return false;
                }
                return true;
            }
        }

        [NoGC] public void TickCovered(EUITransitionPlayback playback) { }

        [NoGC]
        public void ResetTransition()
        {
            _routed = false;
            HideAllImmediate();
        }

        [HasGC]
        public async UniTask PlayEnterAsync(float duration = -1f)
        {
            var groups = GetOrder(true);
            if (groups == null || groups.Count == 0) return;
            await PlayTransitionAsync(groups, true, duration, new EUITransitionPlayback());
        }

        [HasGC]
        public async UniTask PlayExitAsync(float duration = -1f)
        {
            var groups = GetOrder(false);
            if (groups == null || groups.Count == 0) return;
            await PlayTransitionAsync(groups, false, duration, new EUITransitionPlayback());
        }

        [HasGC]
        public UniTask PlayEnterAsync(EUITransitionPlayback playback, float duration = -1f)
            => PlayTransitionAsync(GetOrder(true), true, duration, playback);

        [HasGC]
        public UniTask PlayExitAsync(EUITransitionPlayback playback, float duration = -1f)
            => PlayTransitionAsync(GetOrder(false), false, duration, playback);

        [NoGC]
        public void HideAllImmediate()
        {
            _covered = false;
            KillAllTweens();
            for (int i = 0; i < _activeCount; i++)
            {
                var entry = _pool[i];
                if (entry.Rect == null || entry.Raw == null) continue;
                entry.Raw.gameObject.SetActive(false);
                entry.Rect.localScale = Vector3.one;
                entry.Rect.localEulerAngles = Vector3.zero;
                var c = entry.Raw.color; c.a = 1f; entry.Raw.color = c;
            }
            _activeCount = 0;
        }

        #endregion

        // --------------------------------------------------------

        #region IEUITransitionHandler 实现

        /// <summary>作为预设过渡（替代 DefaultUITransitionHandler）的打开动画：面板立即可见 → 方块扫入覆盖。</summary>
        [HasGC]
        public async UniTask PlayShowAsync(GameObject page, float duration)
        {
            // 根 CanvasGroup alpha=0 会连同方块一起隐藏，故先把面板置为可见，由方块自身负责覆盖/揭示
            if (page != null)
            {
                var cg = page.GetComponent<CanvasGroup>();
                if (cg != null) cg.alpha = 1f;
            }
            await PlayEnterAsync(_singleBlockRotation ? duration : -1f);
        }

        /// <summary>作为预设过渡的关闭动画：方块扫出揭示新场景。</summary>
        [HasGC]
        public async UniTask PlayHideAsync(GameObject page, float duration)
        {
            await PlayExitAsync(_singleBlockRotation ? duration : -1f);
        }

        #endregion

        // --------------------------------------------------------

        #region 外部方法

        /// <summary>
        /// 渐入：方块扫入覆盖屏幕，动画结束后回调 <paramref name="onComplete"/>。
        /// 是 <see cref="PlayEnterAsync"/> 的回调封装，供外部在无需 await 时直接调用。
        /// </summary>
        /// <param name="onComplete">动画结束后的回调，可为 null。</param>
        [HasGC]
        public void FadeIn(Action onComplete = null)
        {
            PlayEnterWithCallback(onComplete).Forget();
        }

        /// <summary>
        /// 渐出：方块移出揭示内容，动画结束后回调 <paramref name="onComplete"/>。
        /// 是 <see cref="PlayExitAsync"/> 的回调封装，供外部在无需 await 时直接调用。
        /// </summary>
        /// <param name="onComplete">动画结束后的回调，可为 null。</param>
        [HasGC]
        public void FadeOut(Action onComplete = null)
        {
            PlayExitWithCallback(onComplete).Forget();
        }

        #endregion

        // --------------------------------------------------------

        #region 内部方法

        [HasGC]
        private async UniTask PlayEnterWithCallback(Action onComplete)
        {
            await PlayEnterAsync();
            onComplete?.Invoke();
        }

        [HasGC]
        private async UniTask PlayExitWithCallback(Action onComplete)
        {
            await PlayExitAsync();
            onComplete?.Invoke();
        }

        [HasGC]
        private async UniTask PlayTransitionAsync(List<List<Vector2Int>> groups, bool isEnter, float duration,
            EUITransitionPlayback playback)
        {
            if (playback == null) throw new ArgumentNullException(nameof(playback));
            playback.Cancellation.ThrowIfCancellationRequested();
            EnsureGrid();
            HideAllImmediate();
            int version = _animationVersion;
            float dur = ResolveDuration(isEnter, duration);
            int totalNeeded = 0;
            foreach (var group in groups) totalNeeded += group.Count;
            if (_routed) ValidateGridCoverage(groups, totalNeeded);
            EnsurePoolSize(totalNeeded);
            _activeCount = totalNeeded;
            float stagger = groups.Count > 1 ? Mathf.Min(_staggerInterval, dur / groups.Count) : 0f;
            float perBlock = Mathf.Max(0f, dur - stagger * (groups.Count - 1));
            float elapsed = 0f;
            try
            {
                while (true)
                {
                    playback.Cancellation.ThrowIfCancellationRequested();
                    if (this == null || version != _animationVersion || !isActiveAndEnabled)
                        throw new OperationCanceledException("Transition animation owner expired.");
                    SampleBlocks(groups, isEnter, elapsed, dur, stagger, perBlock);
                    if (elapsed >= dur) break;
                    await UniTask.Yield(PlayerLoopTiming.Update);
                    elapsed = Mathf.Min(dur, elapsed + playback.DeltaTime);
                }
                if (_routed && isEnter)
                {
                    // 零时长会在同一帧检查覆盖。先让 CanvasRenderer 同步刚激活的块和继承透明度。
                    Canvas.ForceUpdateCanvases();
                    playback.Cancellation.ThrowIfCancellationRequested();
                    if (this == null || version != _animationVersion || !isActiveAndEnabled)
                        throw new OperationCanceledException("Transition animation owner expired.");
                    _covered = true;
                }
                if ((_routed || _singleBlockRotation) && !isEnter) HideAllImmediate();
            }
            catch
            {
                if (this != null && version == _animationVersion) HideAllImmediate();
                throw;
            }
        }

        // 仅在映射动画开始时校验。数量相同也可能出现重复格和空洞。
        private void ValidateGridCoverage(List<List<Vector2Int>> groups, int count)
        {
            if (count != _gridSize.x * _gridSize.y)
                throw new InvalidOperationException($"转场网格 {_gridSize} 与动画格数 {count} 不匹配。");
            if (_occupied.Length < count) _occupied = new bool[count];
            else Array.Clear(_occupied, 0, count);
            foreach (var group in groups)
            foreach (var cell in group)
            {
                if ((uint)cell.x >= (uint)_gridSize.x || (uint)cell.y >= (uint)_gridSize.y)
                    throw new InvalidOperationException($"转场网格 {_gridSize} 存在越界格 {cell}。");
                int index = cell.y * _gridSize.x + cell.x;
                if (_occupied[index])
                    throw new InvalidOperationException($"转场网格 {_gridSize} 存在重复格 {cell}。");
                _occupied[index] = true;
            }
        }

        private void SampleBlocks(List<List<Vector2Int>> groups, bool isEnter, float elapsed, float duration,
            float stagger, float perBlock)
        {
            int index = 0;
            for (int gi = 0; gi < groups.Count; gi++)
            foreach (var gridPos in groups[gi])
            {
                var entry = _pool[index++];
                entry.Raw.gameObject.SetActive(true);
                ApplyBlockVisual(entry, gridPos.x, gridPos.y);
                entry.Rect.sizeDelta = _singleBlockRotation ? GetSingleBlockCoverSize() : new Vector2(_blockSize, _blockSize);
                float t = elapsed >= duration || perBlock <= 0f ? 1f : Mathf.Clamp01((elapsed - gi * stagger) / perBlock);
                ApplyCurves(entry.Rect, entry.Raw, GetBlockAnchoredPosition(gridPos.x, gridPos.y), isEnter ? t : 1f - t, isEnter);
            }
        }

        private void AnimateBlockEnter(BlockEntry entry, Vector2 targetPos, float delay, float duration, bool manualUpdate = false)
        {
            AnimateBlock(entry, targetPos, delay, duration, manualUpdate, isEnter: true);
        }

        private void AnimateBlockExit(BlockEntry entry, Vector2 fromPos, float delay, float duration, bool manualUpdate = false)
        {
            AnimateBlock(entry, fromPos, delay, duration, manualUpdate, isEnter: false);
        }

        private void AnimateBlock(BlockEntry entry, Vector2 position, float delay, float duration, bool manualUpdate, bool isEnter)
        {
            RectTransform rect = entry.Rect;
            RawImage raw = entry.Raw;
            UpdateType update = manualUpdate ? UpdateType.Manual : UpdateType.Normal;

            // 进度 0=隐藏初始态，1=完全显现；进入 0→1、退出 1→0。缓动由曲线本身编码，故 tween 用 Linear。
            float progress = isEnter ? 0f : 1f;
            ApplyCurves(rect, raw, position, progress, isEnter);

            DOTween.To(
                () => progress,
                x =>
                {
                    progress = x;
                    ApplyCurves(rect, raw, position, progress, isEnter);
                },
                isEnter ? 1f : 0f,
                duration
            ).SetTarget(rect).SetEase(Ease.Linear).SetDelay(delay).SetUpdate(update, isIndependentUpdate: true)
                .OnComplete(() => { if (_singleBlockRotation && !isEnter) HideAllImmediate(); });
        }

        /// <summary>按进度求值 6 条曲线并应用到方块（每帧调用，无 GC）。</summary>
        [NoGC]
        private void ApplyCurves(RectTransform rect, RawImage raw, Vector2 position, float progress, bool isEnter = true)
        {
            if (_singleBlockRotation)
            {
                ApplySingleBlockCurves(rect, raw, progress, isEnter);
                return;
            }
            // 映射遮幕的两端必须精确隐藏或铺满；中间采样及旧页面保留原始曲线。
            if (_routed && (progress <= 0f || progress >= 1f))
            {
                rect.localScale = progress <= 0f ? Vector3.zero : Vector3.one;
                rect.anchoredPosition = position;
                rect.localRotation = Quaternion.identity;
                var endpoint = raw.color;
                endpoint.a = progress <= 0f ? 0f : 1f;
                raw.color = endpoint;
                return;
            }
            var c = _curveAnimation;
            if (c == null) return;

            rect.localScale = new Vector3(c.XScale.Evaluate(progress), c.YScale.Evaluate(progress), 1f);
            rect.anchoredPosition = position + new Vector2(c.XPosition.Evaluate(progress), c.YPosition.Evaluate(progress)) * _blockSize;
            rect.localEulerAngles = new Vector3(0f, 0f, c.Rotation.Evaluate(progress) * 360f);
            var color = raw.color;
            color.a = Mathf.Clamp01(c.Alpha.Evaluate(progress));
            raw.color = color;
        }

        private float ResolveDuration(bool isEnter, float duration)
        {
            float value = duration >= 0f ? duration : !isEnter && _exitDuration >= 0f ? _exitDuration : _transitionDuration;
            if (float.IsNaN(duration) || float.IsInfinity(duration) || float.IsNaN(value) || float.IsInfinity(value))
                throw new ArgumentOutOfRangeException(nameof(duration), "Transition duration must be finite.");
            return Mathf.Max(0f, value);
        }

        private static string AngularSpeedText(float angle, float duration)
            => duration <= 0f ? "瞬时" : $"{Mathf.Abs(angle) / duration:0.##}°/秒";

        private float SingleCoveredAngle => Mathf.Abs(_singleEnterAngle) * (_singleEnterClockwise ? -1f : 1f);

        // 逆旋转后的四角投影：等比扩展与视口同宽高比的矩形，确保任意覆盖角度四角都在矩形内。
        private Vector2 GetSingleBlockCoverSize()
        {
            float w = _gridContainerSize.x, h = _gridContainerSize.y;
            float radians = SingleCoveredAngle * Mathf.Deg2Rad;
            float c = Mathf.Abs(Mathf.Cos(radians)), s = Mathf.Abs(Mathf.Sin(radians));
            float scale = Mathf.Max((c * w + s * h) / w, (s * w + c * h) / h);
            return new Vector2(w, h) * (scale * 1.002f);
        }

        private void ApplySingleBlockCurves(RectTransform rect, RawImage raw, float progress, bool isEnter)
        {
            EnsureGrid();
            var curves = _curveAnimation;
            bool covered = progress >= 1f, hidden = progress <= 0f;
            float rotation = covered ? 1f : hidden ? 0f : curves?.Rotation?.Evaluate(progress) ?? progress;
            float angle = isEnter ? SingleCoveredAngle * rotation : SingleCoveredAngle
                + Mathf.Abs(_singleExitAngle) * (_singleExitClockwise ? -1f : 1f) * (1f - rotation);
            rect.sizeDelta = GetSingleBlockCoverSize();
            rect.localEulerAngles = new Vector3(0f, 0f, angle);
            rect.localScale = hidden ? Vector3.zero : covered ? Vector3.one : new Vector3(
                curves?.XScale?.Evaluate(progress) ?? progress, curves?.YScale?.Evaluate(progress) ?? progress, 1f);
            rect.anchoredPosition = covered || hidden ? Vector2.zero : Vector2.Scale(_gridContainerSize,
                new Vector2(curves?.XPosition?.Evaluate(progress) ?? 0f, curves?.YPosition?.Evaluate(progress) ?? 0f));
            var color = raw.color;
            color.a = hidden ? 0f : covered ? 1f : Mathf.Clamp01(curves?.Alpha?.Evaluate(progress) ?? 1f);
            raw.color = color;
        }

        [NoGC]
        private static EUIBlockDirection Opposite(EUIBlockDirection direction)
        {
            return direction switch
            {
                EUIBlockDirection.Top => EUIBlockDirection.Bottom,
                EUIBlockDirection.Bottom => EUIBlockDirection.Top,
                EUIBlockDirection.Left => EUIBlockDirection.Right,
                EUIBlockDirection.Right => EUIBlockDirection.Left,
                EUIBlockDirection.TopLeft => EUIBlockDirection.BottomRight,
                EUIBlockDirection.TopRight => EUIBlockDirection.BottomLeft,
                EUIBlockDirection.BottomLeft => EUIBlockDirection.TopRight,
                EUIBlockDirection.BottomRight => EUIBlockDirection.TopLeft,
                _ => direction, // Random 等无确定反向，原样返回
            };
        }

        [NoGC]
        private void EnsureGrid()
        {
            if (_containerRect == null)
            {
                _containerRect = GetComponent<RectTransform>();
                if (_containerRect == null) throw new InvalidOperationException("Transition block requires a RectTransform.");
                _gridDirty = true;
            }
            Rect rect = _containerRect.rect;
            float cw = rect.width > 0f ? rect.width : Screen.width;
            float ch = rect.height > 0f ? rect.height : Screen.height;
            // Reused curtains may open after the Canvas resolution or parent layout changes.
            // The cached order and block size must describe the current container.
            if (!_gridDirty && Mathf.Approximately(_gridContainerSize.x, cw)
                && Mathf.Approximately(_gridContainerSize.y, ch)) return;
            _gridDirty = false;
            _gridContainerSize = new Vector2(cw, ch);

            _gridSize = ComputeGridSize(cw, ch);

            // 取 Max 而非 Min：让方块取长边那侧的整格，短边那侧略微溢出屏幕，
            // 保证网格始终盖满全屏（否则 Min 会在宽高比不整除时留下边缘缺口）。
            _blockSize = Mathf.Max(cw / _gridSize.x, ch / _gridSize.y);
            _enterCache.Clear();
            _exitCache.Clear();
        }

        /// <summary>
        /// 按当前屏幕尺寸与网格参数计算行列数（纯计算，不缓存）。
        /// 供 <see cref="EnsureGrid"/> 与 Inspector 的「当前网格」展示共用。
        /// </summary>
        [NoGC]
        private Vector2Int ComputeGridSize(float cw, float ch)
        {
            if (_singleBlockRotation) return Vector2Int.one;
            int cols, rows;
            if (_autoGridSize)
            {
                int target = (int)_targetBlockSize;
                cols = Mathf.CeilToInt(cw / target);
                rows = Mathf.CeilToInt(ch / target);
            }
            else
            {
                cols = _fixedColumns;
                rows = Mathf.Max(1, Mathf.CeilToInt(_fixedColumns / (cw / Mathf.Max(ch, 1f))));
            }
            if (cols % 2 == 0) cols++;
            if (rows % 2 == 0) rows++;
            return new Vector2Int(cols, rows);
        }

        [NoGC]
        private Vector2 GetBlockAnchoredPosition(int col, int row)
        {
            float hw = _gridSize.x * _blockSize / 2f, hh = _gridSize.y * _blockSize / 2f;
            return new Vector2(col * _blockSize + _blockSize / 2f - hw, row * _blockSize + _blockSize / 2f - hh);
        }

        /// <summary>
        /// 设置方块的显示内容：有贴图时按网格切出该格的 UV 子区域（拉伸填满），否则用纯色。
        /// </summary>
        [NoGC]
        private void ApplyBlockVisual(BlockEntry entry, int col, int row)
        {
            if (_useBlockTexture && _blockTexture != null)
            {
                entry.Raw.texture = _blockTexture;
                entry.Raw.color = Color.white;
                entry.Raw.uvRect = GetBlockUvRect(col, row);
            }
            else
            {
                entry.Raw.texture = Texture2D.whiteTexture;
                entry.Raw.color = _blockColor;
                entry.Raw.uvRect = new Rect(0f, 0f, 1f, 1f);
            }
        }

        [NoGC]
        private Rect GetBlockUvRect(int col, int row)
        {
            float u = (float)col / _gridSize.x;
            float v = (float)row / _gridSize.y;
            float w = 1f / _gridSize.x;
            float h = 1f / _gridSize.y;
            return new Rect(u, v, w, h);
        }

        [HasGC]
        private List<List<Vector2Int>> GetOrder(bool isEnter)
        {
            EnsureGrid();
            if (_singleBlockRotation) return _singleBlockOrder;
            var cache = isEnter ? _enterCache : _exitCache;
            var pattern = isEnter ? _enterPattern : _exitPattern;

            // 退出倒放：菱形/螺旋的「内外」与「倒放」都归结为是否反转基础序列；
            // 其余排布模式的退出方向沿用「对角反向」惯例。
            bool isReversed = !isEnter && !_exitForward;
            var direction = isEnter || pattern == EUIBlockOrderPattern.Spiral
                ? _enterDirection
                : ExitDirection;

            // 螺旋「从中心到外」或「退出倒放」= 反转基础螺旋序列（每组仅 1 块，反转外层组即可）。
            bool reverseOrder = pattern == EUIBlockOrderPattern.Spiral && (_spiralCenterOut ^ isReversed);

            if (cache.Order != null && cache.Pattern == pattern && cache.Direction == direction && cache.Reverse == reverseOrder)
                return cache.Order;

            var orderConfig = new EUIBlockOrderConfig
            {
                Direction = direction,
                BlocksPerGroup = 3,
                DiamondMode = (_diamondOutward ^ isReversed) ? EUIDiamondMode.Outward : EUIDiamondMode.Inward,
                SpiralMode = _spiralClockwise ? EUISpiralMode.Clockwise : EUISpiralMode.CounterClockwise,
                SpiralCorner = direction,
                LinesHorizontal = _linesHorizontal,
                TeethHorizontal = _teethHorizontal,
            };

            var order = EUIBlockOrderCalculator.Calculate(_gridSize.x, _gridSize.y, pattern, orderConfig);

            if (reverseOrder)
                order.Reverse();

            cache.Order = order;
            cache.Pattern = pattern;
            cache.Direction = direction;
            cache.Reverse = reverseOrder;
            return cache.Order;
        }

        [HasGC]
        private void EnsurePoolSize(int required)
        {
            // 清理失效引用：脚本重编译、进出播放模式等场景可能让池里的子物体被销毁，
            // 但非序列化的 _pool 仍残留旧引用（尤其是关闭「Enter Play Mode Options/Reload Domain」时）。
            for (int i = _pool.Count - 1; i >= 0; i--)
            {
                if (_pool[i].Rect == null || _pool[i].Raw == null)
                    _pool.RemoveAt(i);
            }

            while (_pool.Count < required)
            {
                var go = new GameObject("Block", typeof(RectTransform), typeof(RawImage));
                go.hideFlags = HideFlags.DontSave; // 方块是运行时临时物体，不序列化进场景，避免重编译/存场景残留
                go.transform.SetParent(transform, worldPositionStays: false);
                var rect = go.GetComponent<RectTransform>();
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
                var raw = go.GetComponent<RawImage>();
                raw.raycastTarget = false;
                go.SetActive(false);
                _pool.Add(new BlockEntry { Rect = rect, Raw = raw });
            }
        }

        [NoGC]
        private void KillAllTweens()
        {
            _animationVersion++;
            DOTween.Kill(transform);
            // 方块 tween 的目标是子物体上的 RectTransform / Image，需逐个清理，否则 DOTween.Kill(transform) 杀不到。
            for (int i = 0; i < _pool.Count; i++)
            {
                var entry = _pool[i];
                DOTween.Kill(entry.Rect);
                DOTween.Kill(entry.Raw);
            }
        }

#if UNITY_EDITOR
        [PropertyOrder(90)]
        [BoxGroup("$GROUP/预览", ShowLabel = false)]
        [Title("编辑器预览", "无需进入播放模式。点击「初始化方块池」后再点击预览按钮即可实时预览。")]
        [Button("初始化方块池", ButtonSizes.Medium)]
        [GUIColor(0.5f, 0.8f, 0.5f)]
        private void EditorInitialize()
        {
            CleanupOrphanBlocks();

            if (_containerRect == null)
            {
                _containerRect = GetComponent<RectTransform>();
                if (_containerRect == null)
                    _containerRect = gameObject.AddComponent<RectTransform>();
                _containerRect.anchorMin = Vector2.zero;
                _containerRect.anchorMax = Vector2.one;
                _containerRect.offsetMin = Vector2.zero;
                _containerRect.offsetMax = Vector2.zero;
            }

            EnsureGrid();
            EmberDebug.LogInit(TAG, $"初始化完成：{_gridSize.x}×{_gridSize.y} 网格（方块按需创建）");
        }

        /// <summary>
        /// 销毁挂在本节点下、但不在对象池中的孤儿「Block」子物体。
        /// 用于清理旧版本或脚本重编译前遗留的方块，避免层级残留。
        /// </summary>
        private void CleanupOrphanBlocks()
        {
            // 收集池中仍然有效的方块实例
            var pooled = new HashSet<GameObject>();
            for (int i = 0; i < _pool.Count; i++)
            {
                var entry = _pool[i];
                if (entry.Rect != null)
                    pooled.Add(entry.Rect.gameObject);
            }

            int removed = 0;
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var child = transform.GetChild(i);
                if (child.name == "Block" && !pooled.Contains(child.gameObject))
                {
                    DestroyImmediate(child.gameObject);
                    removed++;
                }
            }

            if (removed > 0)
                EmberDebug.LogCleanup(TAG, $"清理孤儿方块 {removed} 个");
        }

        [PropertyOrder(91)]
        [BoxGroup("$GROUP/预览")]
        [HorizontalGroup("$GROUP/预览/行1")]
        [Button("▶ 预览进入", ButtonSizes.Large), GUIColor(0.3f, 0.7f, 0.3f)]
        private void EditorPreviewEnter()
        {
            DOTween.Init(true, true, LogBehaviour.Default);
            EditorInitialize();
            EditorPlayEnterPreview();
        }

        [PropertyOrder(92)]
        [BoxGroup("$GROUP/预览")]
        [HorizontalGroup("$GROUP/预览/行1")]
        [Button("▶ 预览退出", ButtonSizes.Large), GUIColor(0.7f, 0.5f, 0.2f)]
        private void EditorPreviewExit()
        {
            DOTween.Init(true, true, LogBehaviour.Default);
            EditorInitialize();
            EditorPlayExitPreview();
        }

        [PropertyOrder(93)]
        [BoxGroup("$GROUP/预览")]
        [Button("■ 停止", ButtonSizes.Medium), GUIColor(0.7f, 0.3f, 0.3f)]
        public void EditorPreviewStop()
        {
            KillAllTweens();
            DestroyPooledBlocks();
        }

        /// <summary>
        /// 销毁对象池里所有实例化出来的方块并清空池。编辑器「停止」时清理，
        /// 防止污染预制体（运行时播放会自行重新初始化池）。
        /// </summary>
        private void DestroyPooledBlocks()
        {
            for (int i = 0; i < _pool.Count; i++)
            {
                var entry = _pool[i];
                if (entry.Rect != null)
                    DestroyImmediate(entry.Rect.gameObject);
            }
            _pool.Clear();
            _activeCount = 0;
        }

        [BoxGroup("$GROUP/动画参数")]
        [Button("重置动画参数", ButtonSizes.Medium), GUIColor(0.9f, 0.7f, 0.4f)]
        private void ResetAnimationParameters()
        {
            ApplyDefaultAnimationParameters();
        }

        private void OnValidate()
        {
            _gridDirty = true;
            _enterCache.Clear();
            _exitCache.Clear();
        }

        private static readonly ValueDropdownList<EUIBlockPreset> PresetItems = new()
        {
            { "自定义", EUIBlockPreset.Custom },
            { "▸ 侧扫", EUIBlockPreset.SideWipe },
            { "◇ 菱形", EUIBlockPreset.Diamond },
            { "◎ 螺旋", EUIBlockPreset.Spiral },
            { "▦ 棋盘格交错", EUIBlockPreset.Checkerboard },
            { "◤ 对角擦除", EUIBlockPreset.CornerWipe },
            { "★ 随机飞入", EUIBlockPreset.Random },
            { "≡ 逐行扫描", EUIBlockPreset.Lines },
            { "⫶ 锯齿交错", EUIBlockPreset.Teeth },
            { "◈ 单块旋转缩放", EUIBlockPreset.SingleBlockRotation },
        };

        /// <summary>非「自定义」预设时锁定排布模式字段；方向/基准角、子参数与动画曲线仍可手动调整。</summary>
        private bool IsPresetLocked() => _preset != EUIBlockPreset.Custom;

        /// <summary>进入方向/基准角是否展示：侧扫、螺旋、对角擦除、逐行需要方向/基准角。</summary>
        private bool ShowDirection() => !_singleBlockRotation && (_enterPattern is EUIBlockOrderPattern.SideWipe
            or EUIBlockOrderPattern.Spiral
            or EUIBlockOrderPattern.CornerWipe
            or EUIBlockOrderPattern.Lines);

        /// <summary>菱形子参数是否展示。</summary>
        private bool ShowDiamondParams() => !_singleBlockRotation && _enterPattern == EUIBlockOrderPattern.Diamond;

        /// <summary>螺旋子参数是否展示。</summary>
        private bool ShowSpiralParams() => !_singleBlockRotation && _enterPattern == EUIBlockOrderPattern.Spiral;

        /// <summary>逐行扫描子参数是否展示。</summary>
        private bool ShowLinesParams() => !_singleBlockRotation && _enterPattern == EUIBlockOrderPattern.Lines;

        /// <summary>锯齿交错子参数是否展示。</summary>
        private bool ShowTeethParams() => !_singleBlockRotation && _enterPattern == EUIBlockOrderPattern.Teeth;

        /// <summary>
        /// 「退出顺放」开关的显隐条件：进入方向为 Random（无确定反向），
        /// 或退出排布模式本身不看方向时，隐藏该开关。
        /// </summary>
        private bool ShouldHideExitForward()
        {
            if (_singleBlockRotation) return true;
            if (_enterDirection == EUIBlockDirection.Random) return true;
            return _exitPattern == EUIBlockOrderPattern.Checkerboard
                || _exitPattern == EUIBlockOrderPattern.AllAtOnce
                || _exitPattern == EUIBlockOrderPattern.Random;
        }

        private ValueDropdownList<EUIBlockPreset> GetPresetItems() => PresetItems;

        private ValueDropdownList<EUIBlockCurvePreset> GetCurvePresetItems() => EUIBlockCurves.PresetItems;

        /// <summary>把所选曲线预设的 6 条曲线填充进 <see cref="_curveAnimation"/>；「自定义」不动现有曲线。</summary>
        private void ApplyCurvePreset()
        {
            if (_curvePreset == EUIBlockCurvePreset.Custom) return;
            _curveAnimation = EUIBlockCurves.Create(_curvePreset);
        }

        /// <summary>
        /// 应用当前预设的默认动画参数。螺旋等「每块一组」的排布会因错开间隔累加导致总时长过长，
        /// 因此这类预设用更小的默认错开间隔。
        /// </summary>
        private void ApplyDefaultAnimationParameters()
        {
            _transitionDuration = _singleBlockRotation ? 0.5f : 0.8f;
            if (_singleBlockRotation) _exitDuration = 0.4f;
            _staggerInterval = EUIBlockPresetDefaults.GetStagger(_preset);
        }

        private void ApplyPreset()
        {
            if (_preset == EUIBlockPreset.Custom) return;
            HideAllImmediate();
            _singleBlockRotation = _preset == EUIBlockPreset.SingleBlockRotation;
            _gridDirty = true;
            _enterCache.Clear();
            _exitCache.Clear();

            switch (_preset)
            {
                case EUIBlockPreset.SingleBlockRotation:
                    _singleEnterAngle = _singleExitAngle = 90f;
                    _singleEnterClockwise = true;
                    _singleExitClockwise = false;
                    _curvePreset = EUIBlockCurvePreset.Custom;
                    _curveAnimation = new EUIBlockCurves { Rotation = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f) };
                    break;
                case EUIBlockPreset.SideWipe:
                    _enterPattern = EUIBlockOrderPattern.SideWipe; _enterDirection = EUIBlockDirection.Top;
                    _exitPattern = EUIBlockOrderPattern.SideWipe;
                    break;
                case EUIBlockPreset.Diamond:
                    _enterPattern = EUIBlockOrderPattern.Diamond; _diamondOutward = true;
                    _exitPattern = EUIBlockOrderPattern.Diamond;
                    break;
                case EUIBlockPreset.Spiral:
                    _enterPattern = EUIBlockOrderPattern.Spiral; _enterDirection = EUIBlockDirection.TopLeft;
                    _spiralClockwise = true; _spiralCenterOut = false;
                    _exitPattern = EUIBlockOrderPattern.Spiral;
                    break;
                case EUIBlockPreset.Checkerboard:
                    _enterPattern = EUIBlockOrderPattern.Checkerboard;
                    _exitPattern = EUIBlockOrderPattern.Checkerboard;
                    break;
                case EUIBlockPreset.CornerWipe:
                    _enterPattern = EUIBlockOrderPattern.CornerWipe; _enterDirection = EUIBlockDirection.TopLeft;
                    _exitPattern = EUIBlockOrderPattern.CornerWipe;
                    break;
                case EUIBlockPreset.Random:
                    _enterPattern = EUIBlockOrderPattern.Random;
                    _exitPattern = EUIBlockOrderPattern.Random;
                    break;
                case EUIBlockPreset.Lines:
                    _enterPattern = EUIBlockOrderPattern.Lines; _enterDirection = EUIBlockDirection.TopLeft; _linesHorizontal = true;
                    _exitPattern = EUIBlockOrderPattern.Lines;
                    break;
                case EUIBlockPreset.Teeth:
                    _enterPattern = EUIBlockOrderPattern.Teeth; _teethHorizontal = true;
                    _exitPattern = EUIBlockOrderPattern.Teeth;
                    break;
            }

            ApplyDefaultAnimationParameters();
        }

        public float EditorPreviewDuration(bool enter, float duration) => ResolveDuration(enter, duration);

        public void EditorSampleTransition(bool enter, float elapsed, float duration)
        {
            var groups = GetOrder(enter);
            int count = 0;
            foreach (var group in groups) count += group.Count;
            if (count != _activeCount)
            {
                HideAllImmediate();
                EnsurePoolSize(count);
                _activeCount = count;
            }
            float stagger = groups.Count > 1 ? Mathf.Min(_staggerInterval, duration / groups.Count) : 0f;
            SampleBlocks(groups, enter, elapsed, duration, stagger, Mathf.Max(0f, duration - stagger * (groups.Count - 1)));
        }

        public void EditorPlayEnterPreview()
        {
            EditorInitialize();
            var groups = GetOrder(true);
            if (groups == null || groups.Count == 0) return;
            EditorPlayPreview(groups, true);
        }

        public void EditorPlayExitPreview()
        {
            EditorInitialize();
            var groups = GetOrder(false);
            if (groups == null || groups.Count == 0) return;
            EditorPlayPreview(groups, false);
        }

        [HasGC]
        private void EditorPlayPreview(List<List<Vector2Int>> groups, bool isEnter)
        {
            EnsureGrid();

            int totalNeeded = 0;
            foreach (var g in groups) totalNeeded += g.Count;
            EnsurePoolSize(totalNeeded);

            int groupCount = groups.Count;
            float duration = ResolveDuration(isEnter, -1f);
            float stagger = groupCount > 1 ? Mathf.Min(_staggerInterval, duration / groupCount) : 0f;
            float perBlockDuration = Mathf.Max(0f, duration - stagger * (groupCount - 1));

            HideAllImmediate();
            _activeCount = 0;

            for (int gi = 0; gi < groupCount; gi++)
            {
                var group = groups[gi];
                float groupDelay = gi * stagger;
                for (int bi = 0; bi < group.Count; bi++)
                {
                    var gridPos = group[bi];
                    var entry = _pool[_activeCount++];
                    entry.Raw.gameObject.SetActive(true);
                    ApplyBlockVisual(entry, gridPos.x, gridPos.y);
                    Vector2 targetPos = GetBlockAnchoredPosition(gridPos.x, gridPos.y);
                    entry.Rect.anchoredPosition = targetPos;
                    entry.Rect.sizeDelta = _singleBlockRotation ? GetSingleBlockCoverSize() : new Vector2(_blockSize, _blockSize);

                    if (isEnter)
                        AnimateBlockEnter(entry, targetPos, groupDelay, perBlockDuration, manualUpdate: true);
                    else
                        AnimateBlockExit(entry, targetPos, groupDelay, perBlockDuration, manualUpdate: true);
                }
            }
        }
#endif

        #endregion

        // --------------------------------------------------------

        #region 内部类型

        private sealed class OrderCache
        {
            public List<List<Vector2Int>> Order;
            public EUIBlockOrderPattern Pattern;
            public EUIBlockDirection Direction;
            public bool Reverse;

            [NoGC]
            public void Clear() { Order = null; Pattern = default; Direction = default; Reverse = false; }
        }

        [Serializable]
        private class BlockEntry
        {
            public RectTransform Rect;
            public RawImage Raw;
        }

        #endregion
    }
}

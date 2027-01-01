using System;
using System.Collections.Generic;
using Ember.Basic;
using UnityEngine;

namespace Ember.UI
{
    /// <summary>业务情况键。只在声明处从稳定 GUID 构造，显示名和行号不参与匹配。</summary>
    [Serializable]
    public struct TransitionSituation : IEquatable<TransitionSituation>
    {
        #region 编辑器面板参数
        [SerializeField] private string _value;
        #endregion

        // --------------------------------------------------------
        #region 内部参数
        public string Value => _value;
        public bool IsValid => Guid.TryParseExact(_value, "N", out var id) && id != Guid.Empty
                               && _value == id.ToString("N");
        public static readonly TransitionSituation Default = new("3a53e425fe284eecb654aaf4a5896ca0");
        public static readonly TransitionSituation GameEnter = new("3a53e425fe284eecb654aaf4a5896ca1");
        public static readonly TransitionSituation GameExit = new("3a53e425fe284eecb654aaf4a5896ca2");
        public static readonly TransitionSituation SceneChange = new("3a53e425fe284eecb654aaf4a5896ca3");
        public static readonly TransitionSituation RoomChange = new("3a53e425fe284eecb654aaf4a5896ca4");
        public static readonly TransitionSituation Respawn = new("3a53e425fe284eecb654aaf4a5896ca5");
        public static readonly TransitionSituation Teleport = new("3a53e425fe284eecb654aaf4a5896ca6");
        #endregion

        // --------------------------------------------------------
        #region 外部方法
        public TransitionSituation(string guid)
        {
            if (!Guid.TryParse(guid, out var id) || id == Guid.Empty)
                throw new ArgumentException("需要非空 GUID。", nameof(guid));
            _value = id.ToString("N");
        }

        [HasGC] public static TransitionSituation NewId() => new(Guid.NewGuid().ToString("N"));
        [NoGC] public bool Equals(TransitionSituation other) => _value == other._value;
        public override bool Equals(object obj) => obj is TransitionSituation other && Equals(other);
        public override int GetHashCode() => _value?.GetHashCode() ?? 0;
        public override string ToString() => _value ?? string.Empty;
        [NoGC] public static bool operator ==(TransitionSituation left, TransitionSituation right) => left.Equals(right);
        [NoGC] public static bool operator !=(TransitionSituation left, TransitionSituation right) => !left.Equals(right);
        #endregion
    }

    /// <summary>效果目录键。只在声明处从稳定 GUID 构造，显示名和行号不参与匹配。</summary>
    [Serializable]
    public struct TransitionEffectId : IEquatable<TransitionEffectId>
    {
        #region 编辑器面板参数
        [SerializeField] private string _value;
        #endregion

        // --------------------------------------------------------
        #region 内部参数
        public string Value => _value;
        public bool IsValid => Guid.TryParseExact(_value, "N", out var id) && id != Guid.Empty
                               && _value == id.ToString("N");
        #endregion

        // --------------------------------------------------------
        #region 外部方法
        public TransitionEffectId(string guid)
        {
            if (!Guid.TryParse(guid, out var id) || id == Guid.Empty)
                throw new ArgumentException("需要非空 GUID。", nameof(guid));
            _value = id.ToString("N");
        }

        [HasGC] public static TransitionEffectId NewId() => new(Guid.NewGuid().ToString("N"));
        [NoGC] public bool Equals(TransitionEffectId other) => _value == other._value;
        public override bool Equals(object obj) => obj is TransitionEffectId other && Equals(other);
        public override int GetHashCode() => _value?.GetHashCode() ?? 0;
        public override string ToString() => _value ?? string.Empty;
        [NoGC] public static bool operator ==(TransitionEffectId left, TransitionEffectId right) => left.Equals(right);
        [NoGC] public static bool operator !=(TransitionEffectId left, TransitionEffectId right) => !left.Equals(right);
        #endregion
    }

    [Serializable]
    public sealed class EUITransitionSituation
    {
        public TransitionSituation Id;
        public string Name;
    }

    [Serializable]
    public sealed class EUITransitionMapping
    {
        public TransitionSituation Situation;
        public TransitionEffectId EffectId;
    }

    /// <summary>视觉参数由效果组件持有，仅覆盖播放时长。负数继承，零表示瞬时。</summary>
    [Serializable]
    public sealed class EUITransitionDefinition
    {
        public TransitionEffectId Id;
        public string Name;
        public string PrefabPath;
        public string Slot;
        public float EnterDuration = -1f;
        public float ExitDuration = -1f;
        public bool ShowBackground;

        // 仅含值和不可变字符串。增加可变引用时须一并复制。
        internal EUITransitionDefinition Copy() => (EUITransitionDefinition)MemberwiseClone();
    }

    /// <summary>项目转场配置。编辑后调用 EUIManager.ApplyTransitionSettings 发布新版本。</summary>
    [CreateAssetMenu(menuName = "Ember/UI/Transition Settings")]
    public sealed class EUITransitionSettings : EmberBaseSO
    {
        #region 编辑器面板参数
        public List<EUITransitionSituation> Situations = new()
        {
            new() { Id = TransitionSituation.Default, Name = "默认" },
            new() { Id = TransitionSituation.GameEnter, Name = "进入游戏" },
            new() { Id = TransitionSituation.GameExit, Name = "离开游戏" },
            new() { Id = TransitionSituation.SceneChange, Name = "切换场景" },
            new() { Id = TransitionSituation.RoomChange, Name = "切房" },
            new() { Id = TransitionSituation.Respawn, Name = "重生" },
            new() { Id = TransitionSituation.Teleport, Name = "传送" },
        };
        public List<EUITransitionMapping> Mappings = new();
        public List<EUITransitionDefinition> Effects = new();
        #endregion

        // --------------------------------------------------------
        #region 外部方法
        /// <summary>
        /// 验证保持背景先于主效果绘制。预制体检查时传入挂点，并按末尾子节点计算。
        /// 实例化后和组件槽一样传入效果节点本身。
        /// </summary>
        [HasGC]
        public static void ValidateBackgroundOrder(Transform page, GameObject background,
            Transform effectOrMount, bool isPrefabMount)
        {
            CheckBackgroundHierarchy(page, background, effectOrMount, isPrefabMount);
            using var pool = UnityEngine.Pool.ListPool<Canvas>.Get(out var canvases);
            background.GetComponentsInChildren(true, canvases);
            foreach (var canvas in canvases)
                if (canvas.overrideSorting)
                    throw new InvalidOperationException("背景子树不能使用独立 Canvas 排序。");
            if (isPrefabMount) return;
            effectOrMount.GetComponentsInChildren(true, canvases);
            foreach (var canvas in canvases)
                if (canvas.overrideSorting)
                    throw new InvalidOperationException("主效果子树不能使用独立 Canvas 排序。");
        }

        internal static void CheckBackgroundHierarchy(Transform page, GameObject background,
            Transform effectOrMount, bool isPrefabMount)
        {
            if (!page || !background || !effectOrMount || background.transform == page ||
                !background.transform.IsChildOf(page) || !effectOrMount.IsChildOf(page))
                throw new InvalidOperationException("背景和效果均须位于宿主页面内。");
            var back = background.transform;
            if (effectOrMount.IsChildOf(back) || (!isPrefabMount && back.IsChildOf(effectOrMount)))
                throw new InvalidOperationException("背景和主效果必须属于独立子树，不能互相嵌套。");

            CheckSortingPath(back, page);
            CheckSortingPath(effectOrMount, page);
            // 资源将追加到挂点末尾，已在挂点内的背景先绘制。
            if (isPrefabMount && back.IsChildOf(effectOrMount)) return;
            // 找到最近公共父节点，比较两条路径的首个不同分支。
            var front = effectOrMount;
            while (!back.IsChildOf(front.parent)) front = front.parent;
            while (back.parent != front.parent) back = back.parent;
            if (back.GetSiblingIndex() >= front.GetSiblingIndex())
                throw new InvalidOperationException("背景必须排在主效果之前，以免遮挡主效果。");
        }

        private static void CheckSortingPath(Transform node, Transform page)
        {
            for (; node != page; node = node.parent)
                if (node.TryGetComponent<Canvas>(out var canvas) && canvas.overrideSorting)
                    throw new InvalidOperationException("背景或主效果路径不能使用独立 Canvas 排序。");
        }

        /// <summary>检查配置结构。资源和槽位另由编辑器与实际装载入口核验。</summary>
        [HasGC] public void ValidateSettings() => _ = new EUITransitionTable(this);

        /// <summary>供配置工具查看尚未发布的结果，返回独立副本。</summary>
        [HasGC] public EUITransitionDefinition Resolve(TransitionSituation situation)
            => new EUITransitionTable(this).Resolve(situation);
        #endregion
    }

    internal sealed class EUITransitionTable
    {
        #region 内部参数
        private readonly Dictionary<TransitionSituation, TransitionEffectId> _routes = new();
        private readonly Dictionary<TransitionEffectId, EUITransitionDefinition> _effects = new();
        #endregion

        // --------------------------------------------------------
        #region 外部方法
        internal EUITransitionTable(EUITransitionSettings settings)
        {
            if (!settings || settings.Situations == null || settings.Mappings == null || settings.Effects == null)
                throw new InvalidOperationException("缺少转场设置、情况、映射或效果目录。");

            var ids = new HashSet<TransitionSituation>();
            for (int i = 0; i < settings.Situations.Count; i++)
            {
                var row = settings.Situations[i];
                if (row == null || string.IsNullOrWhiteSpace(row.Name) || !row.Id.IsValid || !ids.Add(row.Id))
                    throw new InvalidOperationException($"情况第 {i + 1} 行名称为空、ID 无效或重复。");
            }
            for (int i = 0; i < settings.Effects.Count; i++)
            {
                var row = settings.Effects[i];
                if (row == null || string.IsNullOrWhiteSpace(row.Name) || !row.Id.IsValid || _effects.ContainsKey(row.Id))
                    throw new InvalidOperationException($"效果第 {i + 1} 行名称为空、ID 无效或重复。");
                if (string.IsNullOrWhiteSpace(row.PrefabPath) == string.IsNullOrWhiteSpace(row.Slot))
                    throw new InvalidOperationException($"效果第 {i + 1} 行 {row.Name} 需要且只能指定一个资源或宿主槽。");
                if (!float.IsFinite(row.EnterDuration) || !float.IsFinite(row.ExitDuration))
                    throw new InvalidOperationException($"效果第 {i + 1} 行 {row.Name} 时长必须为有限值。");
                _effects.Add(row.Id, row.Copy());
            }
            for (int i = 0; i < settings.Mappings.Count; i++)
            {
                var row = settings.Mappings[i];
                if (row == null || !ids.Contains(row.Situation) || !_effects.ContainsKey(row.EffectId)
                    || !_routes.TryAdd(row.Situation, row.EffectId))
                    throw new InvalidOperationException($"情况映射第 {i + 1} 行引用无效或情况重复。");
            }
            if (!_routes.ContainsKey(TransitionSituation.Default))
                throw new InvalidOperationException("必须配置默认情况 Default 的映射。");
        }

        internal EUITransitionDefinition Resolve(TransitionSituation situation)
        {
            if (!situation.IsValid) throw new ArgumentException("无效的转场情况。", nameof(situation));
            if (!_routes.TryGetValue(situation, out var id)) id = _routes[TransitionSituation.Default];
            return _effects[id].Copy();
        }
        #endregion
    }
}

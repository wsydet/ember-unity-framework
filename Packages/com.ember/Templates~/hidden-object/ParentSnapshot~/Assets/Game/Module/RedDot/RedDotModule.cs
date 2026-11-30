using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Ember.Basic;
using Ember.Core;
using Ember.RedDot;
using UniRx;

namespace Game.Module
{
    /// <summary>旧模板 API 兼容装配；默认关闭。新业务可直接组合包内 Host 与自己的来源。</summary>
    [EmberModule(ModulePhase.Gameplay, Enabled = false)]
    public class RedDotModule : EmberSingleton<RedDotModule>, IEmberModule
    {
        #region 内部参数

        private const string SOURCE_ID = "legacy/manual";
        private readonly EmberRedDotHost _host = new();
        private readonly Subject<EmberRedDotChange> _changes = new();
        private readonly Dictionary<string, EmberRedDotSample> _values = new(StringComparer.Ordinal);
        private readonly Dictionary<RedDotUIItemType, RedDotNode> _nodes = new();
        private readonly Dictionary<RedDotType, RedDotUIItemType> _endpoints = new();
        private int _generation;
        private bool _destroyed;
        public IEmberRedDotService RedDots => _host;
        public EmberRedDotActivationResult LastActivationResult { get; private set; }

        #endregion

        // --------------------------------------------------------

        #region 内部方法

        private string Key(RedDotType type) => ((int)type).ToString(CultureInfo.InvariantCulture);
        private EmberRedDotNodeId NodeId(RedDotUIItemType type) => new("legacy/node/" + ((int)type).ToString(CultureInfo.InvariantCulture));
        private int Clear()
        {
            int generation = ++_generation;
            var old = _nodes.Values.ToArray(); _nodes.Clear(); _endpoints.Clear(); _values.Clear();
            // End every old facade before any user callback can initialize a replacement generation.
            var notifications = old.Select(node => node.EndGeneration()).ToArray();
            _host.Deactivate();
            foreach (var notify in notifications) notify?.Invoke();
            return generation;
        }
        private void Write(RedDotType type, int value)
        {
            var key = Key(type); EmberRedDotSample sample = value switch
            {
                > 0 => EmberRedDotSample.Ready(EmberRedDotValue.Number(value)),
                0 => EmberRedDotSample.Ready(EmberRedDotValue.Empty),
                RedDotNode.ShowNormal => EmberRedDotSample.Ready(EmberRedDotValue.Point()),
                RedDotNode.ShowText => EmberRedDotSample.Ready(EmberRedDotValue.Text("New")),
                RedDotNode.ShowSpecial => EmberRedDotSample.Ready(EmberRedDotValue.Special("legacy-special")),
                _ => EmberRedDotSample.InvalidConfiguration("Legacy value must be nonnegative or -1/-2/-3.")
            };
            if (value < RedDotNode.ShowSpecial) EmberDebug.LogWarning("Game.RedDot", "InvalidValue: " + value);
            if ((_values.TryGetValue(key, out var old) ? old : EmberRedDotSample.Ready(EmberRedDotValue.Empty)).Equals(sample)) return;
            _values[key] = sample; _changes.OnNext(EmberRedDotChange.KeyChanged(key));
        }
        void IEmberModule.OnInit() { }
        void IEmberModule.OnDestroy() { Clear(); }
        void IEmberModule.ResetModuleData() { Clear(); }
        protected override void OnDestroy() { _destroyed = true; Clear(); _host.Dispose(); _changes.Dispose(); base.OnDestroy(); }

        #endregion

        // --------------------------------------------------------

        #region 外部方法

        public void Initialize(RedDotConfig config)
        { if (!TryInitialize(config)) EmberDebug.LogWarning("Game.RedDot", string.Join("\n", LastActivationResult.Diagnostics)); }
        public bool TryInitialize(RedDotConfig config)
        {
            if (_destroyed) return false;
            int generation = Clear(); if (generation != _generation) return false;
            var errors = new List<EmberRedDotDiagnostic>();
            var items = new Dictionary<RedDotUIItemType, RedDotUIItemData>();
            var parents = new Dictionary<RedDotUIItemType, RedDotUIItemType?>();
            var endpoints = new Dictionary<RedDotType, RedDotUIItemType>();
            if (config == null || config.items == null || config.datas == null) errors.Add(new("InvalidConfiguration", "Legacy config/items/datas is null."));
            else
            {
                foreach (var item in config.items)
                {
                    if (item == null) { errors.Add(new("NodeMissing", "Null legacy item.")); continue; }
                    if (!items.TryAdd(item.itemType, item)) errors.Add(new("DuplicateNode", "Duplicate legacy item.", nodeId: NodeId(item.itemType).Value));
                }
                var ids = new HashSet<RedDotType>();
                foreach (var data in config.datas)
                {
                    if (data == null || data.uis == null || data.uis.Count == 0) { errors.Add(new("NodeMissing", "Null or empty legacy chain.")); continue; }
                    if (!ids.Add(data.id)) errors.Add(new("DuplicateContribution", "Duplicate legacy function."));
                    var seen = new HashSet<RedDotUIItemType>();
                    for (int i = 0; i < data.uis.Count; ++i)
                    {
                        var item = data.uis[i]; RedDotUIItemType? parent = i == 0 ? null : data.uis[i - 1];
                        if (!items.ContainsKey(item)) errors.Add(new("NodeMissing", "Legacy chain references an undefined item.", nodeId: NodeId(item).Value));
                        if (!seen.Add(item)) errors.Add(new("Cycle", "Repeated legacy chain node.", nodeId: NodeId(item).Value));
                        if (parents.TryGetValue(item, out var previous) && previous != parent) errors.Add(new("ConflictingParent", "Legacy chains assign different parents.", nodeId: NodeId(item).Value));
                        else parents[item] = parent;
                    }
                    endpoints[data.id] = data.uis[data.uis.Count - 1];
                }
            }
            if (errors.Count != 0) { LastActivationResult = _host.InvalidateConfiguration(errors); return false; }
            var definition = new EmberRedDotDefinition(items.Keys.Select(item => new EmberRedDotNodeDefinition(NodeId(item),
                parents.TryGetValue(item, out var parent) && parent.HasValue ? NodeId(parent.Value) : null)),
                endpoints.Select(pair => new EmberRedDotContributionDefinition(new("legacy/contribution/" + Key(pair.Key)), NodeId(pair.Value), SOURCE_ID, Key(pair.Key))));
            var source = new EmberRedDotSource(SOURCE_ID, key => _values.TryGetValue(key, out var value) ? value : EmberRedDotSample.Ready(EmberRedDotValue.Empty), _changes);
            var activation = _host.Activate(definition, new[] { source });
            if (generation != _generation || _destroyed) return false;
            LastActivationResult = activation;
            if (!LastActivationResult.Succeeded) return false;
            foreach (var pair in endpoints) _endpoints.Add(pair.Key, pair.Value);
            foreach (var pair in items)
            {
                var local = endpoints.Where(p => p.Value == pair.Key).Select(p => p.Key).ToArray();
                var node = new RedDotNode(pair.Value, _host, NodeId(pair.Key), (type, value) =>
                {
                    if (generation != _generation) return;
                    if (!local.Contains(type)) { EmberDebug.LogWarning("Game.RedDot", "UnknownContribution: SetNum requires a local configured contribution."); return; }
                    Write(type, value);
                });
                _nodes.Add(pair.Key, node);
            }
            foreach (var pair in parents)
                if (pair.Value.HasValue) _nodes[pair.Key].AttachParent(_nodes[pair.Value.Value]);
            return true;
        }
        public void SetRedNode(RedDotType type, int num)
        { if (_endpoints.ContainsKey(type)) Write(type, num); else EmberDebug.LogWarning("Game.RedDot", "UnknownContribution: " + type); }
        /// <summary>兼容终点节点的显示投影；精确原始数量请读 GetNode(...).State.TotalCount。</summary>
        public int GetRedNodeNum(RedDotType type) => _endpoints.TryGetValue(type, out var item) ? _nodes[item].Num : 0;
        public RedDotNode GetNode(RedDotUIItemType itemType) => _nodes.TryGetValue(itemType, out var node) ? node : null;
        public EmberRedDotSample QueryContribution(RedDotType type) => !_endpoints.ContainsKey(type) ? EmberRedDotSample.InvalidConfiguration("UnknownContribution") :
            _values.TryGetValue(Key(type), out var value) ? value : EmberRedDotSample.Ready(EmberRedDotValue.Empty);

        #endregion
    }
}

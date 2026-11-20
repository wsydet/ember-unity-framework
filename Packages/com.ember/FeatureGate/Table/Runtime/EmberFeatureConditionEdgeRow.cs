using Ember.Table;
using Ember.Core.Fsm;

namespace Ember.FeatureGate.Table
{
    [EmberTable("ember_feature_edges")]
    public sealed class EmberFeatureConditionEdgeRow
    {
        [EmberTableKey] public string Id { get; }
        [EmberTableReference("ember_feature_nodes")] public string ParentNodeId { get; }
        [EmberTableReference("ember_feature_nodes")] public string ChildNodeId { get; }
        public int Order { get; }
        [EmberTableConstructor]
        public EmberFeatureConditionEdgeRow(string id, string parentNodeId, string childNodeId, int order)
        {
            Id = id;
            ParentNodeId = parentNodeId;
            ChildNodeId = childNodeId;
            Order = order;
        }
    }
}

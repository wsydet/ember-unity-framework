using Ember.Table;
using Ember.Core.Fsm;

namespace Ember.FeatureGate.Table
{
    [EmberTable("ember_features")]
    public sealed class EmberFeatureRow
    {
        [EmberTableKey] public string Id { get; }
        [EmberTableReference("ember_feature_nodes")] public string RootNodeId { get; }
        [EmberTableConstructor]
        public EmberFeatureRow(string id, string rootNodeId)
        {
            Id = id;
            RootNodeId = rootNodeId;
        }
    }
}

using Ember.Table;
using Ember.Core.Fsm;

namespace Ember.FeatureGate.Table
{
    [EmberTable("ember_feature_nodes")]
    public sealed class EmberFeatureConditionNodeRow
    {
        [EmberTableKey] public string Id { get; }
        public string Kind { get; }
        [EmberTableConstructor]
        public EmberFeatureConditionNodeRow(string id, string kind)
        {
            Id = id;
            Kind = kind;
        }
    }
}

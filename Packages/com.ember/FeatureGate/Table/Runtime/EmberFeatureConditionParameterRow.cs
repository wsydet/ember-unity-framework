using Ember.Table;
using Ember.Core.Fsm;

namespace Ember.FeatureGate.Table
{
    [EmberTable("ember_feature_parameters")]
    public sealed class EmberFeatureConditionParameterRow
    {
        [EmberTableKey] public string Id { get; }
        [EmberTableReference("ember_feature_nodes")] public string NodeId { get; }
        public string Name { get; }
        public EmberConditionValueKind Type { get; }
        public float Number { get; }
        public bool Boolean { get; }
        public string Text { get; }
        public int Choice { get; }
        [EmberTableConstructor]
        public EmberFeatureConditionParameterRow(string id, string nodeId, string name, EmberConditionValueKind type, float number, bool boolean, string text, int choice)
        {
            Id = id;
            NodeId = nodeId;
            Name = name;
            Type = type;
            Number = number;
            Boolean = boolean;
            Text = text;
            Choice = choice;
        }
    }
}

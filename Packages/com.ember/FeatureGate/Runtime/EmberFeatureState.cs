using System;
using System.Collections.Generic;
using System.Linq;
using Ember.Basic;
using Ember.Core.Fsm;

namespace Ember.FeatureGate
{
    public readonly struct EmberFeatureId : IEquatable<EmberFeatureId>
    {
        public string Value { get; }
        public bool IsValid => !string.IsNullOrWhiteSpace(Value);
        public EmberFeatureId(string value) { Value = value; }
        public bool Equals(EmberFeatureId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);
        public override bool Equals(object obj) => obj is EmberFeatureId other && Equals(other);
        public override int GetHashCode() => Value == null ? 0 : StringComparer.Ordinal.GetHashCode(Value);
        public override string ToString() => Value ?? "";
    }

    public enum EmberFeatureStatus { Open, Locked, NotReady, InvalidConfiguration, Unavailable }

    public sealed class EmberFeatureDiagnostic : IEquatable<EmberFeatureDiagnostic>
    {
        public string Code { get; }
        public string Stage { get; }
        public string FeatureId { get; }
        public string Table { get; }
        public string Row { get; }
        public string NodeId { get; }
        public string Message { get; }
        public EmberConditionDependency? Dependency { get; }
        public EmberFeatureDiagnostic(string code, string message, string stage = "Runtime", string featureId = null,
            string nodeId = null, EmberConditionDependency? dependency = null, string table = null, string row = null)
        { Code = code; Message = message; Stage = stage; FeatureId = featureId; NodeId = nodeId; Dependency = dependency; Table = table; Row = row; }
        public bool Equals(EmberFeatureDiagnostic other) => other != null && Code == other.Code && Stage == other.Stage
            && FeatureId == other.FeatureId && Table == other.Table && Row == other.Row && NodeId == other.NodeId
            && Message == other.Message && Nullable.Equals(Dependency, other.Dependency);
        public override bool Equals(object obj) => Equals(obj as EmberFeatureDiagnostic);
        public override int GetHashCode() => Code?.GetHashCode() ?? 0;
        public override string ToString() => $"{Code} [{FeatureId}/{Table}/{Row}/{NodeId}] {Message}";
    }

    /// <summary>叶子的当前状态；进度与原因参与去重，不能只比较开放布尔值。</summary>
    public sealed class EmberConditionLeafState : IEquatable<EmberConditionLeafState>
    {
        public EmberFeatureStatus Status { get; }
        public bool Satisfied => Status == EmberFeatureStatus.Open;
        public string Reason { get; }
        public string Fact { get; }
        public double? Current { get; }
        public double? Required { get; }
        public EmberConditionLeafState(bool satisfied, string reason = null, string fact = null, double? current = null, double? required = null)
            : this(satisfied ? EmberFeatureStatus.Open : EmberFeatureStatus.Locked, reason, fact, current, required) { }
        public EmberConditionLeafState(EmberFeatureStatus status, string reason, string fact = null, double? current = null, double? required = null)
        { Status = status; Reason = reason; Fact = fact; Current = current; Required = required; }
        [HasGC]
        public static EmberConditionLeafState FromDiagnostic(EmberFeatureDiagnostic diagnostic) => new(
            diagnostic.Code == "DataNotReady" ? EmberFeatureStatus.NotReady :
            diagnostic.Code is "ProviderMissing" or "ProviderTypeMismatch" ? EmberFeatureStatus.InvalidConfiguration : EmberFeatureStatus.Unavailable,
            diagnostic.Code, diagnostic.Message);
        public bool Equals(EmberConditionLeafState other) => other != null && Status == other.Status && Reason == other.Reason
            && Fact == other.Fact && Current == other.Current && Required == other.Required;
        public override bool Equals(object obj) => Equals(obj as EmberConditionLeafState);
        public override int GetHashCode() => (int)Status;
    }

    public sealed class EmberFeatureLeafResult
    {
        public string NodeId { get; }
        public EmberConditionLeafState State { get; }
        public EmberFeatureLeafResult(string nodeId, EmberConditionLeafState state) { NodeId = nodeId; State = state; }
    }

    public sealed class EmberFeatureState : IEquatable<EmberFeatureState>
    {
        public EmberFeatureId FeatureId { get; }
        public EmberFeatureStatus Status { get; }
        public bool IsOpen => Status == EmberFeatureStatus.Open;
        public IReadOnlyList<EmberFeatureLeafResult> Leaves { get; }
        public IReadOnlyList<EmberFeatureDiagnostic> Diagnostics { get; }
        public IReadOnlyList<EmberConditionTrace> Trace { get; }
        public EmberFeatureState(EmberFeatureId id, EmberFeatureStatus status, IEnumerable<EmberFeatureLeafResult> leaves = null,
            IEnumerable<EmberFeatureDiagnostic> diagnostics = null, IEnumerable<EmberConditionTrace> trace = null)
        {
            FeatureId = id; Status = status;
            Leaves = Array.AsReadOnly(leaves?.ToArray() ?? Array.Empty<EmberFeatureLeafResult>());
            Diagnostics = Array.AsReadOnly(diagnostics?.ToArray() ?? Array.Empty<EmberFeatureDiagnostic>());
            Trace = Array.AsReadOnly(trace?.ToArray() ?? Array.Empty<EmberConditionTrace>());
        }
        [HasGC]
        public static EmberFeatureState Closed(EmberFeatureId id, EmberFeatureStatus status, string code, string message) =>
            new(id, status, diagnostics: new[] { new EmberFeatureDiagnostic(code, message, featureId: id.Value) });
        public bool Equals(EmberFeatureState other) => other != null && FeatureId.Equals(other.FeatureId) && Status == other.Status
            && Diagnostics.SequenceEqual(other.Diagnostics) && Leaves.Count == other.Leaves.Count
            && Leaves.Select((l, i) => l.NodeId == other.Leaves[i].NodeId && l.State.Equals(other.Leaves[i].State)).All(v => v);
        public override bool Equals(object obj) => Equals(obj as EmberFeatureState);
        public override int GetHashCode() => FeatureId.GetHashCode() ^ (int)Status;
    }

    public sealed class EmberFeatureDefinition
    {
        public EmberFeatureId Id { get; }
        public EmberConditionExpression Expression { get; }
        public EmberFeatureDefinition(EmberFeatureId id, EmberConditionExpression expression) { Id = id; Expression = expression; }
    }

    public sealed class EmberFeatureActivationResult
    {
        public bool Succeeded => Diagnostics.Count == 0;
        public IReadOnlyList<EmberFeatureDiagnostic> Diagnostics { get; }
        public EmberFeatureActivationResult(IEnumerable<EmberFeatureDiagnostic> diagnostics)
        { Diagnostics = Array.AsReadOnly(diagnostics.ToArray()); }
    }
}

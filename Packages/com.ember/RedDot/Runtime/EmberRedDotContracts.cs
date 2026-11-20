using System;
using System.Collections.Generic;
using System.Linq;
using Ember.Basic;

namespace Ember.RedDot
{
    public readonly struct EmberRedDotNodeId : IEquatable<EmberRedDotNodeId>
    {
        public string Value { get; }
        public bool IsValid => !string.IsNullOrWhiteSpace(Value);
        public EmberRedDotNodeId(string value)
        { if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("A stable node ID is required.", nameof(value)); Value = value; }
        public bool Equals(EmberRedDotNodeId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);
        public override bool Equals(object obj) => obj is EmberRedDotNodeId other && Equals(other);
        public override int GetHashCode() => Value == null ? 0 : StringComparer.Ordinal.GetHashCode(Value);
        public override string ToString() => Value ?? "";
    }

    public readonly struct EmberRedDotContributionId : IEquatable<EmberRedDotContributionId>
    {
        public string Value { get; }
        public bool IsValid => !string.IsNullOrWhiteSpace(Value);
        public EmberRedDotContributionId(string value)
        { if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("A stable contribution ID is required.", nameof(value)); Value = value; }
        public bool Equals(EmberRedDotContributionId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);
        public override bool Equals(object obj) => obj is EmberRedDotContributionId other && Equals(other);
        public override int GetHashCode() => Value == null ? 0 : StringComparer.Ordinal.GetHashCode(Value);
        public override string ToString() => Value ?? "";
    }

    public enum EmberRedDotStatus { Ready, NotReady, Unavailable, InvalidConfiguration }
    public enum EmberRedDotChangeKind { KeyChanged, SourceInvalidated, ReadinessChanged }
    public enum EmberRedDotPresentationKind { None, Dot, Number, Text, Special }

    public sealed class EmberRedDotDiagnostic : IEquatable<EmberRedDotDiagnostic>
    {
        public string Code { get; }
        public string Message { get; }
        public string NodeId { get; }
        public string ContributionId { get; }
        public string SourceId { get; }
        public string Key { get; }
        public string Stage { get; }
        public EmberRedDotDiagnostic(string code, string message, string nodeId = null, string contributionId = null,
            string sourceId = null, string key = null, string stage = "Runtime")
        { Code = code; Message = message; NodeId = nodeId; ContributionId = contributionId; SourceId = sourceId; Key = key; Stage = stage; }
        public bool Equals(EmberRedDotDiagnostic other) => other != null && Code == other.Code && Message == other.Message &&
            NodeId == other.NodeId && ContributionId == other.ContributionId && SourceId == other.SourceId && Key == other.Key && Stage == other.Stage;
        public override bool Equals(object obj) => Equals(obj as EmberRedDotDiagnostic);
        public override int GetHashCode() => Code?.GetHashCode() ?? 0;
        public override string ToString() => $"{Code} [{NodeId}/{ContributionId}/{SourceId}/{Key}]: {Message}";
    }

    public sealed class EmberRedDotMarker : IEquatable<EmberRedDotMarker>
    {
        public string Token { get; }
        public int Priority { get; }
        public EmberRedDotMarker(string token, int priority = 0)
        { if (string.IsNullOrWhiteSpace(token)) throw new ArgumentException("A marker token is required.", nameof(token)); Token = token; Priority = priority; }
        public bool Equals(EmberRedDotMarker other) => other != null && Token == other.Token && Priority == other.Priority;
        public override bool Equals(object obj) => Equals(obj as EmberRedDotMarker);
        public override int GetHashCode() => Token.GetHashCode() ^ Priority;
    }

    /// <summary>原始事实：数量与形态独立。显示截断永远不写回此值。</summary>
    public sealed class EmberRedDotValue : IEquatable<EmberRedDotValue>
    {
        public long Count { get; }
        public bool Dot { get; }
        public EmberRedDotMarker TextMarker { get; }
        public EmberRedDotMarker SpecialMarker { get; }
        public static EmberRedDotValue Empty { get; } = new();
        public EmberRedDotValue(long count = 0, bool dot = false, EmberRedDotMarker textMarker = null, EmberRedDotMarker specialMarker = null)
        { if (count < 0) throw new ArgumentOutOfRangeException(nameof(count)); Count = count; Dot = dot; TextMarker = textMarker; SpecialMarker = specialMarker; }
        [HasGC] public static EmberRedDotValue Number(long count) => new(count);
        [HasGC] public static EmberRedDotValue Point() => new(dot: true);
        [HasGC] public static EmberRedDotValue Text(string token, int priority = 0) => new(textMarker: new EmberRedDotMarker(token, priority));
        [HasGC] public static EmberRedDotValue Special(string token, int priority = 0) => new(specialMarker: new EmberRedDotMarker(token, priority));
        public bool Equals(EmberRedDotValue other) => other != null && Count == other.Count && Dot == other.Dot && Equals(TextMarker, other.TextMarker) && Equals(SpecialMarker, other.SpecialMarker);
        public override bool Equals(object obj) => Equals(obj as EmberRedDotValue);
        public override int GetHashCode() => Count.GetHashCode() ^ Dot.GetHashCode();
    }

    public sealed class EmberRedDotSample : IEquatable<EmberRedDotSample>
    {
        public EmberRedDotStatus Status { get; }
        public EmberRedDotValue Value { get; }
        public IReadOnlyList<EmberRedDotDiagnostic> Diagnostics { get; }
        public EmberRedDotSample(EmberRedDotStatus status, EmberRedDotValue value = null, IEnumerable<EmberRedDotDiagnostic> diagnostics = null)
        { Status = status; Value = value; Diagnostics = Array.AsReadOnly(diagnostics?.ToArray() ?? Array.Empty<EmberRedDotDiagnostic>()); }
        [HasGC] public static EmberRedDotSample Ready(EmberRedDotValue value) => new(EmberRedDotStatus.Ready, value ?? throw new ArgumentNullException(nameof(value)));
        [HasGC] public static EmberRedDotSample NotReady(string message = "Source data is not ready.") => new(EmberRedDotStatus.NotReady, diagnostics: new[] { new EmberRedDotDiagnostic("DataNotReady", message) });
        [HasGC] public static EmberRedDotSample Unavailable(string code = "SourceFault", string message = "Source unavailable.") => new(EmberRedDotStatus.Unavailable, diagnostics: new[] { new EmberRedDotDiagnostic(code, message) });
        [HasGC] public static EmberRedDotSample InvalidConfiguration(string message) => new(EmberRedDotStatus.InvalidConfiguration, diagnostics: new[] { new EmberRedDotDiagnostic("InvalidValue", message) });
        public bool Equals(EmberRedDotSample other) => other != null && Status == other.Status && Equals(Value, other.Value) && Diagnostics.SequenceEqual(other.Diagnostics);
        public override bool Equals(object obj) => Equals(obj as EmberRedDotSample);
        public override int GetHashCode() => (int)Status;
    }

    public readonly struct EmberRedDotChange
    {
        public EmberRedDotChangeKind Kind { get; }
        public string Key { get; }
        public EmberRedDotChange(EmberRedDotChangeKind kind, string key = null) { Kind = kind; Key = key; }
        [NoGC] public static EmberRedDotChange KeyChanged(string key) => new(EmberRedDotChangeKind.KeyChanged, key);
        public static EmberRedDotChange SourceInvalidated => new(EmberRedDotChangeKind.SourceInvalidated);
        public static EmberRedDotChange ReadinessChanged => new(EmberRedDotChangeKind.ReadinessChanged);
    }

    public interface IEmberRedDotSource
    {
        string SourceId { get; }
        bool IsStatic { get; }
        EmberRedDotSample Read(string key);
        IObservable<EmberRedDotChange> Changes { get; }
    }

    public interface IEmberRedDotService
    {
        EmberRedDotState Query(EmberRedDotNodeId node);
        IObservable<EmberRedDotState> Observe(EmberRedDotNodeId node);
    }

    public sealed class EmberRedDotNodeDefinition
    {
        public EmberRedDotNodeId Id { get; }
        public EmberRedDotNodeId? ParentId { get; }
        public IEmberRedDotAggregationPolicy AggregationPolicy { get; }
        public EmberRedDotNodeDefinition(EmberRedDotNodeId id, EmberRedDotNodeId? parentId = null, IEmberRedDotAggregationPolicy aggregationPolicy = null)
        { Id = id; ParentId = parentId; AggregationPolicy = aggregationPolicy ?? EmberRedDotDefaultAggregationPolicy.Instance; }
    }

    public sealed class EmberRedDotContributionDefinition
    {
        public EmberRedDotContributionId Id { get; }
        public EmberRedDotNodeId NodeId { get; }
        public string SourceId { get; }
        public string SourceKey { get; }
        public EmberRedDotContributionDefinition(EmberRedDotContributionId id, EmberRedDotNodeId nodeId, string sourceId, string sourceKey)
        { Id = id; NodeId = nodeId; SourceId = sourceId; SourceKey = sourceKey; }
    }

    public sealed class EmberRedDotDefinition
    {
        public IReadOnlyList<EmberRedDotNodeDefinition> Nodes { get; }
        public IReadOnlyList<EmberRedDotContributionDefinition> Contributions { get; }
        public EmberRedDotDefinition(IEnumerable<EmberRedDotNodeDefinition> nodes, IEnumerable<EmberRedDotContributionDefinition> contributions)
        { Nodes = Array.AsReadOnly(nodes?.ToArray() ?? Array.Empty<EmberRedDotNodeDefinition>()); Contributions = Array.AsReadOnly(contributions?.ToArray() ?? Array.Empty<EmberRedDotContributionDefinition>()); }
    }

    public sealed class EmberRedDotContribution
    {
        public EmberRedDotContributionDefinition Definition { get; }
        public EmberRedDotValue Value { get; }
        public EmberRedDotContribution(EmberRedDotContributionDefinition definition, EmberRedDotValue value) { Definition = definition; Value = value; }
    }

    public sealed class EmberRedDotAggregationContext
    {
        public long TotalCount { get; }
        public IReadOnlyList<EmberRedDotContribution> Contributions { get; }
        public EmberRedDotAggregationContext(long totalCount, IEnumerable<EmberRedDotContribution> contributions)
        { TotalCount = totalCount; Contributions = Array.AsReadOnly(contributions.ToArray()); }
    }

    public sealed class EmberRedDotSignal : IEquatable<EmberRedDotSignal>
    {
        public long Count { get; }
        public bool Dot { get; }
        public EmberRedDotMarker TextMarker { get; }
        public EmberRedDotMarker SpecialMarker { get; }
        public EmberRedDotSignal(long count = 0, bool dot = false, EmberRedDotMarker textMarker = null, EmberRedDotMarker specialMarker = null)
        { if (count < 0) throw new ArgumentOutOfRangeException(nameof(count)); Count = count; Dot = dot; TextMarker = textMarker; SpecialMarker = specialMarker; }
        public bool Equals(EmberRedDotSignal other) => other != null && Count == other.Count && Dot == other.Dot && Equals(TextMarker, other.TextMarker) && Equals(SpecialMarker, other.SpecialMarker);
        public override bool Equals(object obj) => Equals(obj as EmberRedDotSignal);
        public override int GetHashCode() => Count.GetHashCode();
    }

    public interface IEmberRedDotAggregationPolicy { EmberRedDotSignal Aggregate(EmberRedDotAggregationContext context); }
    public interface IEmberRedDotPresentationPolicy { EmberRedDotPresentation Present(EmberRedDotState state, EmberRedDotDisplayOptions options); }

    public sealed class EmberRedDotState : IEquatable<EmberRedDotState>
    {
        public EmberRedDotNodeId NodeId { get; }
        public EmberRedDotStatus Status { get; }
        public long? TotalCount { get; }
        public EmberRedDotSignal Signal { get; }
        public IReadOnlyList<EmberRedDotContribution> Contributions { get; }
        public IReadOnlyList<EmberRedDotDiagnostic> Diagnostics { get; }
        public EmberRedDotState(EmberRedDotNodeId nodeId, EmberRedDotStatus status, long? totalCount = null, EmberRedDotSignal signal = null,
            IEnumerable<EmberRedDotContribution> contributions = null, IEnumerable<EmberRedDotDiagnostic> diagnostics = null)
        {
            NodeId = nodeId; Status = status; TotalCount = totalCount; Signal = signal;
            Contributions = Array.AsReadOnly(contributions?.ToArray() ?? Array.Empty<EmberRedDotContribution>());
            Diagnostics = Array.AsReadOnly(diagnostics?.ToArray() ?? Array.Empty<EmberRedDotDiagnostic>());
        }
        [HasGC] public static EmberRedDotState Closed(EmberRedDotNodeId id, EmberRedDotStatus status, string code, string message) =>
            new(id, status, diagnostics: new[] { new EmberRedDotDiagnostic(code, message, nodeId: id.Value) });
        public bool Equals(EmberRedDotState other) => other != null && NodeId.Equals(other.NodeId) && Status == other.Status &&
            TotalCount == other.TotalCount && Equals(Signal, other.Signal) && Diagnostics.SequenceEqual(other.Diagnostics) &&
            Contributions.Count == other.Contributions.Count && Contributions.Select((c, i) => c.Definition.Id.Equals(other.Contributions[i].Definition.Id) && c.Value.Equals(other.Contributions[i].Value)).All(v => v);
        public override bool Equals(object obj) => Equals(obj as EmberRedDotState);
        public override int GetHashCode() => NodeId.GetHashCode() ^ (int)Status;
    }

    public sealed class EmberRedDotActivationResult
    {
        public bool Succeeded => Diagnostics.Count == 0;
        public IReadOnlyList<EmberRedDotDiagnostic> Diagnostics { get; }
        public EmberRedDotActivationResult(IEnumerable<EmberRedDotDiagnostic> diagnostics)
        { Diagnostics = Array.AsReadOnly(diagnostics.ToArray()); }
    }

    public sealed class EmberRedDotDisplayOptions
    {
        public bool Dot { get; }
        public bool Number { get; }
        public bool Text { get; }
        public bool Special { get; }
        public long NumberLimit { get; }
        public static EmberRedDotDisplayOptions Default { get; } = new();
        public EmberRedDotDisplayOptions(bool dot = true, bool number = true, bool text = true, bool special = true, long numberLimit = 99)
        { if (numberLimit <= 0) throw new ArgumentOutOfRangeException(nameof(numberLimit)); Dot = dot; Number = number; Text = text; Special = special; NumberLimit = numberLimit; }
    }

    public sealed class EmberRedDotPresentation
    {
        public EmberRedDotPresentationKind Kind { get; }
        public long Number { get; }
        public bool OverLimit { get; }
        public string Token { get; }
        public static EmberRedDotPresentation None { get; } = new(EmberRedDotPresentationKind.None);
        public EmberRedDotPresentation(EmberRedDotPresentationKind kind, long number = 0, bool overLimit = false, string token = null)
        { Kind = kind; Number = number; OverLimit = overLimit; Token = token; }
    }

    public sealed class EmberRedDotDefaultAggregationPolicy : IEmberRedDotAggregationPolicy
    {
        public static EmberRedDotDefaultAggregationPolicy Instance { get; } = new();
        private EmberRedDotMarker Pick(EmberRedDotAggregationContext context, Func<EmberRedDotValue, EmberRedDotMarker> select) =>
            context.Contributions.Where(c => select(c.Value) != null).OrderByDescending(c => select(c.Value).Priority)
                .ThenBy(c => c.Definition.Id.Value, StringComparer.Ordinal).ThenBy(c => select(c.Value).Token, StringComparer.Ordinal).Select(c => select(c.Value)).FirstOrDefault();
        public EmberRedDotSignal Aggregate(EmberRedDotAggregationContext context) => new(context.TotalCount,
            context.Contributions.Any(c => c.Value.Dot), Pick(context, v => v.TextMarker), Pick(context, v => v.SpecialMarker));
    }

    public sealed class EmberRedDotDefaultPresentationPolicy : IEmberRedDotPresentationPolicy
    {
        public static EmberRedDotDefaultPresentationPolicy Instance { get; } = new();
        public EmberRedDotPresentation Present(EmberRedDotState state, EmberRedDotDisplayOptions options)
        {
            options ??= EmberRedDotDisplayOptions.Default;
            if (state == null || state.Status != EmberRedDotStatus.Ready || state.Signal == null) return EmberRedDotPresentation.None;
            var signal = state.Signal;
            if (options.Special && signal.SpecialMarker != null) return new(EmberRedDotPresentationKind.Special, token: signal.SpecialMarker.Token);
            if (options.Number && signal.Count > 0) return new(EmberRedDotPresentationKind.Number, Math.Min(signal.Count, options.NumberLimit), signal.Count > options.NumberLimit);
            if (options.Dot && (signal.Dot || signal.Count > 0)) return new(EmberRedDotPresentationKind.Dot);
            if (options.Text && signal.TextMarker != null) return new(EmberRedDotPresentationKind.Text, token: signal.TextMarker.Token);
            if (options.Dot && (signal.TextMarker != null || signal.SpecialMarker != null)) return new(EmberRedDotPresentationKind.Dot);
            return EmberRedDotPresentation.None;
        }
    }
}

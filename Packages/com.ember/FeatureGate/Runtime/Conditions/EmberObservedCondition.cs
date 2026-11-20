using System;
using System.Collections.Generic;
using System.Linq;
using Ember.Basic;
using Ember.Core.Fsm;

namespace Ember.FeatureGate
{
    public sealed class EmberObservedLeafPlan
    {
        public IReadOnlyList<EmberConditionDependency> Dependencies { get; }
        internal Func<EmberFeatureEvaluationContext, EmberConditionLeafState> Evaluate { get; }
        public EmberObservedLeafPlan(IEnumerable<EmberConditionDependency> dependencies,
            Func<EmberFeatureEvaluationContext, EmberConditionLeafState> evaluate)
        {
            var keys = dependencies?.Distinct().ToArray() ?? throw new ArgumentNullException(nameof(dependencies));
            if (keys.Any(k => !k.IsValid)) throw new ArgumentException("Invalid dependency.");
            Dependencies = Array.AsReadOnly(keys); Evaluate = evaluate ?? throw new ArgumentNullException(nameof(evaluate));
        }
    }

    public sealed class EmberObservedConditionDefinition
    {
        public string Kind { get; }
        public string Label { get; }
        public IReadOnlyList<EmberConditionParameterSpec> Parameters { get; }
        internal Func<IReadOnlyList<EmberConditionParameter>, EmberObservedLeafPlan> Compile { get; }
        public EmberObservedConditionDefinition(string kind, string label, EmberConditionParameterSpec[] parameters,
            Func<IReadOnlyList<EmberConditionParameter>, EmberObservedLeafPlan> compile)
        {
            Kind = kind; Label = label; Parameters = Array.AsReadOnly((EmberConditionParameterSpec[])parameters.Clone());
            Compile = compile ?? throw new ArgumentNullException(nameof(compile));
        }
    }

    public sealed class EmberFeatureEvaluationContext
    {
        private readonly IReadOnlyDictionary<string, IEmberConditionSource> _sources;
        internal readonly Dictionary<EmberObservedLeafPlan, EmberConditionLeafState> Samples = new();
        internal EmberFeatureEvaluationContext(IReadOnlyDictionary<string, IEmberConditionSource> sources) { _sources = sources; }
        public bool TryGet<TRead>(string sourceId, out TRead readModel, out EmberFeatureDiagnostic diagnostic) where TRead : class
        {
            readModel = null;
            if (!_sources.TryGetValue(sourceId, out var source))
                diagnostic = new("ProviderMissing", "Source is not registered: " + sourceId);
            else if (source.ReadModel is not TRead typed)
                diagnostic = new("ProviderTypeMismatch", "Read interface mismatch: " + sourceId + "/" + typeof(TRead).FullName);
            else if (!source.IsReady) diagnostic = new("DataNotReady", "Source is not ready: " + sourceId);
            else { readModel = typed; diagnostic = null; return true; }
            return false;
        }
    }

    /// <summary>复用 FSM 编译/组合与 trace；独立预采样所有叶子，不受布尔短路影响。</summary>
    public sealed class EmberObservedConditionPlan
    {
        private readonly EmberConditionPlan<EmberFeatureEvaluationContext> _pure;
        private readonly (string node, EmberObservedLeafPlan plan)[] _leaves;
        public IReadOnlyList<EmberConditionDependency> Dependencies { get; }
        private EmberObservedConditionPlan(EmberConditionPlan<EmberFeatureEvaluationContext> pure,
            (string, EmberObservedLeafPlan)[] leaves)
        { _pure = pure; _leaves = leaves; Dependencies = Array.AsReadOnly(leaves.SelectMany(l => l.Item2.Dependencies).Distinct().ToArray()); }

        [HasGC]
        public static EmberObservedConditionPlan Compile(EmberConditionExpression expression, IEnumerable<EmberObservedConditionDefinition> definitions)
        {
            var compiled = new List<EmberObservedLeafPlan>();
            var catalog = new EmberConditionCatalog<EmberFeatureEvaluationContext>(definitions.Select(d =>
                new EmberConditionLeaf<EmberFeatureEvaluationContext>(d.Kind, d.Label, d.Parameters.ToArray(), args =>
                {
                    var leaf = d.Compile(args) ?? throw new ArgumentException("Leaf compiler returned null.");
                    compiled.Add(leaf);
                    return (ctx, trace) => new EmberConditionSample(ctx.Samples[leaf].Satisfied, ctx.Samples[leaf].Fact);
                }, args => d.Label)).ToArray());
            var pure = catalog.Compile(expression);
            var map = expression.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
            var ids = new List<string>();
            void Visit(string id)
            {
                var n = map[id];
                if (n.Kind is not ("true" or "and" or "or" or "not")) ids.Add(id);
                foreach (var c in n.Children) Visit(c);
            }
            Visit(expression.Root);
            return new EmberObservedConditionPlan(pure, ids.Select((id, i) => (id, compiled[i])).ToArray());
        }

        internal EmberFeatureState Evaluate(EmberFeatureId id, IReadOnlyDictionary<string, IEmberConditionSource> sources,
            IReadOnlyDictionary<string, string> faults)
        {
            var context = new EmberFeatureEvaluationContext(sources);
            var results = new List<EmberFeatureLeafResult>(); var diagnostics = new List<EmberFeatureDiagnostic>();
            var status = EmberFeatureStatus.Open;
            foreach (var item in _leaves)
            {
                EmberConditionLeafState sample = null;
                foreach (var dependency in item.plan.Dependencies)
                {
                    string code = null, message = null; EmberFeatureStatus failure = EmberFeatureStatus.Open;
                    try
                    {
                        if (!sources.TryGetValue(dependency.SourceId, out var source))
                        { code = "ProviderMissing"; failure = EmberFeatureStatus.InvalidConfiguration; message = "Missing source."; }
                        else if (faults.TryGetValue(dependency.SourceId, out code))
                        { failure = EmberFeatureStatus.Unavailable; message = "Source stream terminated; Activate again to recover."; }
                        else if (!source.IsReady)
                        { code = "DataNotReady"; failure = EmberFeatureStatus.NotReady; message = "Source is not ready."; }
                    }
                    catch (Exception ex) { code = "ProviderFault"; failure = EmberFeatureStatus.Unavailable; message = ex.ToString(); }
                    if (code != null)
                    {
                        diagnostics.Add(new(code, message, featureId: id.Value, nodeId: item.node, dependency: dependency));
                        if (sample == null || Rank(failure) > Rank(sample.Status)) sample = new(failure, code, message);
                    }
                }
                if (sample == null)
                {
                    try { sample = item.plan.Evaluate(context) ?? throw new InvalidOperationException("Null leaf state."); }
                    catch (Exception ex)
                    {
                        sample = new(EmberFeatureStatus.Unavailable, "ProviderFault", ex.Message);
                        diagnostics.Add(new("ProviderFault", ex.ToString(), featureId: id.Value, nodeId: item.node));
                    }
                    if (Rank(sample.Status) > 0)
                        diagnostics.Add(new(sample.Reason ?? "LeafUnavailable", sample.Fact, featureId: id.Value, nodeId: item.node));
                }
                if (Rank(sample.Status) > Rank(status)) status = sample.Status;
                context.Samples[item.plan] = sample; results.Add(new(item.node, sample));
            }
            var trace = new List<EmberConditionTrace>();
            bool open = _pure.Evaluate(context, trace);
            if (Rank(status) == 0) status = open ? EmberFeatureStatus.Open : EmberFeatureStatus.Locked;
            return new(id, status, results, diagnostics, trace);
        }

        private static int Rank(EmberFeatureStatus status) => status switch
        { EmberFeatureStatus.InvalidConfiguration => 3, EmberFeatureStatus.Unavailable => 2, EmberFeatureStatus.NotReady => 1, _ => 0 };
    }
}

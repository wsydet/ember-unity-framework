using System;
using System.Collections.Generic;
using System.Linq;
using Ember.Basic;
using Ember.Core.Fsm;
using Ember.Table;

namespace Ember.FeatureGate.Table
{
    /// <summary>Table V1 四张标量表转换为原生条件表达式；不自行加载任何资源。</summary>
    public static class EmberFeatureTableAdapter
    {
        public const string FEATURES = "ember_features";
        public const string NODES = "ember_feature_nodes";
        public const string EDGES = "ember_feature_edges";
        public const string PARAMETERS = "ember_feature_parameters";

        [HasGC]
        public static bool TryBuild(EmberTableDatabase database, IEnumerable<EmberObservedConditionDefinition> conditions,
            out IReadOnlyList<EmberFeatureDefinition> features, out IReadOnlyList<EmberFeatureDiagnostic> diagnostics)
        {
            if (database == null || !database.TryGetTable<EmberFeatureRow>(FEATURES, out var rows)
                || !database.TryGetTable<EmberFeatureConditionNodeRow>(NODES, out var nodes)
                || !database.TryGetTable<EmberFeatureConditionEdgeRow>(EDGES, out var edges)
                || !database.TryGetTable<EmberFeatureConditionParameterRow>(PARAMETERS, out var parameters))
            {
                features = Array.Empty<EmberFeatureDefinition>();
                diagnostics = new[] { new EmberFeatureDiagnostic("FeatureTablesMissing", "All four feature tables with the expected row types are required.", "Table") };
                return false;
            }
            return TryBuild(rows, nodes, edges, parameters, conditions, out features, out diagnostics);
        }

        [HasGC]
        public static bool TryBuild(IEnumerable<EmberFeatureRow> rows, IEnumerable<EmberFeatureConditionNodeRow> nodes,
            IEnumerable<EmberFeatureConditionEdgeRow> edges, IEnumerable<EmberFeatureConditionParameterRow> parameters,
            IEnumerable<EmberObservedConditionDefinition> conditions,
            out IReadOnlyList<EmberFeatureDefinition> features, out IReadOnlyList<EmberFeatureDiagnostic> diagnostics)
        {
            var errors = new List<EmberFeatureDiagnostic>(); var output = new List<EmberFeatureDefinition>();
            void Error(string code, string message, string table = null, string row = null, string node = null, string feature = null) =>
                errors.Add(new(code, message, "Table", feature, node, table: table, row: row));
            try
            {
                var nodeMap = new Dictionary<string, EmberFeatureConditionNodeRow>(StringComparer.Ordinal);
                foreach (var node in nodes)
                    if (node == null || string.IsNullOrWhiteSpace(node.Id) || !nodeMap.TryAdd(node.Id, node)) Error("DuplicateOrEmptyNode", "Node ID missing or repeated.", NODES, node?.Id);
                var edgeRows = edges.ToArray(); var parameterRows = parameters.ToArray();
                var edgeIds = new HashSet<string>(StringComparer.Ordinal); var parameterIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (var edge in edgeRows)
                {
                    if (edge == null) { Error("NullEdge", "Null edge.", EDGES); continue; }
                    if (string.IsNullOrWhiteSpace(edge.Id) || !edgeIds.Add(edge.Id)) Error("DuplicateOrEmptyEdge", "Edge ID missing or repeated.", EDGES, edge.Id);
                    if (!nodeMap.ContainsKey(edge.ParentNodeId ?? "") || !nodeMap.ContainsKey(edge.ChildNodeId ?? "")) Error("NodeReferenceMissing", "Edge references missing node.", EDGES, edge.Id);
                    if (edge.Order < 0) Error("InvalidEdgeOrder", "Order must be nonnegative.", EDGES, edge.Id);
                }
                foreach (var group in edgeRows.Where(e => e != null).GroupBy(e => (e.ParentNodeId, e.Order)))
                    if (group.Count() > 1) Error("DuplicateEdgeOrder", "Each parent requires unique Order.", EDGES, group.First().Id, group.Key.ParentNodeId);
                foreach (var p in parameterRows)
                {
                    if (p == null) { Error("NullParameter", "Null parameter.", PARAMETERS); continue; }
                    if (string.IsNullOrWhiteSpace(p.Id) || !parameterIds.Add(p.Id)) Error("DuplicateOrEmptyParameter", "Parameter ID missing or repeated.", PARAMETERS, p.Id);
                    if (!nodeMap.ContainsKey(p.NodeId ?? "")) Error("NodeReferenceMissing", "Parameter references missing node.", PARAMETERS, p.Id, p.NodeId);
                    if (!Enum.IsDefined(typeof(EmberConditionValueKind), p.Type)) Error("InvalidParameterType", "Undefined parameter type.", PARAMETERS, p.Id, p.NodeId);
                }
                foreach (var group in parameterRows.Where(p => p != null).GroupBy(p => (p.NodeId, p.Name)))
                    if (group.Count() > 1) Error("DuplicateParameterName", "Parameter Name must be unique within a node.", PARAMETERS, group.First().Id, group.Key.NodeId);
                var used = new HashSet<string>(StringComparer.Ordinal); var featureIds = new HashSet<string>(StringComparer.Ordinal);
                var leafDefinitions = conditions.ToArray();
                // Reuse the original compiler for leaf semantics while retaining exact table/node locations.
                foreach (var node in nodeMap.Values.Where(n => n.Kind is not ("true" or "and" or "or" or "not")))
                {
                    var args = parameterRows.Where(p => p != null && p.NodeId == node.Id)
                        .Select(p => new EmberConditionParameter(p.Name, p.Type, p.Number, p.Boolean, p.Text, p.Choice)).ToArray();
                    try { EmberObservedConditionPlan.Compile(new(node.Id, new EmberConditionNode(node.Id, node.Kind, args)), leafDefinitions); }
                    catch (Exception ex) { Error("InvalidConditionNode", ex.Message, NODES, node.Id, node.Id); }
                }
                foreach (var row in rows)
                {
                    if (row == null || string.IsNullOrWhiteSpace(row.Id) || !featureIds.Add(row.Id))
                    { Error("DuplicateOrEmptyFeature", "Feature ID missing or repeated.", FEATURES, row?.Id); continue; }
                    var reachable = new List<EmberConditionNode>(); var visited = new HashSet<string>(StringComparer.Ordinal);
                    void Visit(string id, int depth)
                    {
                        if (depth > 32 || visited.Count >= 256) throw new ArgumentException("Condition tree exceeds 32 levels / 256 nodes.");
                        if (!nodeMap.TryGetValue(id ?? "", out var n)) throw new ArgumentException("Missing node: " + id);
                        if (!visited.Add(id)) throw new ArgumentException("Cycle or repeated reference: " + id);
                        used.Add(id);
                        var childIds = edgeRows.Where(e => e != null && e.ParentNodeId == id).OrderBy(e => e.Order).Select(e => e.ChildNodeId).ToArray();
                        var args = parameterRows.Where(p => p != null && p.NodeId == id)
                            .Select(p => new EmberConditionParameter(p.Name, p.Type, p.Number, p.Boolean, p.Text, p.Choice)).ToArray();
                        reachable.Add(new(id, n.Kind, args, childIds));
                        foreach (string child in childIds) Visit(child, depth + 1);
                    }
                    try
                    {
                        Visit(row.RootNodeId, 1);
                        var expression = new EmberConditionExpression(row.RootNodeId, reachable.ToArray());
                        EmberObservedConditionPlan.Compile(expression, leafDefinitions);
                        output.Add(new(new EmberFeatureId(row.Id), expression));
                    }
                    catch (Exception ex) { Error("InvalidFeatureExpression", ex.Message, FEATURES, row.Id, row.RootNodeId, row.Id); }
                }
                foreach (string orphan in nodeMap.Keys.Where(k => !used.Contains(k))) Error("OrphanNode", "Node is unreachable from every feature root.", NODES, orphan, orphan);
            }
            catch (Exception ex) { Error("InvalidFeatureTables", ex.Message); }
            diagnostics = errors.AsReadOnly();
            features = errors.Count == 0 ? output.AsReadOnly() : Array.Empty<EmberFeatureDefinition>();
            return errors.Count == 0;
        }
    }
}

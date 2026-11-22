using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Ember.UPMManager.Editor
{
    /// <summary>只用反射核对实际公开 API；同版本号的旧包不能冒充具备能力。</summary>
    public static class EmberAISkillCapabilities
    {
        private static Type Resolve(string name) => AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(name)).FirstOrDefault(t => t != null);
        private static string Name(Type type)
        {
            if (type.IsByRef) return Name(type.GetElementType()) + "&";
            if (type.IsGenericType) return type.GetGenericTypeDefinition().FullName + "[" + string.Join(",", type.GetGenericArguments().Select(Name)) + "]";
            return type.FullName;
        }
        private static bool Method(Type type, string name, string result, params string[] parameters) => type != null && type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static)
            .Any(m => m.Name == name && Name(m.ReturnType) == result && m.GetParameters().Select(p => Name(p.ParameterType)).SequenceEqual(parameters));

        public static bool Supports(string capability) => Check(capability).Count == 0;
        public static IReadOnlyList<string> Check(string capability) => Check(capability, Resolve);

        internal static IReadOnlyList<string> Check(string capability, Func<string, Type> resolve)
        {
            var missing = new List<string>();
            void Require(bool condition, string api) { if (!condition) missing.Add(api); }
            if (capability == "template-maintenance-v1")
            {
                var service = resolve("Ember.Core.Editor.EmberProjectOperationService");
                Require(service?.GetProperty("ProtocolVersion", BindingFlags.Public | BindingFlags.Static)?.GetValue(null) is int protocol && protocol == 1, "OperationService.ProtocolVersion=1");
                Require(Method(service, "GetCapabilities", "System.String"), "OperationService.GetCapabilities");
                foreach (string method in new[] { "Preview", "Apply", "GetOperation" })
                    Require(Method(service, method, "System.String", "System.String"), "OperationService." + method);
                var setup = resolve("Ember.Core.Editor.EmberProjectSetup");
                Require(Method(setup, "SaveTemplate", "System.Int32", "System.String", "System.String", "System.String"), "Setup.SaveTemplate");
                Require(Method(setup, "BumpTemplateVersion", "System.Void", "System.String", "System.Int32"), "Setup.BumpTemplateVersion");
                Require(Method(setup, "ComputeParentSyncPreviewPlan", "Ember.Core.Editor.TemplateSyncPlan", "System.String"), "Setup.ComputeParentSyncPreviewPlan");
                Require(Method(setup, "ApplyParentSync", "Ember.Core.Editor.TemplateInfo", "Ember.Core.Editor.TemplateSyncPlan",
                    "System.Collections.Generic.IReadOnlyDictionary`2[System.String,Ember.Core.Editor.TemplateConflictChoice]", "System.Nullable`1[System.Int32]"), "Setup.ApplyParentSync");
                Require(Method(setup, "PreviewCurrentTemplateSkills", "Ember.UPMManager.Editor.EmberAISkillInstaller+TemplatePreview"), "Setup.PreviewCurrentTemplateSkills");
                Require(Method(setup, "SyncCurrentTemplateSkills", "System.Void", "Ember.UPMManager.Editor.EmberAISkillInstaller+TemplatePreview", "System.Boolean"), "Setup.SyncCurrentTemplateSkills");
                return missing.AsReadOnly();
            }
            bool eui = Method(resolve("Ember.UIExtension.Editor.EUIBindingCodeGenUtility"), "TryRegenerateCode", "System.Boolean", "Ember.UIExtension.EUIBinding", "System.String&");
            if (capability == "eui-regenerate-v1") { Require(eui, "EUIBindingCodeGenUtility.TryRegenerateCode"); return missing.AsReadOnly(); }
            if (capability != "ui-feature-bind-v1") { missing.Add("Unknown capability: " + capability); return missing.AsReadOnly(); }
            Require(eui, "EUIBindingCodeGenUtility.TryRegenerateCode");
            const string fg = "Ember.FeatureGate.";
            var gate = resolve(fg + "EmberFeatureGate"); var apiType = resolve(fg + "IEmberFeatureGate");
            Require(Method(apiType, "Query", fg + "EmberFeatureState", fg + "EmberFeatureId"), "IEmberFeatureGate.Query");
            Require(Method(apiType, "Observe", "System.IObservable`1[" + fg + "EmberFeatureState]", fg + "EmberFeatureId"), "IEmberFeatureGate.Observe");
            Require(Method(gate, "Activate", fg + "EmberFeatureActivationResult", "System.Collections.Generic.IEnumerable`1[" + fg + "EmberFeatureDefinition]",
                "System.Collections.Generic.IEnumerable`1[" + fg + "EmberObservedConditionDefinition]", fg + "EmberConditionSourceRegistry"), "EmberFeatureGate.Activate");
            foreach (string method in new[] { "Deactivate", "Dispose" }) Require(Method(gate, method, "System.Void"), "EmberFeatureGate." + method);
            var registry = resolve(fg + "EmberConditionSourceRegistry");
            Require(Method(registry, "Register", "System.Void", fg + "IEmberConditionSource"), "SourceRegistry.Register");
            var source = resolve(fg + "EmberConditionSource`1");
            Require(source != null && source.GetConstructors().Any(c => c.GetParameters().Length == 5
                && c.GetParameters()[0].ParameterType == typeof(string) && c.GetParameters()[1].ParameterType.IsGenericParameter
                && Name(c.GetParameters()[2].ParameterType) == "System.Func`1[System.Boolean]"
                && Name(c.GetParameters()[3].ParameterType) == "System.IObservable`1[" + fg + "EmberConditionChange]"
                && c.GetParameters()[4].ParameterType == typeof(bool)), "EmberConditionSource<TRead> constructor");
            var definition = resolve(fg + "EmberObservedConditionDefinition");
            Require(definition != null && definition.GetConstructors().Any(c => c.GetParameters().Select(p => Name(p.ParameterType)).SequenceEqual(new[] {
                "System.String", "System.String", "Ember.Core.Fsm.EmberConditionParameterSpec[]",
                "System.Func`2[System.Collections.Generic.IReadOnlyList`1[Ember.Core.Fsm.EmberConditionParameter]," + fg + "EmberObservedLeafPlan]" })), "ObservedConditionDefinition constructor");
            var module = resolve(fg + "Integration.EmberFeatureGateModuleBase`1");
            Require(module != null && module.IsAbstract && module.GetProperty("Features")?.PropertyType == apiType
                && module.GetMethod("ActivateFeatures", BindingFlags.NonPublic | BindingFlags.Instance)?.IsAbstract == true, "FeatureGateModuleBase<T>");
            Require(Method(resolve(fg + "Table.EmberFeatureTableAdapter"), "TryBuild", "System.Boolean", "Ember.Table.EmberTableDatabase",
                "System.Collections.Generic.IEnumerable`1[" + fg + "EmberObservedConditionDefinition]",
                "System.Collections.Generic.IReadOnlyList`1[" + fg + "EmberFeatureDefinition]&",
                "System.Collections.Generic.IReadOnlyList`1[" + fg + "EmberFeatureDiagnostic]&"), "FeatureTableAdapter.TryBuild");
            Require(Method(resolve(fg + "Table.Editor.EmberFeatureGateTableValidator"), "Validate", "System.Boolean", "Ember.Table.EmberTableDatabase",
                "System.Collections.Generic.IEnumerable`1[" + fg + "EmberObservedConditionDefinition]",
                "System.Collections.Generic.IReadOnlyList`1[" + fg + "EmberFeatureDiagnostic]&"), "FeatureGateTableValidator.Validate");
            Require(Method(resolve(fg + "Editor.EmberFeatureGateSetup"), "InspectProject", fg + "Editor.EmberFeatureGateProjectReport"), "FeatureGateSetup.InspectProject");
            var scope = resolve(fg + "UI.EUIFeatureBindingScope");
            Require(Method(scope, "Bind", "System.IDisposable", "System.String", fg + "EmberFeatureId", fg + "UI.EUIFeatureTarget",
                fg + "UI.EUIFeaturePresentation", "System.Action`1[" + fg + "EmberFeatureState]", "System.Action"), "EUIFeatureBindingScope.Bind");
            Require(Method(scope, "SetService", "System.Void", fg + "IEmberFeatureGate"), "EUIFeatureBindingScope.SetService");
            foreach (string method in new[] { "Suspend", "Resume", "Refresh", "Dispose" }) Require(Method(scope, method, "System.Void"), "EUIFeatureBindingScope." + method);
            return missing.AsReadOnly();
        }
    }
}

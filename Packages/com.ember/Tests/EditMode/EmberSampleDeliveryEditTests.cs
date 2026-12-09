using System;
using System.IO;
using Ember.Resource;
using Ember.Resource.Editor;
using Ember.UIExtension;
using Ember.UIExtension.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Ember.UI.Tests
{
    public sealed class EmberSampleDeliveryEditTests
    {
        [Test]
        public void SampleSnapshotRoundTripResolvesExplicitGroupWithoutResourceFallback()
        {
            var go = new GameObject("DeliveryContractItem", typeof(RectTransform), typeof(EUIBinding));
            var implementation = ScriptableObject.CreateInstance<CSharpLogicImplementationData>();
            try
            {
                var binding = go.GetComponent<EUIBinding>();
                var snapshot = EUIBindingEditorUtility.GetBindingSnapshot(binding);
                snapshot.CodePathMode = EUIBinding.CodePathMode.Business;
                snapshot.ClassPath = "Module/UIFoundation/Item"; snapshot.ClassName = "DeliveryContractItem";
                snapshot.PrefabName = "DeliveryContractItem"; snapshot.Delivery = EmberArtDelivery.Sample;
                snapshot.DeliveryOwner = "base"; snapshot.DeliveryGroup = "Contract";
                EUIBindingEditorUtility.ApplyBindingSnapshot(binding, snapshot);
                Assert.That(implementation.TryResolvePrefabPath(binding, out var path, out var error), Is.True, error);
                Assert.That(path, Is.EqualTo(EmberArtRules.ResolveSampleRoot() + "/UIFoundation/Contract/Prefabs/DeliveryContractItem.prefab"));
                Assert.That(path, Does.Not.Contain("/Resources/"));
                var restored = EUIBindingEditorUtility.GetBindingSnapshot(binding);
                Assert.That(restored.Delivery, Is.EqualTo(EmberArtDelivery.Sample));
                Assert.That(restored.DeliveryOwner, Is.EqualTo("base")); Assert.That(restored.DeliveryGroup, Is.EqualTo("Contract"));
                restored.DeliveryGroup = ""; EUIBindingEditorUtility.ApplyBindingSnapshot(binding, restored);
                Assert.That(implementation.TryResolvePrefabPath(binding, out _, out _), Is.False);
            }
            finally { UnityEngine.Object.DestroyImmediate(go); UnityEngine.Object.DestroyImmediate(implementation); }
        }

        [Test]
        public void CreationPlanKeepsSampleOutputOutsideRuntimeWithoutWriting()
        {
            string name = "DeliveryContract" + Guid.NewGuid().ToString("N") + "Item";
            var request = new EUICreationRequest { PrefabName = name, ClassName = name, Role = EUIBindingRole.Item,
                ClassPath = "Module/UIFoundation", Delivery = EmberArtDelivery.Sample, DeliveryOwner = "base", DeliveryGroup = "Contract" };
            Assert.That(EUICreationService.TryBuildPlan(request, out var plan, out var result), Is.True, result.Error);
            Assert.That(plan.PrefabPath, Is.EqualTo(EmberArtRules.ResolveSampleRoot() + "/UIFoundation/Contract/Prefabs/" + name + ".prefab"));
            Assert.That(plan.Request.Delivery, Is.EqualTo(EmberArtDelivery.Sample));
            Assert.That(File.Exists(plan.PrefabPath), Is.False);
        }
    }
}

using System.Linq;
using Game.HiddenObject.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.HiddenObject.ExternalBake.Tests
{
    public sealed class ClickAuthoringTests
    {
        [Test] public void IsolatedBatchAndPreview()
        {
            var catalog=AssetDatabase.LoadAssetAtPath<HiddenObjectCatalog>("Assets/GameResource/Resources/Config/HiddenObject/Catalog.asset");
            var source=catalog.Items.First(i=>i.Id=="yellow-star");
            var valid=new HiddenObjectAssistSettings{width=2};
            var batch=HiddenObjectClickAuthoring.BuildBatch(new[]{
                (source,valid),(source,new HiddenObjectAssistSettings{width=float.NaN}),(source,default(HiddenObjectAssistSettings))});
            Assert.AreEqual(3,batch.Count);
            Assert.IsTrue(batch[0].Changed,batch[0].Diagnostic);
            Assert.AreEqual("assist",batch[1].Field);
            Assert.IsFalse(batch[1].Success);
            Assert.IsTrue(batch[2].Success&&!batch[2].Changed);
            Assert.IsFalse(source.HasAssist);
            var item=batch[0].Draft;
            Assert.AreSame(source.Sprite,item.Sprite);
            Assert.AreEqual(source.Weight,item.Weight);
            Assert.AreNotSame(source.Orientation,item.Orientation);
            CollectionAssert.AreEqual(source.Tags,item.Tags);
            var cells=HiddenObjectClickAuthoring.GetPreview(item,out var area);
            Assert.AreEqual(area.width*area.height,cells.Count);
            Assert.Contains(HiddenObjectClickAuthoring.Cell.Assist,cells.ToArray());
            Assert.Contains(HiddenObjectClickAuthoring.Cell.Visible,cells.ToArray());
            var repeat=HiddenObjectClickAuthoring.TryBuildDraft(item,valid);
            Assert.IsTrue(repeat.Success&&!repeat.Changed);
            Assert.AreEqual(item.AssistSeal,repeat.Draft.AssistSeal);
            Assert.IsFalse(HiddenObjectClickAuthoring.ClearDraft(item).Draft.HasAssist);
            Assert.IsTrue(item.HasAssist);
            Assert.IsTrue(HiddenObjectClickAuthoring.CommitDraft(batch[2].Draft,batch[0]));
            Assert.IsFalse(HiddenObjectClickAuthoring.CommitDraft(batch[2].Draft,batch[0]));
            Assert.IsFalse(source.HasAssist);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using Ember.Core.Fsm;

namespace Game.HiddenObject.Tests
{
    public sealed class HiddenObjectOptionATests
    {
        [Test] public void ResumableShapeAndDistance_MatchSynchronousOrderPairsCutoffsAndCancellation()
        {
            var contours=new[]{new[]{new Vector2(-2,-2),new Vector2(2,-2),new Vector2(2,0),new Vector2(0,0),new Vector2(0,2),new Vector2(-2,2)},new[]{new Vector2(3,0),new Vector2(4,0),new Vector2(4,1),new Vector2(3,1)}};
            var item=new HiddenObjectItem("concave","concave",null,new string[0],contours[0]);var hit=new HiddenObjectHitShape(2,2,Vector2.zero,Vector2.one,new byte[]{255,255,255,255},false,contours[0],new[]{0,1,2},Vector2.zero,1);
            item.SetGeometry(contours.Select(c=>new HiddenObjectContour(c)).ToArray(),hit,"fixture",0,10);
            long paid=0;Action<long> visit=n=>paid+=n;var work=new HiddenObjectShape.BuildWorkspace(visit);var cursor=new HiddenObjectShape.DistanceCursor(visit);
            foreach(float angle in new[]{0f,17f,90f})
            {
                var original=HiddenObjectGeometry.Transform(item,Vector2.zero,angle,.8f);var sync=new HiddenObjectShape(original);HiddenObjectShape resumed=null;Rect box=default;long before=paid;
                foreach(var step in HiddenObjectShape.CreateSteps(item,angle,.8f,work,visit,(shape,b)=>{resumed=shape;box=b;})){}
                Assert.LessOrEqual(paid-before,HiddenObjectShape.BuildSourceUpper(original.Sum(p=>p.Length)));Assert.AreEqual(HiddenObjectGeometry.Bounds(original),box);Assert.IsFalse(resumed.HullCreated);
                foreach(var point in new[]{Vector2.zero,new Vector2(1,0),new Vector2(4,0),new Vector2(12,3)})foreach(float cutoff in new[]{.1f,1f,12f})foreach(int quantum in new[]{1,3,32})foreach(long budget in new[]{17L,100000L})
                {
                    long pairs=17,actual=17;float expected=sync.Distance(sync,point,Vector2.zero,cutoff,ref pairs,budget),value;
                    using(var q=cursor.Begin(resumed,resumed,point,Vector2.zero,cutoff,17,budget,visit,n=>actual=n)){while(!q.Advance(quantum)){}value=q.Result;}
                    Assert.AreEqual(expected,value);Assert.AreEqual(pairs,actual);
                }
                Assert.AreEqual(sync.Separation(sync,new Vector2(.2f,0),Vector2.zero,.1f),resumed.Separation(resumed,new Vector2(.2f,0),Vector2.zero,.1f));Assert.IsTrue(resumed.HullCreated);
                using(var q=cursor.Begin(resumed,resumed,new Vector2(12,0),Vector2.zero,1,0,100000,visit,n=>{})){q.Advance(1);Assert.Throws<InvalidOperationException>(()=>cursor.Begin(resumed,resumed,Vector2.zero,Vector2.zero,1,0,1,visit,n=>{}));}
                long next=0;using(var q=cursor.Begin(resumed,resumed,Vector2.zero,Vector2.zero,1,0,100000,visit,n=>next=n)){while(!q.Advance(1)){}Assert.AreEqual(0,q.Result);}
            }
            var cancelled=HiddenObjectShape.CreateSteps(item,0,1,work,visit,(shape,box)=>Assert.Fail("Partial shape published")).GetEnumerator();Assert.IsTrue(cancelled.MoveNext());cancelled.Dispose();
            HiddenObjectShape fresh=null;foreach(var step in HiddenObjectShape.CreateSteps(item,0,1,work,visit,(shape,box)=>fresh=shape)){}Assert.IsNotNull(fresh);Assert.Greater(paid,0);
        }
        [Test] public void FrozenPropertyAndPresentation_MatchCanonicalLabelsAndRejectSourceMutation()
        {
            var source=UnityEditor.AssetDatabase.LoadAssetAtPath<HiddenObjectCatalog>("Assets/GameResource/Resources/Config/HiddenObject/Catalog.asset");var level=UnityEditor.AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>("Assets/GameResource/Resources/Config/HiddenObject/c01-l02.asset");var owned=UnityEngine.Object.Instantiate(source);
            try
            {
                var ledger=new HiddenObjectLayoutLedger("property-fixture",32000000,1000);var old=new HiddenObjectPropertySnapshot(owned);HiddenObjectPropertySnapshot captured=null;
                foreach(var step in HiddenObjectPropertySnapshot.CaptureSteps(owned,ledger,v=>captured=v)){}
                var a=new StringBuilder();var b=new StringBuilder();old.AppendCanonical(a);captured.AppendCanonical(b);Assert.AreEqual(a.ToString(),b.ToString());
                foreach(var pair in owned.GetPropertyLabels())Assert.AreEqual(pair.Value,captured.Labels[pair.Key]);
                var conditions=HiddenObjectPlan.Conditions(owned);
                foreach(var task in level.Tasks)
                {
                    var compiled=conditions.Compile(task.Condition);var expected=new HiddenObjectTaskPresentationPlan(task,owned,compiled);HiddenObjectTaskPresentationPlan actual=null;
                    foreach(var step in HiddenObjectTaskPresentationPlan.CaptureSteps(task,captured,compiled,ledger,v=>actual=v)){}
                    Assert.AreEqual(expected.PlayerRule,actual.PlayerRule);Assert.AreEqual(expected.Details,actual.Details);Assert.AreEqual(expected.Icon,actual.Icon);Assert.AreEqual(expected.IsSpecifiedItem,actual.IsSpecifiedItem);Assert.AreEqual(expected.Properties.Select(p=>p.Id),actual.Properties.Select(p=>p.Id));
                    a.Clear();b.Clear();expected.AppendCanonical(a);actual.AppendCanonical(b);Assert.AreEqual(a.ToString(),b.ToString());Assert.IsTrue(actual.ResourcesValid());
                }
                long spent=ledger.Used;var field=typeof(HiddenObjectTagDefinition).GetField("_description",BindingFlags.NonPublic|BindingFlags.Instance);field.SetValue(owned.TagDefinitions[0],"owned source changed");
                Assert.AreEqual("PropertySourceChanged",Assert.Throws<HiddenObjectDiagnostic>(()=>{foreach(var step in captured.VerifySourceSteps(ledger,true)){};}).Code);Assert.GreaterOrEqual(ledger.Used,spent);
                HiddenObjectPropertySnapshot incomplete=null;var iterator=HiddenObjectPropertySnapshot.CaptureSteps(source,ledger,v=>incomplete=v).GetEnumerator();Assert.IsTrue(iterator.MoveNext());iterator.Dispose();Assert.IsNull(incomplete);
            }
            finally{UnityEngine.Object.DestroyImmediate(owned);}
        }
    }
}

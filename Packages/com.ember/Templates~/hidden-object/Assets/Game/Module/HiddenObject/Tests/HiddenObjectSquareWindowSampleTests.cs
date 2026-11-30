using System;
using System.Reflection;
using Game.HiddenObject.Samples;
using NUnit.Framework;
using UnityEngine;

namespace Game.HiddenObject.Tests
{
    public sealed class HiddenObjectSquareWindowSampleTests
    {
        [Test] public void DefaultLandscapeFitsAndOversizedOrNarrowHudIsExplicitlyRejected()
        {
            var provider=new HiddenObjectSquareWindowFactory(300).CreateProvider();
            var context=new HiddenObjectWindowContext(new Vector2(2560,1440),new Rect(0,0,2560,1440),0,1);
            Assert.That(provider.TryResolve(context,out var result),Is.True);Assert.That(result.ScreenRect.width,Is.EqualTo(1200));
            var narrow=new HiddenObjectWindowContext(new Vector2(1600,1000),new Rect(0,0,1600,1000),0,2);
            Assert.That(provider.TryResolve(narrow,out result),Is.False);StringAssert.Contains("HUD",result.Diagnostic);
            Assert.That(new HiddenObjectSquareWindowFactory(360).CreateProvider().TryResolve(context,out result),Is.False);
        }
        [Test] public void DuplicateContentOwnerIsRejectedBeforeMutationAndReleaseRestoresOriginal()
        {
            var root=new GameObject("OwnedSquareLayout",typeof(RectTransform),typeof(Canvas));
            IDisposable first=null,second=null;
            try
            {
                var content=new GameObject("Content",typeof(RectTransform)).transform;content.SetParent(root.transform,false);
                foreach(string name in new[]{"Top","Bottom","LeftBorder","RightPanel","Mark","Title","Timer","Settings","Home","Tutorial","Feedback","Task0","Task1","Task2","Prop0","Prop1","Prop2"})new GameObject(name,typeof(RectTransform)).transform.SetParent(content,false);
                var input=new GameObject("Input",typeof(RectTransform),typeof(HiddenObjectInputSurface)).GetComponent<HiddenObjectInputSurface>();input.transform.SetParent(content,false);
                var type=typeof(HiddenObjectSquareWindowFactory).Assembly.GetType("Game.HiddenObject.Samples.HiddenObjectSquareWindowLayout");
                Func<IDisposable> create=()=>(IDisposable)Activator.CreateInstance(type,BindingFlags.Instance|BindingFlags.NonPublic,null,new object[]{null,input},null);
                var title=(RectTransform)content.Find("Title");var original=title.anchoredPosition;
                first=create();title.anchoredPosition=new Vector2(17,29);
                var failure=Assert.Throws<TargetInvocationException>(()=>create());StringAssert.Contains("ViewportWindowOwnerConflict",failure.InnerException.Message);
                Assert.That(title.anchoredPosition,Is.EqualTo(new Vector2(17,29)));
                first.Dispose();first=null;Assert.That(title.anchoredPosition,Is.EqualTo(original));
                second=create();second.Dispose();second=null;Assert.That(title.anchoredPosition,Is.EqualTo(original));
                var owners=(System.Collections.IDictionary)type.GetField("OWNERS",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);int prior=owners.Count;
                first=create();UnityEngine.Object.DestroyImmediate(root);root=null;first.Dispose();first=null;Assert.That(owners.Count,Is.EqualTo(prior),"Destroyed content must still release its exact managed owner key");
            }
            finally{second?.Dispose();first?.Dispose();UnityEngine.Object.DestroyImmediate(root);}
        }
    }
}

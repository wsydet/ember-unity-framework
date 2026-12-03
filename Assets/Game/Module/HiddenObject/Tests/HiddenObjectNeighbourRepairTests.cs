using NUnit.Framework;
using UnityEngine;

namespace Game.HiddenObject.Tests
{
    public sealed class HiddenObjectNeighbourRepairTests
    {
        [Test] public void EdgeIntersectionEscapesWhenRadialClampCannot()
        {
            var domain=new Rect(-5,-1,10,2);var origin=new Vector2(0,.9f);
            Assert.That(HiddenObjectNeighbourRepair.TryExit(domain,Vector2.zero,3.02f,origin,out var point),Is.True);
            Assert.That(point.magnitude,Is.GreaterThan(3));
            Assert.That(point.y,Is.EqualTo(1).Within(1e-5f));
            Assert.That(Mathf.Abs(point.x),Is.EqualTo(Mathf.Sqrt(3.02f*3.02f-1)).Within(1e-4f));
        }
        [Test] public void CoveredDomainDoesNotReportFalseMove()
        {
            Assert.That(HiddenObjectNeighbourRepair.TryExit(new Rect(-1,-1,2,2),Vector2.zero,3,Vector2.zero,out _),Is.False);
        }
        [Test] public void RadialExitRetainsNearestPointWhenInsideDomain()
        {
            Assert.That(HiddenObjectNeighbourRepair.TryExit(new Rect(-5,-5,10,10),Vector2.zero,3,new Vector2(1,0),out var point),Is.True);
            Assert.That(point,Is.EqualTo(new Vector2(3,0)));
        }
    }
}

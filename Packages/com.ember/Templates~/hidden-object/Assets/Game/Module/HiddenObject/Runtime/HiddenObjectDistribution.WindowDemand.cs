using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Game.HiddenObject
{
    internal sealed partial class HiddenObjectDistribution
    {
        #region 内部参数
        private sealed class FrozenLayoutInput
        {
            internal HiddenObjectSpawn[] spawns;
            internal HiddenObjectOrientationChoice[][] proposals;
            internal Rect[][] domains;
            internal Vector2[][] supports;
            internal int[] band,representatives,neighbourOf;
            internal bool[] target;
            internal string content,recipe,viewport;
        }
        [Serializable] private sealed class HomeTrace
        {public int round;public int[] homes,schedule;public float[] visibleArea,targets,assigned;public float[] windowShares;public int windowCount;}
        private FrozenLayoutInput _frozenLayout;
        private int[] _softHomes,_buildSchedule;
        private float[] _homeWindowTargets;
        private float[][] _windowSupplyAfter;
        private readonly List<HomeTrace> _homeTraces=new();
        #endregion
        #region 内部方法
        private IEnumerable<bool> FreezeLayoutInput(HiddenObjectContinuity native)
        {
            int n=_spawns.Length;_frozenLayout=new FrozenLayoutInput{spawns=(HiddenObjectSpawn[])_spawns.Clone(),proposals=new HiddenObjectOrientationChoice[n][],domains=new Rect[n][],supports=new Vector2[n][],band=(int[])_band.Clone(),representatives=(int[])_representatives.Clone(),neighbourOf=(int[])_neighbourOf.Clone(),target=(bool[])_target.Clone(),content=_plan.ContentHash,recipe=_plan.EffectRecipeSignature,viewport=_plan.Viewport.ToString()};
            _globalLedger.Visit(5L*n+_representatives.Length,"freeze/instance-arrays");
            for(int i=0;i<n;i++)
            {
                _frozenLayout.proposals[i]=(HiddenObjectOrientationChoice[])_proposals[i].Clone();_frozenLayout.domains[i]=new Rect[_proposals[i].Length];_globalLedger.Visit(2L*_proposals[i].Length,"freeze/proposals-domains");
                for(int k=0;k<_proposals[i].Length;k++)
                {
                    var local=HiddenObjectGeometry.Transform(_plan.Items[_inventory[i]],Vector2.zero,_proposals[i][k].Rotation,_spawns[i].Scale);_globalLedger.Visit(local.Sum(p=>p.Length),"freeze/domain-vertices");
                    _frozenLayout.domains[i][k]=_zones.LegalCenters(_band[i],HiddenObjectGeometry.Bounds(local),_spacing*.5f+_padding[i]);yield return false;
                }
                var item=_plan.Items[_inventory[i]];var supports=new List<Vector2>(16);if(item.HitShape.ContainsForLayout(item.HitShape.Core,_globalLedger,false))supports.Add(item.HitShape.Core);
                var polygons=native.FrozenNative(_inventory[i]);int stride=Math.Max(1,polygons.Count/15);
                for(int p=0;p<polygons.Count&&supports.Count<16;p+=stride)
                {
                    Vector2 center=Vector2.zero;foreach(var v in polygons[p]){center+=v;_globalLedger.Visit(1,"freeze/support-vertex");}center/=polygons[p].Length;
                    if(item.HitShape.ContainsForLayout(center,_globalLedger,false)&&!supports.Contains(center))supports.Add(center);
                }
                _plan.Require(supports.Count>0,"GlobalBuildNativeSupport","item/"+item.Id,"No frozen real-alpha support sample");_frozenLayout.supports[i]=supports.ToArray();yield return false;
            }
        }
        private IEnumerable<bool> AllocateSoftHomes(int round)
        {
            int n=_spawns.Length,h=_leaves.Count,w=_windowDemand.Windows.Length;var shares=new float[h][];var target=new float[h];var assigned=new float[h];var targetWindow=new float[w];var supplied=new float[w];var area=new float[n];float total=0,weight=0;
            for(int id=0;id<n;id++){area[id]=_nativeCache.NativeAreaProxy(_inventory[id])*_spawns[id].Scale*_spawns[id].Scale;total+=area[id];_globalLedger.Visit(1,"home/area-proxy",true);}
            _globalLedger.Visit(h,"home/weight-sum",true);for(int r=0;r<h;r++)weight+=_leaves[r].rect.width*_leaves[r].rect.height*_leaves[r].weight;
            for(int r=0;r<h;r++)
            {
                var region=_leaves[r].rect;target[r]=total*region.width*region.height*_leaves[r].weight/weight;shares[r]=new float[w];
                for(int v=0;v<w;v++){var window=_windowDemand.Windows[v].view;float a=Mathf.Max(0,Mathf.Min(region.xMax,window.xMax)-Mathf.Max(region.xMin,window.xMin))*Mathf.Max(0,Mathf.Min(region.yMax,window.yMax)-Mathf.Max(region.yMin,window.yMin));shares[r][v]=a/(region.width*region.height);targetWindow[v]+=target[r]*shares[r][v];_globalLedger.Visit(1,"home/window-share",true);}yield return false;
            }
            _softHomes=new int[n];var eligible=new int[n][];
            for(int id=0;id<n;id++)
            {
                var choices=new List<int>();for(int r=0;r<h;r++){bool reachable=false;foreach(var domain in _frozenLayout.domains[id]){_globalLedger.Visit(1,"home/domain-intersection",true);if(domain.width<=0||domain.height<=0||!domain.Overlaps(_leaves[r].rect))continue;if(_neighbourOf[id]<0){reachable=true;break;}foreach(var anchor in _frozenLayout.domains[_neighbourOf[id]]){float radius=NeighbourRadius(_neighbourOf[id]);var reach=Rect.MinMaxRect(Mathf.Max(domain.xMin,anchor.xMin-radius),Mathf.Max(domain.yMin,anchor.yMin-radius),Mathf.Min(domain.xMax,anchor.xMax+radius),Mathf.Min(domain.yMax,anchor.yMax+radius));_globalLedger.Visit(1,"home/dependency-domain",true);if(anchor.width>0&&anchor.height>0&&reach.width>0&&reach.height>0&&reach.Overlaps(_leaves[r].rect)){reachable=true;break;}}if(reachable)break;}if(reachable)choices.Add(r);}
                // Soft allocation never turns a legal input into an alleged packing contradiction.
                if(choices.Count==0)choices.AddRange(Enumerable.Range(0,h));eligible[id]=choices.ToArray();yield return false;
            }
            var order=Enumerable.Range(0,n).ToArray();_globalLedger.Visit(n,"home/order-copy",true);
            for(int at=1;at<n;at++){int value=order[at],position=at;while(position>0){_globalLedger.Visit(1,"home/order-compare",true);int previous=order[position-1],comparison=eligible[value].Length.CompareTo(eligible[previous].Length);if(comparison==0)comparison=SpatialFootprint(previous).CompareTo(SpatialFootprint(value));if(comparison==0)comparison=HiddenObjectRandom.Mix((uint)_plan.Seed^(uint)value^(uint)round*0x73a8f21d).CompareTo(HiddenObjectRandom.Mix((uint)_plan.Seed^(uint)previous^(uint)round*0x73a8f21d));if(comparison>=0)break;order[position]=previous;position--;_globalLedger.Visit(1,"home/order-shift",true);}order[position]=value;if((at&15)==15)yield return false;}
            foreach(int id in order)
            {
                int selected=-1;float bestMaximum=float.MaxValue,bestSum=float.MaxValue,bestHome=float.MaxValue;uint bestTie=0;
                foreach(int r in eligible[id])
                {
                    float maximum=0,sum=0;for(int v=0;v<w;v++){float debt=(supplied[v]+area[id]*shares[r][v]-targetWindow[v])/Mathf.Max(1e-6f,targetWindow[v]);maximum=Mathf.Max(maximum,Mathf.Max(0,debt));sum+=Mathf.Abs(debt);_globalLedger.Visit(1,"home/assignment-window",true);}
                    float home=Mathf.Max(0,(assigned[r]+area[id]-target[r])/Mathf.Max(1e-6f,target[r]));uint tie=HiddenObjectRandom.Mix((uint)(_plan.Seed+round*719)^(uint)(id*37+r*101));
                    if(selected<0||maximum<bestMaximum||maximum==bestMaximum&&(sum<bestSum||sum==bestSum&&(home<bestHome||home==bestHome&&tie>bestTie))){selected=r;bestMaximum=maximum;bestSum=sum;bestHome=home;bestTie=tie;}
                }
                _softHomes[id]=selected;assigned[selected]+=area[id];for(int v=0;v<w;v++){supplied[v]+=area[id]*shares[selected][v];_globalLedger.Visit(1,"home/assignment-commit",true);}yield return false;
            }
            var pending=new HashSet<int>(Enumerable.Range(0,n));var schedule=new List<int>(n);var left=(float[])assigned.Clone();
            // Representatives retain original identities and precede all required-neighbour dependencies.
            foreach(int id in _uniqueRepresentatives.OrderByDescending(SpatialFootprint).ThenBy(i=>i)){schedule.Add(id);pending.Remove(id);left[_softHomes[id]]-=area[id];}
            while(pending.Count>0)
            {
                int chosen=-1;float homeDebt=float.MinValue,span=float.MinValue;uint tie=0;
                for(int id=0;id<n;id++)
                {
                    _globalLedger.Visit(1,"home/schedule",true);if(!pending.Contains(id))continue;if(_neighbourOf[id]>=0&&pending.Contains(_neighbourOf[id]))continue;int r=_softHomes[id];float debt=left[r]/Mathf.Max(1e-6f,target[r]);uint key=HiddenObjectRandom.Mix((uint)_plan.Seed^(uint)id^(uint)round*0x31a4b571);
                    if(chosen<0||debt>homeDebt||debt==homeDebt&&(SpatialFootprint(id)>span||SpatialFootprint(id)==span&&key>tie)){chosen=id;homeDebt=debt;span=SpatialFootprint(id);tie=key;}
                }
                _plan.Require(chosen>=0,"GlobalBuildDependency","schedule","No dependency-ready instance");schedule.Add(chosen);pending.Remove(chosen);left[_softHomes[chosen]]-=area[chosen];yield return false;
            }
            _buildSchedule=schedule.ToArray();_homeWindowTargets=targetWindow;_windowSupplyAfter=new float[n][];var remaining=new float[w];
            for(int at=n-1;at>=0;at--){_windowSupplyAfter[at]=(float[])remaining.Clone();int id=_buildSchedule[at],r=_softHomes[id];for(int v=0;v<w;v++){remaining[v]+=area[id]*shares[r][v];_globalLedger.Visit(2,"home/remaining-supply",true);}yield return false;}
            _homeTraces.Add(new HomeTrace{round=round,homes=(int[])_softHomes.Clone(),schedule=(int[])_buildSchedule.Clone(),visibleArea=area,targets=target,assigned=assigned,windowShares=shares.SelectMany(s=>s).ToArray(),windowCount=w});
        }
        #endregion
    }
}

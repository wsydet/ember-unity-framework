using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.HiddenObject
{
    internal sealed partial class HiddenObjectAdaptiveBuilder
    {
        #region 内部方法
        internal static long TargetPrefixBytes(int poses,int tasks,int zones)=>2048+poses*32L+tasks*8L+zones*4L;
        internal static long TargetPrefixUpper(int count,int tasks,int zones)
        {
            int log=0;for(int n=count;n>1;n=(n+1)/2)log++;
            // Match table read, bands/representatives/near, stable area merge and scratch release.
            // Task bands are bounded by zone count; all row reads/writes use this prepayment.
            return 2048+count*(32L+16L*log)+tasks*(32L+count*16L+zones*16L)+tasks*tasks*2L;
        }
        private IEnumerable<bool> AllocateTargetPrefix()
        {
            int n=_baseCount,work=0;var bands=new int[_poses.Count];var near=new int[_poses.Count];
            var matches=new int[n];var first=new int[n];var second=new int[n];var reps=new int[_plan.Tasks.Count];var seen=new bool[_zones.Count];int distractors=0;
            try
            {
                for(int i=0;i<bands.Length;i++){bands[i]=-1;near[i]=-1;if((++work&31)==0)yield return false;}
                for(int t=0;t<_plan.Tasks.Count;t++)
                {
                    var task=_plan.Tasks[t];int count=0;
                    for(int i=0;i<n;i++){if(task.MatchesItem(_inventory[i]))matches[count++]=i;if((++work&31)==0)yield return false;}
                    int need=First(t)?Math.Min(task.Supply,Math.Max(1,Mathf.CeilToInt(task.Required*_plan.Settings[HiddenObjectSetting.FirstScreenFraction]))):0;
                    for(int i=0;i<count;i++){if(bands[matches[i]]==0)need--;if((++work&31)==0)yield return false;}
                    for(int i=0;i<count&&need>0;i++){int id=matches[i];if(bands[id]<0){bands[id]=0;need--;}if((++work&31)==0)yield return false;}
                    for(int i=0;i<seen.Length;i++){seen[i]=false;if((++work&31)==0)yield return false;}
                    int distinct=0,unassigned=0;
                    for(int i=0;i<count;i++){int b=bands[matches[i]];if(b>=0&&!seen[b]){seen[b]=true;distinct++;}if((++work&31)==0)yield return false;}
                    int required=Math.Min(task.Supply,Math.Min(_zones.Count,(int)_plan.Settings[HiddenObjectSetting.TargetBands]));
                    for(int b=0;b<required&&distinct<required;b++)
                    {
                        int band=required==1?0:Mathf.RoundToInt(b*(_zones.Count-1f)/(required-1));if(seen[band])continue;
                        while(unassigned<count&&bands[matches[unassigned]]>=0){unassigned++;if((++work&31)==0)yield return false;}
                        Require(unassigned<count,"TargetDistributionUnreachable","task/"+task.Id,"交集目标无法分带");bands[matches[unassigned++]]=band;seen[band]=true;distinct++;if((++work&31)==0)yield return false;
                    }
                    int rep=-1;for(int i=0;i<count;i++){if(bands[matches[i]]>=0){rep=matches[i];break;}if((++work&31)==0)yield return false;}
                    if(rep<0)throw new InvalidOperationException("Sequence contains no matching element");reps[t]=rep;yield return false;
                }
                for(int i=0;i<n;i++){if(!_poses[i].target)first[distractors++]=i;if((++work&31)==0)yield return false;}
                for(int width=1;width<distractors;width*=2)
                {
                    for(int start=0;start<distractors;start+=2*width)
                    {
                        int middle=Math.Min(start+width,distractors),end=Math.Min(start+2*width,distractors),left=start,right=middle;
                        for(int at=start;at<end;at++)
                        {
                            bool take=right>=end;if(!take&&left<middle){int a=first[left],b=first[right];int c=_poses[a].area.CompareTo(_poses[b].area);take=c<0||(c==0&&a<b);}
                            second[at]=take?first[left++]:first[right++];if((++work&31)==0)yield return false;
                        }
                    }
                    var swap=first;first=second;second=swap;
                }
                int next=0;for(int t=0;t<reps.Length;t++)
                {
                    bool duplicate=false;for(int i=0;i<t;i++){if(reps[i]==reps[t])duplicate=true;if((++work&31)==0)yield return false;}if(duplicate)continue;
                    for(int k=0;k<(int)_plan.Settings[HiddenObjectSetting.NeighbourMin];k++){Require(next<distractors,"AdaptiveInventoryConflict","neighbours","基础干扰不足");near[first[next++]]=reps[t];if((++work&31)==0)yield return false;}
                }
                // The bounded primitive commit does not yield: cancellation cannot publish half bands.
                for(int i=0;i<bands.Length;i++){_poses[i].band=bands[i];_poses[i].near=near[i];}
                _representatives.Clear();for(int i=0;i<reps.Length;i++)_representatives.Add(reps[i]);
            }
            finally{Array.Clear(bands,0,bands.Length);Array.Clear(near,0,near.Length);Array.Clear(matches,0,matches.Length);Array.Clear(first,0,first.Length);Array.Clear(second,0,second.Length);Array.Clear(reps,0,reps.Length);Array.Clear(seen,0,seen.Length);}
        }
        #endregion
    }
}

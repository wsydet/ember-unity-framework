using System;
using System.Collections.Generic;

namespace Game.HiddenObject
{
    internal sealed partial class HiddenObjectAdaptiveBuilder
    {
        #region 内部参数
        internal readonly struct ScheduleKey
        {
            internal readonly int index;internal readonly float footprint;internal readonly bool target;internal readonly uint mix;
            internal ScheduleKey(int index,float footprint,bool target,uint mix){this.index=index;this.footprint=footprint;this.target=target;this.mix=mix;}
        }
        #endregion
        #region 内部方法
        internal static long ScheduleBytes(int count)=>1024+80L*count;
        internal static long ScheduleUpper(int count)
        {
            if(count<0||count>512)throw new ArgumentOutOfRangeException(nameof(count));int log=0;for(int n=count;n>1;n=(n+1)/2)log++;
            // Retain the original N² payment, or a larger complete key/scratch/merge/dependency bound.
            return 1024+Math.Max((long)count*count,count*(80L+32L*log));
        }
        private static int CompareSchedule(ScheduleKey a,ScheduleKey b)
        {
            int c=b.footprint.CompareTo(a.footprint);if(c!=0)return c;c=b.target.CompareTo(a.target);if(c!=0)return c;c=a.mix.CompareTo(b.mix);return c!=0?c:a.index.CompareTo(b.index);
        }
        internal static IEnumerable<bool> StableSchedule(ScheduleKey[] source,int[] parents,Action<int[]> publish,Action<int,int> dependency)
        {
            int n=source.Length;if(n>512||parents.Length!=n)throw new ArgumentException("Schedule source arity/capacity");
            var first=new ScheduleKey[n];var second=new ScheduleKey[n];var available=new bool[n];var pending=new int[n*2];var dependencyParents=new int[n];var dependencyChildren=new int[n];int dependencies=0,count=0,work=0;
            try
            {
                for(int i=0;i<n;i++){if(source[i].index!=i||parents[i]>=n||parents[i]<-1)throw new ArgumentException("Schedule index/parent");first[i]=source[i];if((++work&31)==0)yield return false;}
                for(int width=1;width<n;width*=2)
                {
                    for(int start=0;start<n;start+=2*width)
                    {
                        int middle=Math.Min(start+width,n),end=Math.Min(start+2*width,n),left=start,right=middle;
                        for(int at=start;at<end;at++)
                        {second[at]=right>=end||(left<middle&&CompareSchedule(first[left],first[right])<=0)?first[left++]:first[right++];if((++work&31)==0)yield return false;}
                    }
                    var swap=first;first=second;second=swap;
                }
                for(int i=0;i<n;i++)
                {
                    int largest=first[i].index;if(available[largest])continue;int parent=parents[largest];
                    if(parent>=0&&!available[parent]){dependencyParents[dependencies]=parent;dependencyChildren[dependencies++]=largest;pending[count++]=parent;available[parent]=true;}
                    pending[count++]=largest;available[largest]=true;if((++work&31)==0)yield return false;
                }
                var result=new int[count];for(int i=0;i<count;i++){result[i]=pending[i];if((++work&31)==0)yield return false;}for(int i=0;i<dependencies;i++)dependency(dependencyParents[i],dependencyChildren[i]);publish(result);
            }
            finally{Array.Clear(first,0,first.Length);Array.Clear(second,0,second.Length);Array.Clear(pending,0,pending.Length);Array.Clear(available,0,available.Length);Array.Clear(dependencyParents,0,dependencyParents.Length);Array.Clear(dependencyChildren,0,dependencyChildren.Length);}
        }
        #endregion
    }
}

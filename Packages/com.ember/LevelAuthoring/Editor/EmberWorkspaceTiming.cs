using System;
using System.Diagnostics;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    /// <summary>主线程短测。仅记录启用期间的同步调用。独占时间只扣除已插桩的子调用。</summary>
    public static class EmberWorkspaceTiming
    {
        #region 内部参数
        public struct Sample
        {
            public string stage, request, detail;
            public int frame, depth;
            public long start, bytes, selfBytes;
            public double milliseconds, selfMilliseconds;
        }

        private static Sample[] _samples;
        private static int _count;
        private static Span _parent;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        internal sealed class Span : IDisposable
        {
            private readonly Span _outer;
            private Sample _value;
            private readonly long _memory;
            private long _children, _allocations;

            internal Span(string stage,string request,string detail)
            {
                _outer=_parent;
                _parent=this;
                _value=new Sample {stage=stage,request=request??_outer?._value.request,detail=detail,
                    frame=Time.frameCount,depth=_outer==null?0:_outer._value.depth+1};
                _memory=GC.GetAllocatedBytesForCurrentThread();
                _value.start=Stopwatch.GetTimestamp();
            }

            public void Dispose()
            {
                _parent=_outer;
                long elapsed=Stopwatch.GetTimestamp()-_value.start;
                long allocated=GC.GetAllocatedBytesForCurrentThread()-_memory;
                if (_outer!=null)
                {
                    _outer._children+=elapsed;
                    _outer._allocations+=allocated;
                }
                _value.milliseconds=elapsed*1000d/Stopwatch.Frequency;
                _value.selfMilliseconds=(elapsed-_children)*1000d/Stopwatch.Frequency;
                // 部分 Unity Mono 编辑器不提供线程分配计数。
                _value.bytes=_memory==0?-1:allocated;
                _value.selfBytes=_memory==0?-1:allocated-_allocations;
                if (_samples!=null && _count<_samples.Length) _samples[_count++]=_value;
            }
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        internal static Span Measure(string stage,string request=null,string detail=null) =>
            _samples==null || _count>=_samples.Length?null:new Span(stage,request,detail);

        public static void Start(int capacity=32768)
        {
            if (_samples!=null || _parent!=null) throw new InvalidOperationException("请先结束本轮采样");
            if (capacity<1 || capacity>262144) throw new ArgumentOutOfRangeException(nameof(capacity));
            _samples=new Sample[capacity];
            _count=0;
        }

        public static Sample[] Stop()
        {
            if (_parent!=null) throw new InvalidOperationException("请在调用结束后停止采样");
            if (_samples==null) return Array.Empty<Sample>();
            var result=new Sample[_count];
            Array.Copy(_samples,result,_count);
            _samples=null;
            return result;
        }
        #endregion
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.HiddenObject
{
    /// <summary>One job owns one monotone ledger and its named reservation capabilities.</summary>
    internal sealed class HiddenObjectLayoutLedger
    {
        #region 内部参数
        [Serializable] internal sealed class Phase {public string name;public long visits;}
        [Serializable] internal sealed class TokenTrace {public string name;public long initial,remaining,spent;public bool released;}
        internal sealed class Reservation : IDisposable
        {
            internal readonly HiddenObjectLayoutLedger owner;internal readonly TokenTrace trace;
            internal long Remaining=>trace.remaining;
            internal Reservation(HiddenObjectLayoutLedger owner,string name,long count){this.owner=owner;trace=new TokenTrace{name=name,initial=count,remaining=count};}
            public void Dispose(){owner.Release(this);}
        }
        internal sealed class Scope : IDisposable
        {
            private HiddenObjectLayoutLedger _owner;private readonly Reservation _token;
            internal Scope(HiddenObjectLayoutLedger owner,Reservation token){_owner=owner;_token=token;}
            public void Dispose(){if(_owner==null)return;if(!ReferenceEquals(_owner._active,_token))throw new InvalidOperationException("Reservation scope owner mismatch");_owner._active=null;_owner=null;}
        }
        internal readonly long Limit;internal readonly int CandidateLimit;
        internal string LastPhase{get;private set;}
        internal long Used{get;private set;}internal long SoftUsed{get;private set;}internal long MandatoryRemaining{get;private set;}internal long CleanupDebt{get;private set;}
        internal long Free=>Limit-Used-MandatoryRemaining-CleanupDebt;
        internal long SoftCeiling=>Limit-(Used-SoftUsed)-MandatoryRemaining;
        internal long SoftLimit=>SoftCeiling;
        internal int Candidates{get;private set;}internal int FullMeasures{get;private set;}
        internal long PeakPageBytes{get;private set;}internal long LivePageBytes{get;private set;}
        private readonly string _level;private readonly Dictionary<string,Phase> _phases=new(StringComparer.Ordinal);private readonly List<Reservation> _tokens=new();private Reservation _active;
        internal string LevelId=>_level;
        internal bool IsExclusiveEntry=>_active==null&&_tokens.Count==0&&_phases.Count==1;
        // Explicit fault injection for incremental invariant fixtures only; production never sets it.
        private long _testSoftCeiling=long.MaxValue;private Reservation _testToken;
        #endregion
        #region 外部方法
        internal HiddenObjectLayoutLedger(string level,long limit,int candidates){_level=level;Limit=limit;CandidateLimit=candidates;}
        private void Paid(long count,string phase,bool soft)
        {LastPhase=phase;Used+=count;if(soft)SoftUsed+=count;if(!_phases.TryGetValue(phase,out var p))_phases.Add(phase,p=new Phase{name=phase});p.visits+=count;}
        internal void Visit(long count,string phase,bool soft=false)
        {
            if(count<0)throw new ArgumentOutOfRangeException(nameof(count));
            if(_active!=null)
            {
                if(count>_active.Remaining||count>Limit-Used-CleanupDebt-(MandatoryRemaining-_active.Remaining))throw new HiddenObjectDiagnostic("CostCertificateViolation",_level,phase,"Active named token cannot borrow another reservation");
                _active.trace.remaining-=count;_active.trace.spent+=count;MandatoryRemaining-=count;
            }
            else if(count>Free||(soft&&count>_testSoftCeiling-SoftUsed-CleanupDebt))throw new HiddenObjectDiagnostic(soft?"GlobalBuildSoftBudget":"ContinuityBudgetExhausted",_level,phase,"Visit cannot borrow named reservations or cleanup debt");
            Paid(count,phase,soft);
        }
        internal bool CanSoft(long upper)=>upper>=0&&upper<=Free&&upper<=_testSoftCeiling-SoftUsed-CleanupDebt;
        internal Reservation ReserveNamed(string name,long count)
        {
            if(_active!=null||count<0||count>Free-24)throw new HiddenObjectDiagnostic("GlobalBuildCostCertificate",_level,name,"Named reserve plus lifecycle metadata does not fit current Free");
            Visit(24,"ledger/token-lifecycle");var token=new Reservation(this,name,count);_tokens.Add(token);MandatoryRemaining+=count;return token;
        }
        internal Scope Enter(Reservation token)
        {if(token==null||!ReferenceEquals(token.owner,this)||token.trace.released||_active!=null)throw new InvalidOperationException("Token owner/state mismatch");_active=token;return new Scope(this,token);}
        private void Release(Reservation token)
        {
            if(!ReferenceEquals(token.owner,this))throw new InvalidOperationException("Token owner mismatch");if(token.trace.released)return;if(ReferenceEquals(_active,token))throw new InvalidOperationException("Exit token scope before release");
            MandatoryRemaining-=token.trace.remaining;token.trace.remaining=0;token.trace.released=true;
        }
        internal void ReleaseAll(){if(_active!=null)throw new InvalidOperationException("Active scope still owned");foreach(var token in _tokens)token.Dispose();}
        internal void OwnCleanup(long count){if(count<0||!CanSoft(count))throw new HiddenObjectDiagnostic("GlobalBuildSoftBudget",_level,"cleanup","Cleanup cannot be unpaid");CleanupDebt+=count;}
        internal void CompleteCleanup(long count,string phase="coarse/page-release")
        {if(count<0||count>CleanupDebt)throw new InvalidOperationException("Cleanup owner mismatch");CleanupDebt-=count;Paid(count,phase,true);}
        internal void Candidate(int count){if(count<0||count>CandidateLimit-Candidates)throw new HiddenObjectDiagnostic("LayoutBudgetExhausted",_level,"candidates","All original parents/rounds share candidate budget");Candidates+=count;}
        internal void BeginFullMeasure(){if(FullMeasures>=24)throw new HiddenObjectDiagnostic("ContinuityBudgetExhausted",_level,"fullFine","No reset of full-fine counter");FullMeasures++;}
        internal void Pages(long delta){LivePageBytes+=delta;if(LivePageBytes<0)throw new InvalidOperationException("COW page owner underflow");PeakPageBytes=Math.Max(PeakPageBytes,LivePageBytes);}
        internal Phase[] Snapshot()=>_phases.Values.OrderBy(v=>v.name,StringComparer.Ordinal).Select(v=>new Phase{name=v.name,visits=v.visits}).ToArray();
        internal TokenTrace[] Reservations()=>_tokens.Select(t=>new TokenTrace{name=t.trace.name,initial=t.trace.initial,remaining=t.trace.remaining,spent=t.trace.spent,released=t.trace.released}).ToArray();
        internal void ReserveForTests(long mandatory,long cap)
        {if(_active!=null)throw new InvalidOperationException();_testToken?.Dispose();if(mandatory>0){_testToken=new Reservation(this,"test",mandatory);_tokens.Add(_testToken);MandatoryRemaining+=mandatory;}_testSoftCeiling=cap;}
        internal void ReleaseMandatoryForTests(long count){if(_testToken==null||count<0||count>_testToken.Remaining)throw new InvalidOperationException();_testToken.trace.remaining-=count;MandatoryRemaining-=count;}
        #endregion
    }

    /// <summary>Immutable occupancy pages; only a new child may write its detached pages.</summary>
    internal sealed class HiddenObjectPrefixMask : IDisposable
    {
        #region 内部参数
        private sealed class Page {internal ulong bits;internal int references=1;}
        private Page[] _pages;
        private readonly HiddenObjectLayoutLedger _ledger;
        internal readonly int CellCount;
        internal bool Released=>_pages==null;
        #endregion
        #region 外部方法
        internal HiddenObjectPrefixMask(int cells,HiddenObjectLayoutLedger ledger)
        {
            CellCount=cells;_ledger=ledger;_pages=new Page[(cells+63)/64];ledger.Visit(_pages.Length,"coarse/page-init",true);ledger.OwnCleanup(_pages.Length);
            for(int i=0;i<_pages.Length;i++)_pages[i]=new Page();ledger.Pages(_pages.Length*16L);
        }
        private HiddenObjectPrefixMask(HiddenObjectPrefixMask parent)
        {
            CellCount=parent.CellCount;_ledger=parent._ledger;_pages=new Page[parent._pages.Length];_ledger.Visit(_pages.Length,"coarse/page-header-copy",true);_ledger.OwnCleanup(_pages.Length);
            for(int i=0;i<_pages.Length;i++){_pages[i]=parent._pages[i];_pages[i].references++;}
        }
        internal bool Contains(int cell)
        {if(_pages==null)throw new ObjectDisposedException(nameof(HiddenObjectPrefixMask));return (_pages[cell>>6].bits&(1UL<<(cell&63)))!=0;}
        internal HiddenObjectPrefixMask Fork(IReadOnlyList<int> patch)
        {
            var child=new HiddenObjectPrefixMask(this);var detached=new HashSet<int>();
            try{foreach(int cell in patch){_ledger.Visit(1,"coarse/page-patch",true);int p=cell>>6;if(detached.Add(p)){_ledger.Visit(1,"coarse/page-copy",true);var old=child._pages[p];var copy=new Page{bits=old.bits};_ledger.Pages(16);old.references--;child._pages[p]=copy;}child._pages[p].bits|=1UL<<(cell&63);}return child;}
            catch{child.Dispose();throw;}
        }
        public void Dispose()
        {
            if(_pages==null)return;var pages=_pages;_pages=null;
            // Cleanup remains charged even after a soft search stop; it cannot borrow a new ledger.
            _ledger.CompleteCleanup(pages.Length);foreach(var page in pages)if(--page.references==0)_ledger.Pages(-16);
        }
        #endregion
    }
}

using System;

namespace Game.HiddenObject
{
    /// <summary>三种大小×相似/非相似的整数下界流；为每个加权选择证明剩余联合容量。</summary>
    internal sealed class HiddenObjectCompositionCapacity
    {
        #region 内部参数
        private readonly int[,] _capacity=new int[9,9];
        private readonly int[] _demand=new int[9],_parent=new int[9],_queue=new int[9];
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private bool Edge(int from,int to,int lower,int upper)
        {if(lower<0||upper<lower)return false;_capacity[from,to]+=upper-lower;_demand[from]-=lower;_demand[to]+=lower;return true;}
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        internal bool Feasible(int remaining,int similar,int[] counts,int[] lower,int[] upper,int[,] available)
        {
            if(remaining<0||similar<0||similar>remaining)return false;
            Array.Clear(_capacity,0,_capacity.Length);Array.Clear(_demand,0,_demand.Length);
            if(!Edge(0,1,similar,similar)||!Edge(0,2,remaining-similar,remaining-similar)||!Edge(6,0,remaining,remaining))return false;
            for(int c=0;c<3;c++)
            {
                if(!Edge(1,3+c,0,available[c,1])||!Edge(2,3+c,0,available[c,0])||!Edge(3+c,6,Math.Max(0,lower[c]-counts[c]),Math.Min(remaining,upper[c]-counts[c])))return false;
            }
            int required=0;
            for(int i=0;i<7;i++){if(_demand[i]>0){_capacity[7,i]=_demand[i];required+=_demand[i];}else _capacity[i,8]=-_demand[i];}
            int sent=0;
            for(int attempt=0;attempt<4096&&sent<required;attempt++)
            {
                Array.Fill(_parent,-1);int head=0,tail=1;_queue[0]=7;_parent[7]=7;
                while(head<tail&&_parent[8]<0)
                {int node=_queue[head++];for(int next=0;next<9;next++)if(_parent[next]<0&&_capacity[node,next]>0){_parent[next]=node;_queue[tail++]=next;}}
                if(_parent[8]<0)return false;
                int amount=required-sent;
                for(int node=8;node!=7;node=_parent[node])amount=Math.Min(amount,_capacity[_parent[node],node]);
                for(int node=8;node!=7;node=_parent[node]){int parent=_parent[node];_capacity[parent,node]-=amount;_capacity[node,parent]+=amount;}
                sent+=amount;
            }
            return sent==required;
        }
        #endregion
    }
}

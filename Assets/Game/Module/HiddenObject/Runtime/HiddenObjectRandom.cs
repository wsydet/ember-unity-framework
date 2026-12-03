using System;
using Ember.Basic;
using UnityEngine;

namespace Game.HiddenObject
{
    internal struct HiddenObjectRandom
    {
        private uint _state;
        internal HiddenObjectRandom(int seed,uint domain) { _state=Mix(unchecked((uint)seed)^domain);if(_state==0)_state=0x9e3779b9; }
        internal uint Next(){_state^=_state<<13;_state^=_state>>17;_state^=_state<<5;return _state;}
        internal int Range(int max)=>(int)(Next()%(uint)max);
        internal float Unit()=>(Next()>>8)*(1f/16777216f);
        internal float Between(float min,float max)=>min+(max-min)*Unit();
        internal static uint Mix(uint x){x^=x>>16;x*=0x7feb352d;x^=x>>15;x*=0x846ca68b;x^=x>>16;return x;}
    }

    public static class HiddenObjectSeedSource
    {
        private static int _last,_sequence;
        private static bool _hasLast;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset(){_hasLast=false;_sequence=0;}
        [HasGC] public static int Next()
        {
            var bytes=Guid.NewGuid().ToByteArray();int entropy=BitConverter.ToInt32(bytes,0)^BitConverter.ToInt32(bytes,8);
            return FromEntropy(entropy);
        }
        internal static int FromEntropy(int entropy)
        {
            int seed=unchecked((int)HiddenObjectRandom.Mix((uint)entropy^(uint)++_sequence));
            if(_hasLast&&seed==_last)seed=unchecked(seed+(int)0x9e3779b9);
            _hasLast=true;_last=seed;return seed;
        }
    }
}

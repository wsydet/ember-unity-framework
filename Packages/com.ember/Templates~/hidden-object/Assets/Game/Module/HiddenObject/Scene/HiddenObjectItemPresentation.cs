using System;
using UnityEngine;

namespace Game.HiddenObject
{
    /// <summary>借入Renderer的精确owner；所有时间由World集中推进。</summary>
    public sealed class HiddenObjectItemPresentation : IDisposable
    {
        #region 内部参数
        private readonly HiddenObjectWorldItem _body;
        public HiddenObjectEffectPlayer Player { get; }
        #endregion
        #region 外部方法
        public HiddenObjectItemPresentation(HiddenObjectWorldItem body,HiddenObjectItem item,HiddenObjectSpawn spawn,HiddenObjectPlan plan,long generation)
        { _body=body;Player=new HiddenObjectEffectPlayer(item,spawn,plan.EffectRecipe,plan.EffectSettings,generation,plan.Seed,plan.ScrollMode);try{Apply();}catch{Player.Dispose();throw;} }
        public void Apply(){if(_body!=null)_body.ApplyPresentation(Player.WorldMatrix,Player.Pose.Tint,Player.Alive,Player.Hidden);}
        public void Step(float dt,float speed){if(Player.Step(dt,speed))Apply();}
        public void Step(float dt,Vector2 actualVelocity,Vector2 normalizedVelocity){if(Player.Step(dt,actualVelocity,normalizedVelocity))Apply();}
        public void Press(Vector2 pin,long serial)=>TryPress(pin,serial);
        public bool TryPress(Vector2 pin,long serial)
        {
            if(!Player.Press(pin,serial))return false;
            Apply();
            return true;
        }
        public void Cancel(bool released=false){Player.Cancel(released);Apply();}
        public void ReleaseForCollection()=>Player.ReleaseForCollection();
        public void Correct(){Player.Correct();Apply();}
        public void Wrong(){Player.Wrong();Apply();}
        public void Hide(){Player.Hide();Apply();}
        public void Suspend(){Player.Suspend();}
        public void Resume(){Player.Resume();Apply();}
        public void Terminal(bool keep){Player.Terminal(keep);Apply();}
        public void FinishTerminal(){Player.FinishTerminal();Apply();}
        public void Dispose(){Player.Dispose();if(_body!=null)_body.SetVisible(false);}
        #endregion
    }
}

using System;
using Cysharp.Threading.Tasks;
using Game.HiddenObject;

namespace Game.UI
{
    /// <summary>消费UI的新Entry入口；沿正式生成/确认/场景/存档链，不允许局中切换模式。</summary>
    public static class HiddenObjectGameEntry
    {
        public static string LastError=>HiddenObjectNavigation.LastError;
        /// <param name="owner">消费UI的准备owner；关闭UI时用同一owner取消，并用isCurrent排除旧回调。</param>
        public static UniTask StartAsync(string levelId,HiddenObjectEntryOptions options=null,int? seed=null,object owner=null,Func<bool> isCurrent=null)
            =>HiddenObjectNavigation.StartAsync(levelId,seed,owner,isCurrent,options);
        public static void CancelPreparation(object owner)=>HiddenObjectNavigation.CancelPreparation(owner);
    }
}

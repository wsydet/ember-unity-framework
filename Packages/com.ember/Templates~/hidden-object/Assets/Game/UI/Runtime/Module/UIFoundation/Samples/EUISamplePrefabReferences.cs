using UnityEngine;

namespace Game.UI
{
    /// <summary>示例Prefab的明确依赖；仅由示例页面持有，不进入正式运行配置。</summary>
    public sealed class EUISamplePrefabReferences : MonoBehaviour
    {
        [SerializeField] private GameObject _dynamicItem;
        public GameObject DynamicItem => _dynamicItem;
    }
}

using Ember.Basic;
using UnityEngine;

namespace Ember.UI
{
    [CreateAssetMenu(menuName = "Ember/UI/Viewport Profile")]
    public sealed class EUIViewportProfile : EmberBaseSO
    {
        #region 编辑器面板参数
        [SerializeField] private EUIViewportSettings _settings;
        #endregion
        #region 外部方法
        public EUIViewportSettings Settings => _settings;
        public void Configure(EUIViewportSettings settings) => _settings = settings;
        #endregion
    }
}

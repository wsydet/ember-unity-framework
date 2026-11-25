namespace Ember.BuildPipeline
{
    /// <summary>资格来自实际编译类型和 Player 状态；环境名与自定义宏不授予开发权限。</summary>
    public static class EmberDevelopmentPolicy
    {
        public static bool IsEnabled
        {
            get
            {
#if UNITY_EDITOR
                return true;
#elif DEVELOPMENT_BUILD
                return UnityEngine.Debug.isDebugBuild;
#else
                return false;
#endif
            }
        }
    }
}

using System.Runtime.CompilerServices;

// 临时 Sprite 的回收与计数入口保持 internal，不新增公开 API；仅编辑器生命周期与测试可见。
[assembly: InternalsVisibleTo("Ember.LevelAuthoring.Editor")]
[assembly: InternalsVisibleTo("Ember.LevelAuthoring.Tests")]
[assembly: InternalsVisibleTo("Ember.LevelAuthoring.PlayModeTests")]

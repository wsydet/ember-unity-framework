# 转场系统回交记录

与 [ET1](../20270102-unified-play/ET1.md) 合并交付 0.38.0。参见[确认方案](design.md)及[配置、调用与迁移](../../../Packages/com.ember/Documentation~/ui/transition-routing.md)。

框架实现位于 UI/Runtime 和 UIExtension。按情况播放采用 Ember.UI 扩展方法，保留直接传页面和 default 字面量的原有绑定。配置由项目显式应用。未改模板默认资产。

## 验证记录

Unity MCP 重连后完成编译和域重载，Console 无错误。首轮发现菱形轴点重复与快速场景夹具标志被覆盖，修正后定向 EditMode 9/9、PlayMode 11/11 通过。

- Odin 面板未人工逐项点验。同步取消后的释放检查已静态复核，未单独模拟 OnDisable 重入。
- EditMode 的 EUITransitionRoutingTests 三项及原预览、端点回归。
- PlayMode 的 EmberTransitionRoutingTests 六项及原 Loading、快速路径、暂停和销毁回归。包含显式背景遮挡主效果时拒绝播放和修复后重试。
- 检查横竖屏渲染结果。独立复核 .utmp/ember-test-evidence/transition-routing/0c39ef387c28475c97959a126e838c0c 下 190 帧与 1 帧旧页面对照。五条路线首尾底图完整，20 帧保持及每条路线首次保持的前一帧均全覆盖，未见边缘漏底。

消费端需要接入正式宿主、资源和业务情况选择器，核对死亡、重生与切房的实际画面。近白背景仍为排查线索，未证明消费端闪屏根因。Windward 升级后须先重新签收扩展组合，再做 WTL 接入验收。

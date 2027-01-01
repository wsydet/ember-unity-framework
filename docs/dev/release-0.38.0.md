# Ember 0.38.0 · 编辑会话与转场映射

关卡试玩可附着到正式游戏会话。编辑器按房间定义和草稿槽管理缓存，跨房和玩家重建时保留显示模式。接入顺序、取消和缓存释放见[编辑会话说明](../../Packages/com.ember/Documentation~/manual/level-attached-game.md)及 [ET1 回交](../tasks/20270102-unified-play/ET1.md)。

转场采用独立情况键与效果键。旧页面调用继续可用，启用新路由时须提供默认映射和宿主。详见[转场配置与示例](../../Packages/com.ember/Documentation~/ui/transition-routing.md)。本版还修正菱形方块重复及缺格，包含项目中心对只读 Shader 与动态字体图集的检查修复。

## 升级

通过 Ember UPM Manager 选择 v0.38.0。等待编译完成，在项目中心预览并重新签收原有扩展组合。请勿复制其他项目的签收哈希。八个模板仅同步框架兼容声明，保留内容版本与父快照，无需为本次升级重新部署。第三方依赖不变，见[版本声明](../../Packages/com.ember/Dependencies~/release-0.38.0.json)与[依赖清单](../../Packages/com.ember/Dependencies~/manifest-0.38.0.json)。

## 验证范围

Unity 6000.5.4f1 编译和域重载完成，定向 EditMode 9/9、PlayMode 11/11 通过。独立复核框架测试宿主的 190 帧及旧白底对照，见[逐帧记录](../tasks/20270102-transition-routing/handoff.md)。未执行全量测试、Player 构建或消费端验收。消费端须另行核对实际美术、宿主层级与世界恢复时序。

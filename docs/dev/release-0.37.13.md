# Ember 0.37.13 · 正常 Play 接入关卡制作工作区

关卡工作区新增 AttachGame，支持在正常 Play 中绑定和更换游戏已有的房间与玩家，沿用原三窗、暂停编辑和独立草稿。解绑后游戏继续运行。

## 接入方式

通过 UPM Manager 升级至 v0.37.13。无需重新部署模板。项目在可玩房间就绪后调用 EmberLevelTrialSession.AttachGame，离场时调用 Stop(session.RequestId)。非关卡页面保留原停靠布局并停用制作内容。原单房试玩继续使用试跳点。

游戏负责生命周期、玩家、过门和正常存档。项目须实现 IEmberAttachedGameWorld 并授权独立编辑槽，不能直接将正常存档交给制作层。参见[接口与示例](../../Packages/com.ember/Documentation~/manual/level-attached-game.md)。

## 验证范围

Unity 6000.5.4f1 框架工作树完成编译及域重载，Console 错误 0，定向 EditMode 32/32 通过。复用同一批源码的验证结果。模板树与 v0.37.12 相同，沿用该版模板封存与父快照验证。实际游戏绑定、读档、碰撞、白盒及同帧性能待消费端验证。

测试使用无活动模板的开发工作树，包含未随包提交的项目中心改动。编译与测试证据见[W3 验收记录](../tasks/20261231-w3-live/consumer-acceptance.md)。未验证新建项目或其他平台。模板、技能、第三方依赖和 Starter 八包组成保持不变。

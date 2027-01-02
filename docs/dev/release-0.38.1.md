# Ember 0.38.1 · 跨房恢复期间的只读展示

玩家死亡后，游戏可能先切回检查点房间，玩家稍后才恢复。编辑器现在可在这段时间让房间画布、世界地图和制作工具一起切到目标房的确认稿，并保留白盒或美术选择。玩家就绪前不能编辑、提交或暂停编辑。

## 升级和接入

1. 通过 Ember/UPM Manager 升级到 v0.38.1，等待编译与域重载完成。到项目中心预览并重新签收原有扩展组合，核对关卡制作和试玩权限。模板内容、父快照与第三方依赖不变，无需重新部署。
2. 游戏确认实际展示房变化后，使用挂起后的玩家代次调用 `PresentSuspended(owner, generation, target)`。预备不会自动切换。用 `Presented` 查询展示房，`Current` 仍表示原接线。切换成功后为新通知重新捕获代次。
3. 挂起时上下文的 PlayerFeet 为空。读取 owner.PlayerFeet 或 owner.Start 前检查 PlayerAvailable，直接读取会抛出 InvalidOperationException。跨房恢复仍由 Activate 核验新玩家和接线。同代次重备后只用最新凭证卸载。

详见[接入手册](../../Packages/com.ember/Documentation~/manual/level-attached-game.md)、[版本声明](../../Packages/com.ember/Dependencies~/release-0.38.1.json)和[依赖清单](../../Packages/com.ember/Dependencies~/manifest-0.38.1.json)。

## 验证范围

复用 [ET2 末轮验证](../tasks/20270102-unified-play/ET2.md) 的相同源码。Unity 6000.5.4f1 编译与域重载完成，定向 EditMode 8/8、两轮三窗 Play 通过，Player 编译图排除相关编辑器及测试代码。发布阶段未重新在 Unity 编译版本元数据或复测模板磁盘哈希。未运行全量测试、成品构建或 Windward 联验。

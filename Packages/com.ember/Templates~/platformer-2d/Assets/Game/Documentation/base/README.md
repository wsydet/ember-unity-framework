# 基础模板文档

归属：`base`。这里记录随基础业务骨架交付的模块说明，派生模板会继承本目录。

- [Guide 模块设计](guide-module-design.md)：配置、运行流程、扩展点与待办。
- [引导编辑器使用](guide-editor-usage.md)：编辑步骤、条件、页面选择与验收。
- [UI 美术替换与继续制作](ui-artwork-workflow.md)：真实输入、BUI 制作、字体与素材边界、断点恢复和换肤示例。
- [默认公共 UI 库](DefaultUILibrary.md)：base 全量组件化页面、GM、加载页与基础组件维护。
- [动态列表](dynamic-lists.md)：行模板、绑定、租约与释放所有权。
- [配置表接入](../../Table/README.md)：项目 Row、Definition、源数据和生成产物约定。
- [GameInput 输入模块](../GameInput.md)：通道配置、所有权仲裁、就绪结果与输入恢复协议。
- [PlayerData 存档模块](../PlayerDataStorage.md)：配置自加载、显式快照、槽位读写、可靠文件协议、队列、Drain 与生命周期；阶段 2.1—2.3 已实现，按需启用。

双模式下，可选模块需要同时满足 EmberModule 特性和当前工厂的模块许可。base 示例只许可 PlayerPrefsModule，正式骨架的许可列表为空。启用 Guide、PlayerData、GameTable、GameInput 等模块时，同时核对两处及其依赖。
框架 API、发布记录和模板管理机制由框架文档维护，不复制到本目录。

- [柔光玻璃 UI 与外观选择](soft-glass-ui.md)

## 切换示例与正式场景

在「Ember → 项目中心」首页选择模式。项目配置默认选择示例，保存在 `Assets/Game/Config/EmberSceneModeConfig.asset`，切换影响下次运行。可在「Ember → 快速打开场景」临时浏览另一组，选择「跟随当前」恢复跟随。切换后单独预览并同步清单，先处理缺失或冲突的场景。不要手改 GUID。

两组共用 FrameworkScene。示例沿用 ExampleMainScene 的开场动画、ExampleGameplayScene 的场景作用域和设置弹窗，ExampleSettingsScene 供单独查看。示例帧率偏好带 `Ember.base.Example.` 前缀，GM 收藏使用 `base.Example` 用户名。

正式创作使用 MainScene、GameplayScene 和 SettingsScene。首页 Start 进入玩法，Home 返回首页。两处 Settings 都将设置场景叠加到来源场景上，Back 恢复来源。正式状态在 `Assets/Game/State/BaseProductionStates.cs`，三个页面在 `Assets/Game/UI/Runtime/Module/SceneFlow/` 下，使用 EUI 开发中心维护绑定。修改模式工厂时检查 `BaseSceneFactories.cs`，保持唯一注册。旧项目迁移只认已核验的 base 0.13.10 封存原稿。迁移后的正式模式沿用原业务场景、状态、设置弹窗、帧率偏好键和 GM 收藏用户 local。示例继续使用独立偏好。自定义入口、状态或来源冲突时保留现场，先解决映射。

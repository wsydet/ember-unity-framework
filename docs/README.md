# Ember 文档索引

Ember **0.35.1** 交付寻物模板 **0.4.0**，新增关卡点击下限、物品辅助区域和公开制作接口。已有项目从 0.3.x 跨 minor 迁移时请先备份定制，再通过项目中心部署并合并。 详见 [0.35.1 发布说明](dev/release-0.35.1.md)。

平台模板说明见[玩家文档（只读已保存快照）](../Packages/com.ember/Templates~/platformer-2d/Assets/Game/Documentation/platformer-2d/README.md)，R12 进度、实际验证与未执行项见[交付记录](dev/platformer-delivery.md)。模板文档只适用于所属模板及合法派生；下列发布记录保留历史版本语义，不代替当前工作区或消费部署状态。

> 模板查阅说明：本文跨模板链接指向各自只读模板快照；维护时由用户加载对应模板后编辑 Assets 源。快照反映最近普通保存；只有匹配封存hash才代表已封存，链接存在不等于已发布。链接可读不表示当前模板已启用小说工具或 Skill，历史发布与验收事实仍按原记录理解。

> 历史发布记录（2026-09-28）：**0.15.0**，提供通用多语言中心、小说立绘管理与列表显示修复。模板为 base 0.7.0、source3d-2p5d 0.4.0、visual-novel 0.15.0。196 项相关 EditMode 回归通过；完整 PlayMode、外部翻译服务和消费端升级待验证。

从 [框架包说明](../Packages/com.ember/README.md) 了解安装与入口，从 [当前进度](dev/framework-progress.md) 了解能力和待办。0.17.3 的历史发布、迁移与验证边界见 [0.17.3 发布说明](dev/release-0.17.3.md)。历史小说实施记录保留在 [小说模板实施记录（只读快照）](../Packages/com.ember/Templates~/visual-novel/Assets/Game/Documentation/visual-novel/Implementation.md)。

## 历史小说模板交付

visual-novel 0.18.2 选择关联标记与概览标色随 [框架 0.17.3](dev/release-0.17.3.md) 交付。图编辑器本轮 16/16 通过，模板已正式封存；MCP 测试查询超时，手动编译与视觉/消费验收待完成。用法见 [选择关联标记](../Packages/com.ember/Templates~/visual-novel/Assets/Game/Documentation/NovelFlow.md#选择关联标记)，历史实现、验证及本次封存见 [交付记录](dev/visual-novel-flow-nodes.md)。框架升级与消费端模板迁移分开执行。

## 使用框架

| 文档 | 内容 |
|---|---|
| [多语言中心](../Packages/com.ember/Documentation~/manual/localization-center.md) | 通用文案编辑、语言切换与辅助翻译 |
| [无模板主分支的维护与回退](../Packages/com.ember/Documentation~/maintenance/repository-architecture.md#无模板主分支的维护与回退) | 加载、保存、卸载、Git 差异核查与历史活动路径查阅 |
| [项目规则](../CLAUDE.md) | 架构、编码、Unity 验证与模板维护约束 |
| [所有模板通用的测试与 MCP 规则](../Packages/com.ember/Documentation~/maintenance/unity-validation.md) | 部分测试、全量/长时间测试授权、每隔 30 秒重连最多 10 次；消费项目入口见[包说明](../Packages/com.ember/README.md#消费项目公共规则所有模板) |
| [业务代码与资源目录规范](../Packages/com.ember/Documentation~/maintenance/business-directory-layout.md) | Game/Module、Game/UI/Runtime/Module、GameResource 的模块归属；Runtime 必需，UI 必须通过 UI 中心生成；专用 Atlas 与 Common 规则 |
| [编辑器工具归属与临时工具](../Packages/com.ember/Documentation~/maintenance/tool-placement.md) | 菜单根 `Ember/…` 或 `<项目名>/…`、系统菜单归属层、退役四删、临时工具位置与菜单归属校验器 |
| [UI 开发参考](user/UI开发参考.md) | 页面、Item、Binding、状态路由和代码生成 |
| [Package 清单](user/package-inventory.md) | 实际依赖、来源与版本 |
| [API 速查](dev/ember-api-reference.md) | 常用类型、签名、路径和限制 |
| [启动时序](dev/ember-boot-sequence.md) | Manager/Module、场景和启动过渡 |
| [日志](dev/ember-debug.md) | 标签、SO 配置和文件日志 |
| [UnityFarm 改动分流](../Packages/com.ember/Documentation~/maintenance/unityfarm-change-routing.md) | 判定项目、框架、模板或两者升级，并规定消费端接收方式 |
| [UPM 交付维护](dev/upm-migration-plan.md) | 开发仓库与消费项目、安装升级和发布流程 |
| [AI Skill 独立更新](../Packages/com.ember/Documentation~/maintenance/ai-skills.md) | UPM Manager 单独安装/更新技能、来源版本、本地修改保护与备份恢复（0.13.0 起） |
| [0.11.5 发布说明](dev/release-0.11.5.md) | UnityFarm 改动分流、强制阅读入口、模板兼容声明与升级边界 |
| [0.12.0 发布说明](dev/release-0.12.0.md) | 强类型配置表能力、模板接入目标、验证边界与 UnityFarm 迁移 |
| [0.13.2 发布说明](dev/release-0.13.2.md) | Unity MCP 按需安装、状态显示与验证边界 |
| [0.13.1 发布说明](dev/release-0.13.1.md) | 9 个可安装技能、消费项目适配与文档保护 |
| [0.13.0 发布说明](dev/release-0.13.0.md) | AI Skill 独立更新、EUI 公开接口与 Player 修复 |
| [0.12.11 发布说明](dev/release-0.12.11.md) | 可选包安装状态、固定版本安装与验证边界 |
| [0.12.10 发布说明](dev/release-0.12.10.md) | UPM 版本更新内容、异步读取和验证边界 |
| [0.12.9 发布说明](dev/release-0.12.9.md) | 快速场景打开器刷新修复与验证边界 |
| [0.12.8 发布说明](dev/release-0.12.8.md) | 共享符号后备字体、OFL 交付与验证边界 |
| [0.12.7 发布说明](dev/release-0.12.7.md) | 引导编辑器、模块菜单开关与 UI 保存后布局修复 |
| [0.12.6 发布说明](dev/release-0.12.6.md) | EUI 中文用途、删除保护与两个模板更新 |
| [0.12.5 发布说明](dev/release-0.12.5.md) | UPM 检查进度、可选包体检与升级提示修复 |
| [0.12.4 发布说明](dev/release-0.12.4.md) | 共享 SDF 多图集、容量/材质/SceneUI 回归与验证边界 |
| [0.12.3 发布说明](dev/release-0.12.3.md) | 共享字体二进制恢复、完整性检查与中文标记验收 |
| [0.12.2 发布说明](dev/release-0.12.2.md) | Table 脚本编码修复、用户测试确认与消费回归步骤 |
| [0.12.1 发布说明](dev/release-0.12.1.md) | 配置表可视化、代码提示、单表导出与验证边界 |

## 模块与业务接入

| 文档 | 内容 |
|---|---|
| [Core](../Packages/com.ember/Documentation~/core/README.md) | 运行管线；[Manager/Module](../Packages/com.ember/Core/Runtime/Manager/README.md)、[Event](../Packages/com.ember/Core/Runtime/Event/README.md)、[Service](../Packages/com.ember/Core/Runtime/Service/README.md)、[State](../Packages/com.ember/Core/Runtime/State/README.md)、[Update](../Packages/com.ember/Core/Runtime/Update/README.md) |
| [Resource](../Packages/com.ember/Documentation~/resource/README.md) | Provider、资源/文件 Handle、真实同步/异步边界 |
| [Scene](../Packages/com.ember/Documentation~/scene/README.md) | 场景加载与状态机桥接 |
| [UI 概述](../Packages/com.ember/Documentation~/ui/README.md) | Page/Logic/Binding/Item；[EUI 明细](dev/eui-reference.md)、[过渡块](dev/ember-transition-block.md) |
| [Audio](../Packages/com.ember/Documentation~/audio/README.md) | 当前 BGM/SFX 接口 |
| [Camera](../Packages/com.ember/Documentation~/camera/README.md) / [Input](../Packages/com.ember/Documentation~/input/README.md) | 相机注册、输入读取与重绑定契约 |
| [SceneUI 设计](dev/scene-ui-module-design.md) | [包内结构](../Packages/com.ember/SceneUI/README.md)、[接入说明](../Packages/com.ember/Documentation~/scene-ui/README.md)、[业务示例](../Packages/com.ember/Templates~/source3d-2p5d/Assets/Game/Documentation/source3d-2p5d/scene-ui-business.md) |
| [Table](../Packages/com.ember/Table/Documentation~/table/README.md) | 强类型 Row、CSV/TSV、ETBL V1、Binding/Catalog、Engine 与 ModuleBase |
| [PlayerControl](../Packages/com.ember/Templates~/source3d-2p5d/Assets/Game/Documentation/source3d-2p5d/player-control-module.md) | 2.5D 输入、拖动、缩放、边界与模板归属 |
| [Guide](../Packages/com.ember/Templates~/base/Assets/Game/Documentation/base/guide-module-design.md) | 可选新手引导模块、配置与扩展 |
| [引导编辑器使用](../Packages/com.ember/Templates~/base/Assets/Game/Documentation/base/guide-editor-usage.md) | 中文步骤编辑、条件组合、页面选择、排序与撤销 |

## 模板、编辑器和验证

| 文档 | 内容 |
|---|---|
| [文档归属与随模板加载](dev/template-documentation.md) | 框架公共文档、基础文档、派生专属文档的存放与保存规则 |
| [视觉小说模板文档](../Packages/com.ember/Templates~/visual-novel/Assets/Game/Documentation/visual-novel/README.md) | visual-novel 0.18.1 / preview，父 base 0.7.0；含成对跳转、复合流程、存档格式 9 与独立日程示例；框架发布和消费升级分开执行 |
| [基础模板文档](../Packages/com.ember/Templates~/base/Assets/Game/Documentation/base/README.md) | 随 base 及派生模板交付的 Guide 与配置表说明；此链接只读查看已保存内容 |
| [2.5D 模板文档](../Packages/com.ember/Templates~/source3d-2p5d/Assets/Game/Documentation/source3d-2p5d/README.md) | 玩家操作和 SceneUI 业务说明；只读查看已保存内容 |
| [模板升级体系](dev/template-upgrade-system.md) | 项目中心、schema v2、父子同步、场景合并、事务、消费端边界 |
| [Core 编辑器](../Packages/com.ember/Core/Editor/README.md) | 当前文件职责与菜单；[兼容入口](../Packages/com.ember/Documentation~/core/README-Editor.md) |
| [框架测试清单](dev/framework-test-checklist.md) | 当前回归入口，不沿用旧版本通过结论 |
| [Editor 工具测试](dev/editor-tools-test-checklist.md) | 工具检查项与历史结果 |
| [UIExtension 测试](dev/uiextension-test-plan.md) | 控件回归、历史问题及未解决的 GM ScrollRect 布局 |
| [UIExtension 学习路线](dev/uiextension-learning-path.md) | 当前源码阅读顺序 |
| [Odin 规范](dev/odin-usage-notes.md) / [面板清单](dev/odin-panel-inventory.md) | 已有写法、历史观察与当前源码位置 |
| [Unity MCP 排查](dev/mcp-troubleshooting.md) | 连接诊断及编译验证边界 |

## 维护与后续设计

| 文档 | 内容 |
|---|---|
| [提交规范](dev/contributing.md) / [Git Hooks](../.githooks/README.md) | 分支、提交粒度和本地检查 |
| [Skill 速查](dev/skills-reference.md) / [编写指南](dev/skill-writing-guide.md) | 全部项目 Skill，包括文档维护复用入口 |
| [API 文档模板](dev/api-doc-template.md) | 编写模块说明的参考结构 |
| [平台 R12 交付与文档维护](dev/platformer-delivery.md) | 当前迁移进度、完成事实与剩余验证 |
| [历史文档维护记录](dev/documentation-maintenance.md) | 2026-09 批次的逐文件处理结果、删除去向与验证范围 |
| [小说存储接入计划](dev/visual-novel-storage-integration-plan.md) | 尚未实施的公共 PlayerData 接线、旧档只读导入与退出刷新契约 |
| [Audio 升级预案](dev/audio-upgrade-plan.md) | 未实施的分类、池化和播放代理设计 |
| [独立升级器预案](dev/independent-updater-package-plan.md) | 触发拆包条件和迁移策略，当前未实施 |
| [可选扩展的蓝图可视化后续方向](dev/optional-extensions-blueprint.md) | 扩展组合、依赖关系、影响追踪与业务图导航；仅记录未来需求，尚未实施 |
| [UI 设计取舍](dev/ember-vs-burner-ui-comparison.md) | 当前实现与历史研究的对应关系 |
| [Burner 历史研究](dev/burner-architecture.md) | 外部项目历史资料，不作为当前 Ember API |
| [CHANGELOG](../Packages/com.ember/CHANGELOG.md) | 发布历史与未发布变更记录 |
| [美术目录](../Assets/Art/README.md) | 美术源资产约定 |

第三方包、素材随附说明和许可证保持原始语义；缓存、构建产物和模板 Assets/ParentSnapshot 快照不作为普通文档直接清理。

> 历史验收（2026-09-20）：用户确认观察窗口专项通过、手动验证无问题，M4 功能验收通过。已有全量 XML 为 431/432（13 项 M4 全通过），唯一失败项后续通过为用户确认，未取得新的全量 XML；保存封存与 M3 其他待办保留，M5 未开始。

> 2026-09-20 增量：新游戏 Loading 已改为等待首屏内容和阅读页完成打开后揭幕；MCP 编译及含读档流程的专项 1/1 通过，人工揭幕效果待确认。详情见 visual-novel 工作副本 Implementation.md 末尾。

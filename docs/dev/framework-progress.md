# Ember Framework 当前状态与后续工作

当前源码版本为 Ember **0.32.0**，模板升级链路改为「可诊断」：稳定诊断码 EMB-2101~2113 与只读诊断 API（`DiagnoseTemplateBaseline` / `DiagnoseTemplateSource` / `ExportTemplatePatchReport`，错误带期望/实际 hash、`hashVersion` 与首个可定位差异）；部署基线新增 `baseline.json`（path→hash/guid/size + treeHash + hashVersion，按可重建缓存处理）与基线目录自包含 `.gitattributes`；升级回执写到 `.utmp/ember-upgrade/<ts>/`；O==N 身份漂移自动保留本地；`generatedFiles` / `seededFiles` 默认保留本地、不提示、不阻断；预览计划绑定 stat 级指纹且只有真实项目变化才失效；Bump 写 `seal-manifest.json`，补丁位结构变化且无覆盖迁移声明时阻断（EMB-2113）。hash 语义未变（`hashVersion` 仍 1、`schemaVersion` 仍 2、`template.json` 新字段可选），消费项目可整体回退。八个模板兼容声明统一为 0.32.0，内容版本与封存 hash 不变（base 0.13.7、ui-game 0.3.8、hidden-object 0.1.6、lane-defense-2d 0.2.6、platformer-2d 0.14.6、source3d-2p5d 0.7.8、topdown-2d 0.2.6、visual-novel 0.23.9），本版不 Bump 故不生成 seal-manifest。第三方依赖与公共技能 bundle 不变。详见 [0.32.0 发布说明](release-0.32.0.md)。正式发布身份以origin/main与annotated v0.32.0 peeled commit一致为准，准备候选不等于已推送。

> 2026-10-15：框架 **0.19.2** 文档补丁：模板保存与 Bump 必须通过项目中心，禁止直接修改快照及 metadata 代替正式操作。模板、运行时代码、公共技能及依赖不变。见[0.19.2 发布说明](release-0.19.2.md)。


> 2026-10-15：框架 **0.19.1** 交付 visual-novel **0.20.1** 图片分类与统一导入技能，一次确认新增与旧图更新。8 项隔离回归、浏览器确认流程及模板实际 hash/谱系通过；真实素材、消费更新及发行构建未验证。见[0.19.1 发布说明](release-0.19.1.md)。


> 2026-10-15：框架 **0.19.0** 交付 platformer-2d **0.4.1** 的通用攻击模板1、战斗/生命/恢复、工具与攻击 Skill；其余模板内容版本不变，兼容声明统一 0.19.0。编译及模板实际 hash/谱系确认，发布定向回归 2/2 通过。T03 剩余延期真实项目，消费迁移及发行构建未验证。见[0.19.0 发布说明](release-0.19.0.md)。

> 2026-10-13：框架 **0.18.0** 交付 base **0.8.3**、source3d-2p5d **0.5.0**、visual-novel **0.20.0**、platformer-2d **0.3.1**，兼容声明统一 0.18.0。R12.7 与平台网格封存完成；编译、相关回归、正式/白盒流程及模板谱系通过。消费迁移与发行构建待验证。详见[0.18.0 发布说明](release-0.18.0.md)。下文保留各日期的历史语义。

> 2026-10-01：当前框架 **0.17.5**，交付 **visual-novel 0.19.0** 指定节点测试存档与 ember-vn-generate-save。默认变量可调整，特殊节点回退前置普通节点；Unity 编译及 44/44 项回归通过。消费项目跨模板 minor 迁移与实机验收待完成，见 [0.17.5 发布说明](release-0.17.5.md)。

> 2026-10-01：当前框架 **0.17.4**，交付 **visual-novel 0.18.3** 只读导航修复。本轮图编辑器与真实 Play Mode 导航回归 19/19 通过，模板正式保存和封存、实际 hash 与谱系校验通过。消费端更新仍待验收，见 [0.17.4 发布说明](release-0.17.4.md)。

> 2026-09-30：当前框架 **0.17.3**，交付 **visual-novel 0.18.2** 跳转/接收点选择关联标记及概览标色。图编辑器本轮 16/16 通过；MCP 查询超时，手动编译及视觉/消费验收待完成。见 [0.17.3 发布说明](release-0.17.3.md)。

> 2026-09-30：当前框架 **0.17.2**，修复技能文件头编码校验，交付 **visual-novel 0.18.1** 的成对跳转与复合流程。base 0.7.0 / source3d-2p5d 0.4.0、兼容声明 0.17.0 和第三方依赖不变。跨模板 minor 须保护定制后迁移，见 [0.17.2 发布说明](release-0.17.2.md)。

> 2026-09-29：当前框架 **0.17.1**，新增通用字体接入技能 ember-add-font，公共技能共 11 项。模板、运行时代码与第三方依赖沿用 0.17.0；本次仅技能与发布资料更新。见 [0.17.1 发布说明](release-0.17.1.md)。

> 2026-09-29：当前框架 **0.17.0**，发布通用字体皮肤、Odin 工作区整理与统一图片入口。visual-novel **0.17.3**；base 0.7.0 / source3d-2p5d 0.4.0 内容不变，兼容声明统一 0.17.0。Unity 编译及 16 项字体/多语言回归通过；旧小说项目需迁移同 GUID 字体。见 [0.17.0 发布说明](release-0.17.0.md)。

> 2026-09-28：当前框架 **0.16.0**，发布 Odin 图片资源管理、分组文件夹与事务导入。visual-novel **0.16.0**，base 0.7.0 / source3d-2p5d 0.4.0 内容不变；兼容声明统一 0.16.0。34 项表编辑器回归通过。迁移边界见 [0.16.0 发布说明](release-0.16.0.md)。

> 2026-09-28：当前框架 **0.15.1**，增强大量本地修改下的模板恢复技能。模板沿用 0.15.0 发布；验证与安装步骤见 [0.15.1 发布说明](release-0.15.1.md)。

> 2026-09-28：当前框架 **0.15.0**，通用多语言中心与小说立绘管理已交付；196 项相关 EditMode 回归通过。模板为 base 0.7.0、source3d-2p5d 0.4.0、visual-novel 0.15.0，兼容声明统一 0.15.0。迁移与验证边界见 [0.15.0 发布说明](release-0.15.0.md)。以下旧版验收记录保留历史语义。

> 2026-09-24：框架 **0.14.10 / visual-novel 0.9.0** 发布剧情整数运算、可存档随机事件、动态文字绑定与逻辑导入审计。70 项相关回归和最终 19 项专项通过（部分重叠）；跨 minor 迁移须保护定制内容。见 [0.14.10 发布说明](release-0.14.10.md)。

> 2026-09-24：框架 **0.14.9 / visual-novel 0.8.0** 发布章节卡渐隐、可定制 UI、二级步骤和三项剧情技能更新。177 项相关回归通过；跨 minor 迁移须保护项目定制。见 [0.14.9 发布说明](release-0.14.9.md)。

> 核对日期：2026-09-17。实现以当前工作区与发布 tag 为准；消费项目验收单独记录。
> 2026-09-07 模板分支与场景语义同步批次已由用户确认通过 Unity 编译、相关 EditMode、真实 UnityYAMLMerge 和手工 O/N/C 验收；未列明的 PlayMode、消费项目与整体发布项仍按未验证处理。

## 历史交付与验收记录

0.13.2 在 UPM Manager 的可选包列表增加 Unity MCP，支持状态检测、官方固定提交安装与复制地址；安装后另行配置连接。静态检查通过；Unity 编译、新增 EditMode 回归和消费端安装尚未验证。见 [0.13.2 发布说明](release-0.13.2.md)。

0.13.1 在原有 EUI 技能之外新增 8 个可安装技能，共 9 个；补齐独立参考资料、项目规则适配和依赖包只读保护。文档审计脚本隔离回归通过；Unity 面板安装尚未实测。见 [0.13.1 发布说明](release-0.13.1.md)。

0.13.0 增加 UPM Manager 独立 AI Skill 更新、框架维护的 EUI 技能及公开重新生成 API，并修复 EUIBinding 的 Player 编辑器引用。静态检查通过；Unity 编译、EditMode、实际技能安装与 UnityFarm 打包仍待验证。见 [0.13.0 发布说明](release-0.13.0.md)。

0.12.11 增强可选第三方包安装状态，显示实际版本与来源，兼容直接导入插件；提供固定版本安装、刷新与复制地址按钮，安装前重查以防重复安装。安装标签与静态检查已核对；Unity 编译、8 个新增 EditMode 案例与实际安装待验证。见 [0.12.11 发布说明](release-0.12.11.md)。

0.12.10 为 UPM 管理器增加可升级版本的更新内容，默认展开最新版本；通过现有 Git 凭据异步读取固定标签的 CHANGELOG，支持缓存、超时、重试和原文入口。远端中文日志读取已验证；Unity 编译、5 个新增 EditMode 案例与消费交互待验证。见 [0.12.10 发布说明](release-0.12.10.md)。

0.12.9 修复快速打开场景在刷新后依赖 SO Inspector 更新名称缓存的问题。按绑定资产的路径解析场景，刷新保留选择并在切换前校验全部所选场景。新增 4 个 EditMode 回归；Unity MCP 不可用，编译、测试与消费端交互未验证。模板、字体和第三方依赖不变。见 [0.12.9 发布说明](release-0.12.9.md)。

0.12.8 为共享钉钉进步体接入 Noto Sans Symbols 2 后备字体，补齐 ▶ 等符号；原版 TTF 与 OFL 许可证随包交付。用户确认 Unity 编译无报错；本会话没有独立 MCP 验证，新增 PlayMode 与消费端混排渲染待验收。模板和第三方依赖不变。见 [0.12.8 发布说明](release-0.12.8.md)。

0.12.7 发布引导步骤编辑器、模块菜单开关和原生 EntityId 回调，并修复 UI 开发中心保存后 Layout/Repaint 控件数量不一致。交付 base 0.6.3 与 source3d-2p5d 0.3.5，两个 GuideModule 均关闭；静态完整性检查通过，Unity 编译和 5 个新增案例待验证。见 [0.12.7 发布说明](release-0.12.7.md)。

0.12.6 增加 EUI 中文用途、清理与删除列表用途显示及基础 UI 删除保护，交付用户已保存封存的 base 0.6.1 与 source3d-2p5d 0.3.3。内容 Hash 与父快照一致；Unity 编译、4 个新增 EditMode 案例及交互验收待完成。详见 [0.12.6 发布说明](release-0.12.6.md)。

0.12.5 将 UPM 检查更新改为非阻塞查询，增加循环进度、耗时、取消与 60 秒超时，并增加五项可选第三方包体检、修复升级完成提示清空新查询结果。Unity MCP 不可用，Unity 编译、6 个新增 EditMode 测试与面板交互验收待手动完成。详见 [0.12.5 发布说明](release-0.12.5.md)。

0.12.4 启用共享钉钉 SDF 多图集，并补充单张溢出、材质/子网格、SceneUI 显隐与池复用的 PlayMode 测试。静态检查通过；Unity MCP 不可用，修正首次测试编译错误后尚未取得编译和运行结果。详见 [0.12.4 发布说明](release-0.12.4.md)。

0.12.3 修复两份共享 TTF 的 Git 换行损坏，增加长度/SHA256、字体结构与干净检出回归；Unity MCP 不可用，编译和运行验收未完成，见 [0.12.3 发布说明](release-0.12.3.md)。

0.12.2 修复 Table 生成脚本与导入器 BOM 冲突及接线编码误判，新增 10 个 Editor 案例；用户已确认修复后的框架项目测试通过。该结论不是本会话 MCP 验证，未提供本轮 XML 或精确案例数。升级与消费回归步骤见 [0.12.2 发布说明](release-0.12.2.md)。

| 对象 | 0.13.2 时的值（历史） | 证据 |
|---|---|---|
| Unity | 6000.5.4f1 | `ProjectSettings/ProjectVersion.txt` |
| 框架包 | 已发布 `0.13.2` | Unity MCP 按需安装入口 |
| 发布状态 | `v0.13.2` | 静态检查通过；Unity 编译、新增 EditMode 回归与消费端安装待确认 |
| 根模板 | `base 0.6.3 / stable` | 内容与封存 Hash 均为 `d822aa4b70ceedad14bac56c1989303b`；内容不变，框架兼容声明推进到 `0.13.0` |
| 派生模板 | `source3d-2p5d 0.3.5 / preview` | 父基线 `base 0.6.3`，ParentSnapshot 与父 Hash 一致；内容不变，框架兼容声明推进到 `0.13.0` |
| 模板开发副本 | `source3d-2p5d 0.3.5` | `Assets/Editor/EmberEditingTemplate.json` 记录 Hash 与当前模板一致，不代表消费项目验收通过 |

0.11.5 新增随包的 UnityFarm 改动回流规则，明确项目、框架、模板及两者联动的判定、版本和消费流程；根 `AGENTS.md` 与 `CLAUDE.md` 提供强制阅读入口。模板 Assets 未改变，继续保留 0.11.4 的稳定 GUID、冲突预检与完整重新部署能力。
Rainbow 两包、Console Pro、InputDeviceDetector、Feel 统一纳入私有第三方仓库交付；前四包已核对镜像一致，Feel v5.4 已备好 5.4.0 UPM 封装，尚未切换安装或验收。依赖自动同步仍待实现。
随包 `Dependencies~` 已提供 56 项直接依赖的可移植 manifest 和 0.13.2 正式发布声明；完整 manifest 的第三方基线仍为 `ember-v0.11.1`。可选安装按钮改用各包独立标签（Feel 除外），Unity MCP 使用官方仓库固定提交，所有按钮地址单独记入发布声明。消费端框架升级必须通过 Ember/UPM Manager；第三方依赖按实际需要点击安装，详见 [0.12.11 发布说明](release-0.12.11.md)。
部署记录和开发编辑记录用途不同，不能根据 `EmberDeployedTemplates.json` 的旧 base 记录推断当前编辑的是 base。

## 已有能力

框架通过一个 `Packages/com.ember` 包交付，内部用 asmdef 划分职责。业务通过
“框架基础 + 必备 Managers + 按需选装 Modules”组成游戏。

| 子系统 | 当前实现 | 维护入口 |
|---|---|---|
| Core | 启动、状态机、Manager 发现、Module 阶段生命周期、统一 Update、时间和 Timer | [Core](../../Packages/com.ember/Documentation~/core/README.md)、[启动时序](ember-boot-sequence.md) |
| Basic / Extensions | 集合池、数据结构、STTask、JSON、存储、日志、通用扩展 | [API 速查](ember-api-reference.md)、[日志](ember-debug.md) |
| Resource | Provider、资源/文件 Handle、去重加载槽；默认 Resources 后端 | [Resource](../../Packages/com.ember/Documentation~/resource/README.md) |
| UI / UIExtension | EUIManager + EUIViewEngine、Page/Item、Binding、遮罩、过渡、SafeArea、开发中心 | [UI 使用](../user/UI开发参考.md)、[EUI API](eui-reference.md) |
| Scene | 经 Resource 加载场景、状态机场景桥接、Loading 拦截 | [Scene](../../Packages/com.ember/Documentation~/scene/README.md) |
| Audio | BGM / SFX、Mixer、临时音效 AudioSource | [Audio](../../Packages/com.ember/Documentation~/audio/README.md) |
| Camera / Input | 相机注册与霸占栈、InputAction 读取、重绑定契约 | [Camera](../../Packages/com.ember/Documentation~/camera/README.md)、[Input](../../Packages/com.ember/Documentation~/input/README.md) |
| SceneUI | 普通 Engine、业务 Module 基类、EUI Item 宿主、投影/显隐/池化/诊断 | [设计](scene-ui-module-design.md)、[使用](../../Packages/com.ember/Documentation~/scene-ui/README.md) |
| Table | 不可变 Row、CSV/TSV 校验、ETBL V1、强类型 Binding/Catalog、事务 Engine 与 ModuleBase；Editor 声明/数据浏览、代码提示和单表导出 | [使用](../../Packages/com.ember/Table/Documentation~/table/README.md)、[方案](table-system-development-plan.md) |
| 2.5D 业务示例 | Gameplay 输入门控、WASD、世界锚点拖动、缩放、连续区域边界 | [PlayerControl](../../Packages/com.ember/Templates~/source3d-2p5d/Assets/Game/Documentation/source3d-2p5d/player-control-module.md) |
| 模板与编辑器 | 项目中心、schema v2、父子三方同步、场景语义合并、事务回滚、消费端完整模板部署 | [模板体系](template-upgrade-system.md)、[包维护](upm-migration-plan.md) |

`InitState` 先发现并构造启用 Module，再启动全部 Manager，最后激活 Global。
Gameplay 的进入/退出驱动 Gameplay Phase。Main 或自定义 Phase 仍需业务状态显式接线。
禁用或尚未装配的 Module 不能通过 `.Instance` 偷偷创建，业务查询使用 Collector。

## 待办与历史验证缺口

下表带版本号的条目保留当时未完成的验证范围，不要求消费项目回退到旧版本，也不代表本轮重跑或重新确认了该缺口。实际继续时先核对当前实现与后续验收记录，再选择目标版本和必要测试。平台 R12 的剩余工作以[交付记录](platformer-delivery.md)为准。

0.13.2：手动触发 Unity 编译并执行 Unity MCP 安装地址回归；在消费端验证未安装时安装、已安装保护、安装后状态刷新及后续连接配置。

| 优先级 | 事项 | 当前边界 |
|---|---|---|
| P0 | 9 技能消费端验收 | 通过 UPM Manager 选择 v0.13.1，逐项验证首次安装、更新与项目本地修改保护 |
| P0 | AI Skill 与 EUI 0.13.0 验收 | 手动编译、运行新增 EditMode；验证技能检查/安装/本地修改保护，以及 UnityFarm Player 构建 |
| P0 | UPM 可选包 0.12.11 验收 | 手动编译并执行 8 个新增 EditMode 案例；验证实际安装、自动刷新及已有插件保护 |
| P0 | UPM 更新内容 0.12.10 验收 | 手动编译并执行 5 个新增 EditMode 案例；验证版本说明展开、加载失败重试和升级按钮可用 |
| P0 | 快速场景打开器 0.12.9 验收 | 手动编译并验证刷新后直接打开、主场景与叠加场景选择；执行新增 4 个 EditMode 案例 |
| P0 | UnityFarm 0.12.8 字体验收 | 通过 Ember/UPM Manager 升级，确认后备字体与 ▶ 混排显示；新增符号 PlayMode 与既有容量/材质/SceneUI 回归仍待执行 |
| P1 | 消费端模板升级向导（P-B） | 已有所有权标记，尚无把新模板安全合并进已有用户工程的完整向导；父子模板同步不等于该能力 |
| P1 | 新消费项目完整回归 | 使用 `v0.12.1` 验证首次部署、模板替换部署、GUID 冲突阻断、场景引用和 Play 链路；不阻塞 UnityFarm 按既定 UPM 流程升级 |
| P1 | Preview 模板生命周期（P-C） | 第二模板已存在；转 stable、deprecated 和消费项目完整演练仍需验收 |
| P1 | Audio 多分类与池化 | [Audio 升级方案](audio-upgrade-plan.md) 尚未实施 |
| P1 | Resources 后端真正异步 | 当前 `Resources.Load<T>` 为同步回调包装；Handle 不意味着后台异步或引用计数缓存 |
| P1 | 输入重绑定实现 | 仅有 `IEmberInputRebindingService` 契约，交互监听、Overrides 持久化由后续服务接入 |
| P2 | GM ScrollRect 布局复测 | 历史记录中 Viewport 尺寸异常；见 [绑定回归第 6.4 节](uiextension-test-plan.md)，不能把隐藏节点视为修复 |
| P2 | 通用预制体池、DataSaver 异步 API | SceneUI 已有专用 View 池；通用 GameObject 池与旧 DataSaver 异步扩展需分别设计，不能把已有 PlayerData 异步存档服务当成这些 API 已完成 |
| P2 | UI 高级能力 | 通用虚拟列表、Tab/挂件资源生命周期、可等待的页面打开 API、按模块拆分页面注册表；按真实需求推进 |
| P2 | UI 编辑器增强 | 对尚未激活的 Preview / Bake / Validation 等工具逐项评估，不再按旧迁移文件总数估算完成度 |
| P2 | 公开分发前的依赖解耦 | 当前 Odin 仍是硬程序集依赖；无 Odin 变体或条件编译方案尚未实施，保留原 UPM 方案中的此项后续工作 |
| P2 | GM 与引导增强 | GM 快捷操作；Guide 正式美术、状态机测试、更多业务条件；见 [Guide](../../Packages/com.ember/Templates~/base/Assets/Game/Documentation/base/guide-module-design.md) |
| 远期 | 网络与其他后端 | 联网状态同步、YooAsset/Addressables Provider、Wwise；逐项按需求评估。游戏流程图、层级 FSM 蓝图和有限条件编辑已有实现，不能再整体列为未实现 |
| 预案 | 独立升级器 | [独立升级器方案](independent-updater-package-plan.md) 保留，当前仍使用包内 UPMManager |

UI 的 SubPage 排序、分帧操作预算、挂起操作、CanvasScaler 适配、预加载、加载计时、Profiler、
订阅追踪、FullScreenPopup、视图显隐、Loading 预制体和过渡动画已有代码，不再作为“从零实现”的待办。
一般页面的预加载不等于资源引用计数缓存；高级列表、资源后端和池化仍需分别验收。

通用条件表达式、图片资源管理、多语言中心及平台模板已形成各自实现和明确边界，见对应正式文档；不能把有限实现扩张为任意可视化逻辑编程或所有素材工作流已完成。后续需求候选保留功能解锁、任务系统及当前模板之外的玩法组合。
不直接迁入 Burner 的服务器鉴权、加密协议、内部反射补丁、自研 Tween 或整套重型控件包装。

## 验证与历史

- 当前回归入口：[框架验收清单](framework-test-checklist.md)、[编辑器检查](editor-tools-test-checklist.md)、[绑定回归](uiextension-test-plan.md)。
- 2026-09-07 已完成模板分支与场景语义同步专项验收：相关 EditMode、真实 UnityYAMLMerge、非冲突与真实冲突 O/N/C 手工流程均通过；非冲突合并后派生封存为 `source3d-2p5d 0.2.5`、父基线 `base 0.5.4`。收口时根模板已继续封存为 `base 0.5.5`，派生尚未推进父指针。
- C# / asmdef / 场景 / 资源变更遵循 [CLAUDE.md](../../CLAUDE.md) 的 Unity MCP 编译规范；MCP 不可用时记录未验证并由用户手动编译，不改用 dotnet 或 BatchMode。
- 版本历史保留在 [CHANGELOG](../../Packages/com.ember/CHANGELOG.md) 与 Git。本文只维护当前状态和未完成工作，避免历史阶段表与现状互相冲突。

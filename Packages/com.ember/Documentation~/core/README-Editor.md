# 框架编辑器工具

| 目录 | 说明 |
|---|---|
| [Core/Editor](../../Core/Editor/README.md) | 项目中心、模板开发、场景映射、Build Settings 与 Play 场景管理 |
| [FrameworkTools/Editor](../../FrameworkTools/Editor) | 快速场景打开、Toolbar、Odin 集成检查 |
| [Basic/Editor](../../Basic/Editor) | 日志配置、资源批处理、编码检查等通用工具 |
| [UIExtension/Editor](../../UIExtension/Editor) | UI 开发中心、绑定生成、预制体维护与模块目录模板 |
| [SceneUI/Editor](../../SceneUI/Editor) | 运行时 SceneUI 诊断 |
| [UPMManager/Editor](../../UPMManager/Editor) | 前置依赖检测、可选第三方包安装、框架升级与公共 AI Skill 更新 |
| [RuntimeBlueprint/Editor](../../RuntimeBlueprint/Editor) | 内置运行蓝图，无需单独安装 |
| [LevelAuthoring/Editor](../../LevelAuthoring/Editor) | 关卡制作、工作区布局管理与[正常 Play 中接入游戏](../manual/level-attached-game.md) |

### 编辑器入口

Ember 顶栏的常用入口如下，具体可见性取决于活动模板、模块和扩展开关。

1. 跳转到 FrameworkScene（Ctrl/Cmd + Shift + F）、快速打开场景
2. UPM Manager
3. 项目中心、UI 开发中心、配置表中心、多语言中心
4. 场景工具、UI 工具、资源工具、数据工具
5. 构建与发布、调试与诊断、工程维护

有正式活动模板且核心扩展已启用时，可从 `Ember/运行蓝图` 打开运行蓝图。状态机专用视图另见 [FSM 蓝图入口条件](../manual/fsm-blueprint-access.md)。支持关卡制作的项目可通过 `Ember/场景工具/关卡制作/切换关卡工作区` 切换布局。

旧工程更新菜单路径只需升级包并等待编译和域重载。框架在编辑器内适配已知的旧模板注册，不重写项目脚本，不需要重新部署。项目脚本若通过 `EditorApplication.ExecuteMenuItem` 硬编码旧路径，请按下表更新，或直接调用相应工具的公开方法。

| 原 Ember 下的路径 | 新路径 |
| --- | --- |
| UI/UI 开发中心 | Ember/UI 开发中心 |
| UI 其他工具（含通用多语言检查和刷新） | Ember/UI 工具/原工具名 |
| 场景、通用 Level 工具 | Ember/场景工具/原工具名 |
| 资源、存档 | 分别在 Ember/资源工具、Ember/数据工具 |
| Build、Diagnostics 与 FSM、维护 | 分别在 Ember/构建与发布、Ember/调试与诊断、Ember/工程维护 |
| HiddenObject、引导、LaneDefense、Player、模板关卡工具和视觉小说 | 正式活动模板显示名/原工具名，例如 寻物游戏/引导编辑器 |

模板专属入口按正式身份、父链和模块条件显示。多语言绑定检查和预览重装统一归 Ember/UI 工具。旧版视觉小说的检查和重刷回调由通用命令附加执行，已订阅的同一回调不重复执行，小说顶栏不重复显示。未声明专属工具的模板没有空菜单。自定义工具沿用原注册。若新路径被占用，模板条件菜单保留在旧路径，解除占用后自动迁移。遇到已占用的新路径、静态声明冲突或旧回调不匹配时，检查 Console 中的菜单同步警告。Unity 无法提供动态入口的原始委托，请避免在项目中抢注旧版的完全相同路径。恢复原包并重载可回退菜单映射。详见[工具归属](../maintenance/tool-placement.md)。

项目配置仍写入 `Assets/Ember/Editor/SOs` 和 `Assets/Resources`，不写入只读的安装包。
具体文件、模板接口和配置路径见 [Core.Editor 说明](../../Core/Editor/README.md)。

### 在运行蓝图中诊断一次异常

1. 确认项目有正式活动模板且 [核心扩展](../manual/composable-extensions.md) 可用。进入 Play，打开 `Ember/运行蓝图`，点「运行诊断」。无有效身份时菜单隐藏。诊断只读，不会替你重试、取消请求或释放对象。
2. 先核对顶部的启动代和快照状态。启动失败时快照可能离线，仍可在「启动与退出」按类型名查本轮历史。记录按新到旧排列，时间从本轮启动起算。停止 Play、域重载或换代后请重新复现。
3. 查请求或性能时，先点「开启明细采集」，再触发问题。用对象名、事件键或请求号筛选。记录有缺口或被覆盖时，缩短复现区间再采一次。缺少早期记录时无法断定操作从未发生。
4. 记录所需的请求号、阶段、错误和耗时，再点「停止并清除明细」。返回蓝图或隐藏窗口也会结束本次明细采集。启动历史独立保留，每类历史最多保留最近 256 条。

| 页签 | 如何判断 |
| --- | --- |
| 启动与退出 | 查首个 `InitFailed` 的类型和原因，再按时间核对回滚和逆序销毁。发现次数统计 `GetTypes` 尝试，包含重试。 |
| 生命周期 | 核对当前状态、活动模块、退出原因及所有者退出进度。分别看编辑器暂停、时间倍率和业务暂停来源。来源未知时不能据倍率判定用户暂停。 |
| 事件 | 同键跨签名合计。对比打开前、关闭后和再次打开后的订阅数，结合预期生命周期判断残留。延迟出队包含无订阅和异常情况，另查派发和异常。 |
| 资源 | 先筛路径，再按后端编号找关联句柄。异步 Resources 同一批次中，A 取消后 B 仍能等待并完成。分别检查两个句柄的释放记录。最后一个等待者离开也不能证明原生操作已停止。 |
| 页面与遮幕 | 对照待加载请求、页面栈和缓存。预加载进入缓存不代表已打开，关闭后留在缓存也可能符合策略。再看[遮幕所有权](../ui/loading-sessions.md)。 |
| 性能 | 对比相同操作和相近样本数下的均值、峰值。事件队列、更新管理器和当前状态的主线程分段含嵌套工作，不能相加当作整帧耗时。`GC.Alloc` 按主线程分配次数计，无法据此推算字节数。计数器不可用时只参考耗时。 |
| 转场 | 按同一请求号串起准备、提交、清理和揭幕。若 `Completion` 成功后仍在等待展示所有者，到「页面与遮幕」核对外层持幕。待外层工作结束，回到原请求确认揭幕成功且可交互。揭幕失败时查外层错误。 |

**接入业务暂停来源**。由项目的 Editor 适配器引用 `Ember.RuntimeBlueprint.Editor`，在启动和每次暂停原因变化时，向 `Ember.RuntimeBlueprint.EmberSession.PublishPauseReasons(life, reasons)` 发布完整快照。`life` 使用本次操作所属的 `GameLauncher.CurrentLifetime`，仅在启动中或已就绪时发布。每条 `EmberPauseReason` 提供来源（`User`、`Internal` 或 `Unknown`）、所有者和原因码。传空数组表示已确认无暂停，传 `null` 清除来源。换代后需重新发布。未接入时面板显示未知。

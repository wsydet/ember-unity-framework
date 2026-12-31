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

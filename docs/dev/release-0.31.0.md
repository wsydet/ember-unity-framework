# Ember 0.31.0 发布说明

2026-12-11（Asia/Shanghai），基线 v0.30.4。本版是**框架 minor**：弹窗毛玻璃遮罩改成随面板过渡淡入淡出、时间源收口到「世界时间 / 逻辑时间 / 真实时间」三档，visual-novel 模板升到 0.23.9，八个模板的框架兼容声明统一到 0.31.0。正式发布身份以 origin/main 与 annotated `v0.31.0` 的 peeled commit 一致为准；候选准备不等于已提交或推送。

## 弹窗毛玻璃遮罩

- 遮罩透明度改走遮罩自身的 `CanvasGroup`，玻璃面 tint 只在配置时落一次完整值。此前靠改玻璃面 `color.a` 淡入，会把 shader 里「tint 与模糊底色的混合比例」一起改掉，模糊拖到后半段才突然出现。
- 新增可选接口 `IEUIBackdropBlurControl`（`BlurScale` 0~1）：模糊强度随淡变从 0 拉起，并逐帧强制重抓，画面是「逐渐虚化」而不是「清晰画面直接叠一张糊图」。未实现该接口的自定义 provider 退化为只淡透明度，不影响可用性。
- 时长取 `EUIManager.PopupMaskFadeDuration`（默认 0.18 秒）与页面进入/退出过渡时长的较大者；置 0 恢复即时显隐。**页面本身没有过渡动画时遮罩与面板同帧硬切**，不再出现「面板先到、模糊后补」。
- 淡变跟随 `Time.timeScale`，GM 慢放可观察；遮罩刷新/重新显示保留当前不透明度。

## 时间源收口

`EmberTimeManager.DeltaTime` 改由 `unscaledDeltaTime × TimeScale` 计算（原来是 `Time.deltaTime × TimeScale`），逻辑时钟真正独立于 `UnityEngine.Time.timeScale`：

| 类型 | API | 谁控制 | 用途 |
| --- | --- | --- | --- |
| 世界时间 | `Time.deltaTime` | `Time.timeScale`（GM 慢放、顿帧、世界暂停） | 普通玩法、演出、剧情推进、粒子、动画、过场 |
| 逻辑时间 | `EmberTimeManager.Instance.DeltaTime` | `EmberTimeManager.TimeScale` / `Pause()` | 需要单独暂停、且不受世界暂停与顿帧影响的计时 |
| 真实时间 | `Time.unscaledDeltaTime` | — | 超时、下载、进度、UI 动画兜底 |

因此 GM 同时写两个 `TimeScale` 时（世界 0.2 / 逻辑 0.2）不再出现平方；顿帧只压 `Time.timeScale`，逻辑计时照常。`EmberTimerManager` 的 `useLogicTime` 随之真正不受世界暂停影响：`Time.timeScale = 0` 的世界暂停不再冻结逻辑定时器，需要跟世界一起停的系统请改用 `Time.deltaTime`。

规范与 Wiki：`Documentation~/maintenance/coding-conventions.md` 新增「时间源约定」，并新增 `Documentation~/core/time.md` 与 Core 导航、术语导航入口。

## 模板

| 模板 | 内容版本 | 兼容框架声明 | 父基线 | 封存内容 hash |
| --- | --- | --- | --- | --- |
| base | 0.13.7 | **0.31.0** | 根 | 7a107f0cf23dd148d5af8bdbcce6124d |
| ui-game | 0.3.8 | **0.31.0** | base 0.13.7 | 4317a586212ac43a84187eb90b3b3f3e |
| hidden-object | 0.1.6 | **0.31.0** | ui-game 0.3.8 | e0f3f45c8dfecd95eba0d5c28de1fc57 |
| lane-defense-2d | 0.2.6 | **0.31.0** | base 0.13.7 | cfa2cd78ac117e872ca9b85d447533ed |
| platformer-2d | 0.14.6 | **0.31.0** | base 0.13.7 | ba99e1431661f104f105762630ed2955 |
| source3d-2p5d | 0.7.8 | **0.31.0** | base 0.13.7 | b4fc4fa387b094a2bb02e978d8fc2087 |
| topdown-2d | 0.2.6 | **0.31.0** | base 0.13.7 | f5a110e7d38e710c202a4a45d1a0d443 |
| visual-novel | **0.23.9** | **0.31.0** | base 0.13.7 | 5a52117177d9be0df3f8b66db99b8963 |

visual-novel 0.23.9 的内容：阅读设置/阅读菜单/历史/存档四个弹窗接入 0.18s 渐入、0.15s 渐出；`NarrativeModule` 的会话 tick 由 `Time.unscaledDeltaTime` 改为 `Time.deltaTime`，逐字、等待、自动播放、粒子、震屏全部跟随世界时间；GM 时间面板改「世界 / 逻辑」文案；`Design.md`、`EffectConfiguration.md` 同步新模型。其余模板内容与封存 hash 不变，只更新兼容声明与父指针（`willChangeChildContent = false`，不新增内容版本）。

## 验证

- 编译：每批代码改动后经 Unity MCP `refresh_unity(scope=scripts, compile=request)` 编译并确认域重载；Console error 0。
- 相关 EditMode：`EUIBackdropMaskFadeEditTests`、`EUIBackdropLeaseEditTests`、`EUIBackdropPolicyEditTests` 共 16/16 通过（job `d43de0e696da4ead9e2dbf48ee19ed06`）。
- 遮罩 Play 探针：alpha 与 blur 0.010→1.000 同步（21 帧）；材质 `_Radius` 满值 2.1213、`SetBlur(0)` 后 0.0000。
- 时间源 Play 探针：GM 0.2 下 `unscaled=0.016415 / unity=0.003283 / logic=0.003283`（无平方）；顿帧（Unity 0、逻辑 0.2）下 `unity=0.000000 / logic=0.002777`。
- 未验证：消费项目升级与实机表现、完整 EditMode/PlayMode 全量、Player 构建；时间管理器目前没有现成自动化用例，以运行时数值探针作为证据。

## 内容版本与依赖

第三方依赖集、技能源与训练 bundle 沿用 0.30.4；完整清单见 `Dependencies~/release-0.31.0.json` 与 `manifest-0.31.0.json`。

## 消费项目影响

- **升级框架到 0.31.0 后**：所有模板的兼容声明为 0.31.0，项目中心会按新声明匹配；`EmberTimeManager.DeltaTime` 语义变化只影响使用逻辑时钟的系统（世界时间与 unscaled 不变）。
- **模板内容**：只有 visual-novel 有内容更新（0.23.9），其余模板升级只改声明与父指针，不会改写已部署工程的业务文件。
- **需要迁移时**：用项目中心补丁部署或按模板升级流程处理；本版不自动改写已部署项目。

# Ember 0.30.2 发布说明

2026-12-10（Asia/Shanghai），基线 v0.30.1。本版是**框架补丁**，只修复无人值守测试被原生场景保存弹窗阻塞的问题；模板内容（visual-novel 0.23.6）、模板版本、第三方依赖与技能 bundle 均不变。正式发布身份以 origin/main 与 annotated `v0.30.2` 的 peeled commit 一致为准；候选准备不等于已提交或推送。

## 测试进 Play Mode 被保存场景确认阻塞

现象：在 Test Runner 中运行会主动调用 `EnterPlayMode` 的 UI 用例时，`FrameworkSceneBootstrapper.SaveAndCleanScenes` 触发 `EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()`，弹出 Unity 原生“保存场景”确认；无人查看弹窗时整轮测试永久停住。

修复：`FrameworkSceneBootstrapper.IsTestRunActive()` 通过反射读取 Unity Test Framework 的 `TestRunnerApi.IsRunActive()`（语义为“是否存在 isRunning 的测试作业”），类型或方法不可用时安全回退为“非测试”。`SaveAndCleanScenes` 在识别到活动测试运行时直接返回：

- 不弹保存确认、不自动保存任何场景；
- 不关闭测试运行器或其他打开的场景；
- 从编辑器正常进入 Play 时流程保持原样，仍走原生保存确认与 FrameworkScene 清理。

新增回归 `FrameworkSceneBootstrapperEditTests.AutomatedTestRunIsRecognizedWithoutSceneSavePrompt`：在真实 Test Runner 运行中断言检测入口返回 true，防止后续改动重新引入弹窗。

## 内容版本与依赖

模板内容、版本、父基线与封存 hash 均沿用 0.30.1：visual-novel **0.23.6**（`3fa8ce37755a9faa6084c143d5a706ba`），其余七个模板与 v0.30.1 一致，兼容声明仍为 0.30.0。第三方依赖集与 0.30.1 相同，完整清单见 `Dependencies~/release-0.30.2.json` 与 `manifest-0.30.2.json`，仅框架自身 tag 变为 `v0.30.2`。

## 已验证范围与限制

编辑器基线 Unity 6000.5.4f1。通过 Unity MCP 显式请求 `refresh_unity(scope=scripts, compile=request)`，确认 `Ember.Core.Editor` 重建完成（MVID `f6907ce6-ed14-4d0f-87f0-3cfd0d51a3e9`）且回归类型已加载，Console error 0。

本轮定向 EditMode 作业 `edae49075a2f4d7584124d35dafb781b`：`FrameworkSceneBootstrapperEditTests` + `EUITransitionSingleBlockTests` **13/13 通过**、0 失败、0 跳过，3.13 秒；覆盖真实 `EnterPlayMode` 的 `ControlledClock_PausesCancelsReentersAndDisablesWithoutOldOwnerHidingNew` 与新增的自动化测试识别回归。测试后 Console error 0。

**未验证**：完整 EditMode/Play Mode 全量、消费项目部署与 Player 构建、真实无人值守跑批时长（仅验证检测入口与相关用例）。这些不因本候选准备而视为通过。

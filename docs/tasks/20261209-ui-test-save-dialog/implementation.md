# UI 测试保存场景弹窗阻断修复（已随 Ember 0.30.2 发布）

日期：2026-12-09（Asia/Shanghai）实施；2026-12-10 随框架 **0.30.2** 发布。实施轮只改测试阻断，不升版本、不改 CHANGELOG、不提交或发布；发布轮补包版本、CHANGELOG、发布说明与声明，模板内容与版本不变（visual-novel 0.23.6）。

## 现象与定位

UI 测试中有用例会在进入 Play Mode 时弹出 Unity 原生“保存场景”确认，无人查看时整轮测试停住。`Logs/Editor.log` 显示该确认来自 `FrameworkSceneBootstrapper:SaveAndCleanScenes`，调用链为 `UnityEngine.TestTools.EnterPlayMode -> OnPlayModeChanged(ExitingEditMode)`，对应代码 `Packages/com.ember/Core/Editor/FrameworkSceneBootstrapper.cs` 的 `EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()`。

测试运行器自己创建的 bootstrap 场景以及用例临时创建/销毁的对象可能保持 dirty；例如 `EUITransitionSingleBlockTests.ControlledClock...` 会主动 `EnterPlayMode`，`EUITransitionBlockPreviewTests` 也会在活动场景创建渲染对象。此时保存确认不属于作者编辑流程，而是测试运行器场景管理的副作用。

## 修复

`FrameworkSceneBootstrapper.IsTestRunActive()` 通过反射调用 Unity Test Framework 的 `TestRunnerApi.IsRunActive()`（语义为“是否存在 `isRunning` 的测试作业”），类型/方法不可用时安全回退为“非测试”。`SaveAndCleanScenes` 在识别到活动测试运行时直接返回：

- 不弹保存确认、不自动保存任何场景；
- 不关闭测试运行器或其他打开的场景；
- 正常从编辑器进入 Play 的流程保持原样，仍走原生保存确认与 FrameworkScene 清理。

新增 `FrameworkSceneBootstrapperEditTests.AutomatedTestRunIsRecognizedWithoutSceneSavePrompt`，在真实 Test Runner 运行中验证检测入口返回 true，防止后续回归重新引入弹窗。

## 验证

Unity 6000.5.4f1（`ember-unity-framework@dfae45d36eab59e6`）实际执行：

- 通过 Unity MCP `refresh_unity(scope=scripts, compile=request)` 主动请求编译；返回 `compile_started=true`，随后按规范等待 30 秒再查询 `mcpforunity://editor/state`，首次查询即恢复并确认编译与域重载完成，`ready_for_tools=true`；未重复提交编译请求。`Ember.Core.Editor` 新 MVID `f6907ce6-ed14-4d0f-87f0-3cfd0d51a3e9`，`IsTestRunActive` 已加载；`Ember.UI.Tests` 新 MVID `973de6d9-89a1-4283-b2f2-30075ada5b75`，新回归类型已加载。
- 作业 `3d355b194424464aa80078fbb90e3f36`：`EUITransitionSingleBlockTests` + `FrameworkSceneBootstrapperEditTests` 共 13/13 通过、0 失败、0 跳过，3.188 秒。含会真正 `EnterPlayMode` 的 `ControlledClock_PausesCancelsReentersAndDisablesWithoutOldOwnerHidingNew`，以及新增的自动化测试识别回归。
- 作业 `e5ed999843b44e7194bd4b434cd004d6`：`EUITransitionBlockPreviewTests` 5/5 通过、0 失败、0 跳过，1.223 秒。
- 测试后 Console error 0；编辑器非编译、非更新、非播放，活动场景恢复为 `Assets/Game/Scenes/FrameworkScene.unity`。

本轮只跑上述相关用例，没有运行全量 EditMode/PlayMode 或消费项目验证。


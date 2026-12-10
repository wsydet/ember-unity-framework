# Ember 0.30.3 发布说明

2026-12-10（Asia/Shanghai），基线 v0.30.2。本版是**框架补丁**，修复页面过渡层 Animator 解析不确定导致多个 Animator 页面内容层射线未恢复的问题；模板内容（visual-novel 0.23.6）、模板版本、第三方依赖与技能 bundle 均不变。正式发布身份以 origin/main 与 annotated `v0.30.3` 的 peeled commit 一致为准；候选准备不等于已提交或推送。

## 页面过渡层 Animator 解析改为优先带 CanvasGroup 的 Animator

现象：阅读页等页面打开后，只有根层级全屏“推进”按钮能用，菜单、设置、历史、自动、快进、速度、存档等控件全部无响应，也没有异常日志。把选项模板实例移到内容容器之后，问题立即消失。

根因：`EUIPage.ResolveAnimator()` 旧实现先取根节点 Animator，再 `GetComponentInChildren<Animator>(true)`，完全不看 CanvasGroup；`GetTransitionCanvasGroup()`、`PrepareShowTransition()`、`CompleteShow()` 只恢复这个 Animator 所在 GameObject 的 CanvasGroup。若层级中更靠前的 Animator（例如选项条目上的按钮动画 Animator）没有 CanvasGroup，恢复逻辑整段 no-op，内容容器 `Animator` 的 `blocksRaycasts: 0` 永远保持，整层控件不接收射线；同时转场会退回根 CanvasGroup，整页连不透明底板一起淡。

修复：`ResolveAnimator()` 改为按层级顺序（自身优先、深度优先，与 `GetComponentInChildren` 顺序一致）取第一个自身 GameObject 带 CanvasGroup 的 Animator；`GetTransitionCanvasGroup()`、`PrepareShowTransition()`、`CompleteShow()` 共用同一份按页面实例缓存的解析结果。没有任何 Animator 带 CanvasGroup 时保持旧语义（根 Animator 优先、否则层级首个 Animator，过渡显隐回退根 CanvasGroup），并在编辑器/开发日志输出一次明确 Warning。不新增 prefab 约定，公开 API、`shouldBlockRaycasts` 语义和 5 秒转场超时兜底不变。

## 验证

- 编译：Unity 6000.5.4f1，通过 Unity MCP 执行 `AssetDatabase.Refresh()` 后显式 `CompilationPipeline.RequestScriptCompilation()`；`EditorUtility.scriptCompilationFailed == false`，测试类型已加载，Console error 0。
- 新增 `Ember.UI.Tests.EUIPageAnimatorResolutionTests`：5/5 通过（job `9ad5b71d605f406b9e335222e151eaa8`，0.37 秒），覆盖内容容器在无关 Animator 之前/之后的 `CompleteShow` 恢复、仅无 CanvasGroup Animator 的回退，以及 `GetTransitionCanvasGroup` 返回内容容器组。
- 原有相关回归 `EUIDevelopmentCenterEditTests`：7/7 通过（job `9ff2e56b88004b8498bb0d423e6db463`，0.42 秒）。
- 页面样例冒烟（编辑器内 `CompleteShow` / `OnPause` / `OnResume` / `CompleteHide`）：`EUISoftGlassStandardPage`、`EUIStandardPopupPage`、`EUILoadingPage`、`EUIStandardPage` 的 `Animator` 内容组在 show 后均为 `blocksRaycasts/interactable=true`，pause/hide 后根组正确关闭；Console error 0。
- 真实 `EUINovelReaderPage.prefab` 模拟：在根节点第 0 位插入一个无 CanvasGroup 的 `ButtonMotion` Animator，`CompleteShow` 后内容组恢复 `true/true`，preset 模式下 `GetTransitionCanvasGroup` 返回内容组而非根组。
- 已知既有失败（与本补丁无关）：`Game.Narrative.Tests.NovelReaderBackdropTests` 3/4 通过；失败项 `ReaderPageKeepsAnOpaqueFullScreenBackdropUnderTheBackgroundLayer` 硬断言 `Backdrop` 为根节点第 0 个子节点，而当前 prefab 第 0 个是 `Viewport`（`Backdrop` 索引 1）。本轮未修改任何 prefab。

**未验证**：完整 EditMode/Play Mode 全量、Call Me Heartless 消费项目实机点击、消费项目升级、Player 构建。以上不因本候选准备而视为通过。

## 内容版本与依赖

模板内容、版本、父基线与封存 hash 均沿用 0.30.2：visual-novel **0.23.6**（`3fa8ce37755a9faa6084c143d5a706ba`），其余七个模板与 v0.30.2 一致，兼容声明仍为 0.30.0。第三方依赖集与 0.30.2 相同，完整清单见 `Dependencies~/release-0.30.3.json` 与 `manifest-0.30.3.json`，仅框架自身 tag 变为 `v0.30.3`。

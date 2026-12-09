# Ember 0.30.0 发布收尾与测试基建修复

2026-12-09。工作区为未发布 com.ember 0.30.0 候选（package.json 已是 0.30.0，CHANGELOG 原为 Unreleased，`docs/dev` 无 release-0.30.0.md，最近发布 tag 为 v0.29.1）。

## 范围

本记录承接四个既有任务（art-ui-atlas、font-patch、patch-projection、editmode-repair）的发布前收尾：版本定档 0.30.0、发布资料、测试门禁与提交/发布。不改变各任务的实现结论，不重做模板封存。

## 发现

首次全量 EditMode 运行（1585 项）出现 42 项失败，全部为 `EmberExtensionTestScope.WaitForIdle` 的 `TimeoutException：compiling=True`；随后单独运行四个受影响组，FSM 130/130、LevelAuthoring 53/53、BuildPipeline 49/49、UI 813 通过 +1 跳过，均无失败。说明失败取决于运行顺序，而非对应用例本身。

按类二分定位：`EmberBuildProfilePersistenceTests`（12 项）先运行即稳定复现 21 项 LevelAuthoring 失败，其余 BuildPipeline 夹具不触发。

根因：全局脚本宏非空（`DOTWEEN;ODIN_INSPECTOR;…`），而 `BuildProfile.CreateBuildProfile` 新建的 Profile 宏为空。测试激活该 Profile 再切回，等于两次修改编译宏，各请求一次脚本重编译；测试运行期间该编译被推迟、不会结束，`EditorApplication.isCompiling` 长时间为 true。产品侧的空闲门禁因此正确拒绝写入，`WaitForIdle` 也永远等不到 idle。

## 修复（测试基建，产品行为不变）

1. `EmberExtensionTestScope.WaitForIdle` 只等待资产导入与播放切换，不再把 `isCompiling` 当作前置条件；超时消息仍报告 compiling 实际值。
2. `EmberExtensionTestScope.Write` 新增测试用配置写入；`EmberFsmExtensionDraftTests` 与 `EmberRoomGraphTests` 改用它，不再走面向用户的 `EmberExtensionProject.Save` 空闲门禁。
3. `EmberExtensionProject.Require` 与 `EmberTerrainCacheLifecycle.RestoreLoadedTilemaps` 增加 `UNITY_INCLUDE_TESTS` 下的测试豁免：测试作用域存活期间（`TestAllowsBusyWrites`）或测试显式置位（`TestIgnoreBusy`）时，允许在编译/导入中继续写入与恢复。用户编辑路径与产品门禁保持原样。

## 验证

- 编译：每批改动后通过 Unity MCP `refresh_unity(scope=scripts, compile=request)` 请求编译，确认程序集重建与 MVID 变化（Ember.Core.Editor 依次 b69798a1→f928b196→9feb9891→f9b7faa2→6e775784→4f532eaf），Console 非 MCP 错误 0。
- 分组：FSM 130/130；LevelAuthoring 53/53；BuildPipeline 49/49；UI 814 项（813 通过、1 跳过：symlink 权限 Win32 1314，既有环境限制）。
- 组合回归：BuildPipeline + FSM + LevelAuthoring = 232/232；BuildProfile 夹具 + 五个 LevelAuthoring 类 = 65/65。
- 最终全量：见下方"最终门禁"。

## 最终门禁（按程序集验收）

单轮连续全量三次都在 1239/1585 处结束为 `Job orphaned after domain reload`：`EmberBuildProfilePersistenceTests` 会修改活动 Build Profile 的脚本宏，Unity 必须重编译并重载域，测试框架按设计中止整轮。经确认改为按程序集验收，覆盖全部 EditMode 用例：

| 分组 | 结果 |
| --- | --- |
| Ember.UI.Tests | 814（813 通过、1 跳过） |
| Ember.Core.Fsm.Tests | 130/130 |
| Ember.LevelAuthoring.Tests | 53/53 |
| Ember.BuildPipeline.Editor.Tests | 49/49 |
| 其余包内 10 个程序集 | 424/424 |
| 工程 Assets 下 9 个程序集 | 115/115 |
| 合计 | 1585 项、0 失败、1 跳过 |

跳过项为 `EmberTemplateFileSystemEditTests.Owned_LinksAreRejectedWithoutFollowingTargets("file")`（Windows 无 symlink 创建权限，Win32 1314），是既有环境限制。UI 组曾在满载下一项 `ControlledClock_…` 触发 180 秒 `UnityTest` 超时，单独运行 1.2 秒通过，重跑整组后 813 通过、0 失败。

测试过程中产生的 7 个 `Assets/__EmberFsmExtensionDraft_*` 与 1 个 `Assets/EmberLS-*` 残留目录（用例中途被中断时 finally 未执行）已用 Unity `AssetDatabase.DeleteAsset` 清理，`git status` 不再有残留条目。

## 发布资料

- `Packages/com.ember/CHANGELOG.md` 0.30.0 定档 2026-12-09，补字体扁平布局、Windows Patch 投影时序、包内 EditMode 失败修复三条。
- `docs/dev/release-0.30.0.md`、`Packages/com.ember/Dependencies~/release-0.30.0.json`、`manifest-0.30.0.json`。
- 版本指针（包 README、Dependencies README、framework-progress、upm-migration-plan）更新到 0.30.0。
- 技能源变化（ember-add-font / ember-eui-build / ember-ui-normalize 的 SKILL.md），bundle 按真实提交重建，不伪造 sourceCommit。

# Ember 0.29.0 发布任务

2026-11-25（Asia/Shanghai），r6。代码、模板交付和本轮定向验收完成。发布内容见[0.29.0 发布说明](../../dev/release-0.29.0.md)。网络发布身份以 `origin/main`、annotated `v0.29.0` peeled commit 及同名本地归档 `publication.json` 为准；不把候选检查当作远端成功。

用户明确授权发布0.29.0，完成正式模板保存、Bump、必要派生同步，保留无关改动，检查通过后选择性提交推送；随后“对的”确认三模板四个 KeepChild 单元，其余 GM 更新正常吸收。沿用当前发布对话，不新增阶段任务或消费升级。

## 交付与保护

| 模板 | 内容版本 | 兼容框架 | 父基线 |
| --- | --- | --- | --- |
| base | 0.13.2 | 0.29.0 | 根模板 |
| lane-defense-2d | 0.2.2 | 0.29.0 | base 0.13.2 |
| platformer-2d | 0.14.2 | 0.29.0 | base 0.13.2 |
| source3d-2p5d | 0.7.2 | 0.29.0 | base 0.13.2 |
| topdown-2d | 0.2.2 | 0.29.0 | base 0.13.2 |
| ui-game | 0.3.2 | 0.29.0 | base 0.13.2 |
| visual-novel | 0.23.2 | 0.29.0 | base 0.13.2 |

| 模板 | 封存 hash |
| --- | --- |
| base | `6a7942a9620e1f28d00bf193f339fced` |
| lane-defense-2d | `6fe8030a79bda70cfe03f1dfc3202cb8` |
| platformer-2d | `e473f19470b906ff6e652224eaa0a348` |
| source3d-2p5d | `90a4637496411172a16b0e695c3563f2` |
| topdown-2d | `0738961d6df63a2bb9e564880c474cf8` |
| ui-game | `e0cdcc1f8db23a24b444ed4a188660b2` |
| visual-novel | `0338bfad75cc134cf726f67982a97d37` |

六套派生父快照/指针均为 base 0.13.2 / `6a7942a9620e1f28d00bf193f339fced`，兼容框架0.29.0。通过Unity正式模板API读取实际hash，七套actual/live/sealed一致，六父快照一致，ValidateTemplateGraph无问题；editing仍为base0.13.2，FrameworkScene clean、非Play。

platformer/topdown保留各自GameInitState.cs，platformer/source3d保留Module目录GUID；新的Bootstrap在Release提供无副作用ShowGM/SwitchGM接口。目录冲突仅涉及目录meta，不跳过下层GM文件。小说六个父级未改的字体/GUID单元按原有保留指令保持。13份相关原始文件/meta检查一致。

base只保存33项GM差异。149份开发夹具、八份字体草稿及一份页面登记共158项已从保存范围排除并按原字节恢复，AutoRefresh已恢复Allow；原122项基线除本轮包README发布文档外均无漂移。其他字体缓存、项目设置、解决方案和未知缓存不加入发布。未编辑Burner、PackageCache或直接修改模板快照，没有替用户升级消费工程。

## 验证与限制

Unity 6000.5.4f1、embedded com.ember0.29.0。源码恢复后通过Unity MCP普通Refresh和显式RequestScriptCompilation，compile开始1795546268278、完成1795546303602、domain后1795546327643，核已加载程序集MVID与Console。0错误，保留原有开发夹具GameTables重名CS0436警告1条；不清Console、不改夹具。

19项版本/资源修订号/环境类型矩阵/Release选项/保留宏定向EditMode通过，0失败/跳过，执行1.2207515秒，job `663f40bd053042ba83c65c007574e505`。后续仅隐藏模板存储和文档变化，没有重复Load或机械重编译。

按实现源码指纹复用[构建管线GM独立验收V3](../20261124-build-pipeline-gm-isolation/acceptance-v3.md)的Windows64 Mono六次BuildPlayer和五份最终运行样本，以及[单块转场自检](../20261124-transition-single-block-rotation/README.md)16/16、三比例实帧和真实PlayMode控制。不是新构建的0.29.0 Player，不冒称七模板均逐一运行过。Android、Windows IL2CPP、其他宿主/真机及消费端未实测。

GM兼容类型/Binding/GUID/相关资源保留，没有全面资源裁剪。单块覆盖要求容器铺满视口、无父裁剪、贴图不透明。Windows Application.version三段，PE文件版本遵循Unity规则。无显式字体强刷/单独Import，引擎实际导入次数unknown。既有全局BuildSettings失效TopdownArena引用保持原状，需修正或选择有效Profile再本地构建。

第三方依赖不变；14技能38文件bundle源提交 `3e20e2e9890d7d1e8728f111aa82a65f3cf814cc` 保持。发布前按精确index检查共享二进制、两种autocrlf检出、字体策略与bundle；提交后核HEAD和单一annotated tag，atomic推送main/tag，无force或批量tags。静态结果、实际提交和网络结果由归档回执分别承接。

## 操作与证据

- base-save: `da84c883739245afaeb72bb2484c59a0`，completed/filesCommitted/cleanup completed、无Recovery。
- base-bump: `fc0f9ef0e7e14b80838cb877aa5081d1`，completed/filesCommitted/cleanup completed、无Recovery。
- sync-lane-defense-2d: `e0741b99901446fb864870db553a1c35`，completed/filesCommitted/cleanup completed、无Recovery。
- sync-ui-game: `87f025147cf041b592b8e7db39f601df`，completed/filesCommitted/cleanup completed、无Recovery。
- sync-visual-novel: `e63792a2d6b546ef8d352d43e8dae2ce`，completed/filesCommitted/cleanup completed、无Recovery。
- sync-platformer-2d: `1e849949816441a2a22022f75c9c9859`，completed/filesCommitted/cleanup completed、无Recovery。
- sync-source3d-2p5d: `c5e2f39e653d471e86cd148b6df7fa76`，completed/filesCommitted/cleanup completed、无Recovery。
- sync-topdown-2d: `418bff00c47f4ae7982406f761d02985`，completed/filesCommitted/cleanup completed、无Recovery。

本次本地证据归档为 `.utmp/ember-task-archives/20261125-release-0.29.0/`：`evidence.zip`与正式 `archive.json` 给出核心原始回执/恢复blob的SHA-256；`candidate-index-verification.json`、`head-verification.json`、`publication.json`、`cleanup.json`记录最终候选、HEAD、网络和清理结果。网络push和ls-remote分开计时；工具不可得的纯上传字节与时间记unknown。正式模板journal原件另保留在本机项目中心操作记录。

归档不复制前任务2.43GB原始包，沿用各自稳定归档和既有SHA；MCP临时HTTP session、不必要静态检出副本和pycache不进入证据包。核心归档及校验可读后，仅清理本任务精确工作目录；实际清理结果以cleanup.json为准，未知Recovery与其他任务保留。需要跨机器取证时由持有人提供归档并先核SHA-256。

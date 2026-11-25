# 当前交接：20261124-build-pipeline-gm-isolation

- H22，2026-11-24，Asia/Shanghai；当前唯一正式入口。
- **本地实现、独立验收、证据归档和本任务临时清理均已完成。** 无待产品返工或清理项。最终范围和限制见 [README.md](README.md) 与 [acceptance-v3.md](acceptance-v3.md)。
- 模式：用户明确选择完整模式，主聊天统一创建、派发、收取和返工；Windows P1—P5、临时配置及恢复原设置已明确授权。用户明确接受 Android 本轮未实测。期间暂停均已由后续“开始吧”解除，当前没有待审批构建或进行中的验证。
- 本地候选未提交；模板只改当前 Assets 维护源，未保存/Bump、未发布、未消费升级，不称已分发。

## 当前基线及交付

| 项目 | 实际值 |
| --- | --- |
| Git | codex/release-0.26.0；HEAD `541efdd26ecf19e1cada1f64c11563ce554de2fd`；本任务及其他原有工作区修改未提交 |
| Unity / Ember | Unity6000.5.4f1；manifest本地file:com.ember；package.json0.28.3，版本号不证明本次候选已发布 |
| 正式编辑模板 | base0.13.1，原身份/hash保持；GM维护源未正式保存/封存 |
| 需求 / 方案 | R1，R01—R08 / AC01—AC12；D1，加I2/I3明确实施偏差 |
| 最终候选 | 84项，见[candidate-files.json](candidate-files.json)；I3相对I2只改GMReleaseView和构建手册 |
| 主要交付 | 包内BuildPipeline Runtime/Editor/Tests、设置页/菜单、Environment/Dev-Release/版本与成功编号事务、GM执行隔离、普通背景职责拆分、手册 |
| 验收 | V3对本轮核心R/AC全部通过；V1-001与I3-001关闭，边界逐项保留 |
| 当前验证现场 | 最后已确认Windows64/Mono、无活动独立Profile、FrameworkScene单场景非dirty/非Play、原临时字段/宏/偏好回原、pending空，无运行Player |
| 保护与恢复 | 12/12原用户保护、50/50备份路径及原不存在性一致；原失效TopdownArena磁盘字节保持 |

## 调度链

| 聊天 | threadId / hostId | 最后有效交付 |
| --- | --- | --- |
| 主聊天 | 01a20b69-199d-70a0-892d-e895004b04b7 / local | 当前正式收束 |
| 方案：构建管线与 GM 隔离：方案设计 | 01a20b89-e74e-7583-9af8-1a6b607096d1 / local | D1 |
| 实施：构建管线与 GM 隔离：开发实施 | 01a20b99-cf6f-7f20-bc41-9f84d306e5f2 / local | I1/I2/I3及交付前复核；completed/idle，cursor64005979-c388-4b1f-a385-a1bbc026f045:420 |
| 验收：构建管线与 GM 隔离：独立验收 | 01a20bd0-8e2e-7fa1-9dc1-9de288c37e7f / local | V1/V2/V3；completed/idle，cursor1c8521c5-6cc1-4b2d-820a-f9bb92680ced:16 |

没有重复派发或待收取阶段；聊天结束不直接当验收通过，本次以实际V3逐项结论及匹配证据收束。

## 编译、行为和限制

I3移除临时见证后已通过Unity MCP主动编译/域重载；finish1795522688984/domain1795522697338。最后Assembly-CSharp（无witness）MVID为`3aeb7ee2-547f-41e0-b9a9-8628fc327a5e`，Editor为`e8ac808b-98dc-4946-bdf0-0e9c200598ba`、Tests为`56cc5014-7656-414b-ad33-12030234a5bd`、Runtime为`d1250cf9-98b2-41e4-a815-a103fcf1f781`。V3在工具撤下前确认完成状态，其后只静态核对、没有新产品代码或编译请求。

六次真实Windows构建、五个最终运行通过用例；初次P2构建成功后运行失败，I3-001修复后重建。两环境×Dev/Release矩阵、原生非Development+GAME_DEBUG、实际Profile Player/Quality覆盖、包内/运行信息、IL、普通UI和恢复有对应证据。不将模拟、合成事件或历史报告包装成完整物理/平台签收。

Android/WindowsIL2CPP未实测；PE版本沿Unity引擎规则；原生Cancel、镜像故障新增动态注入、完整物理长按/触屏、所有旧控件矩阵及P4精确Snapshot dirty时点的边界见最终验收。GM资源/类型仍保留，不要求全面裁除。原失效场景需作者后续修正或选有效Profile，未擅自永久移除。

## 正式记录与归档

- 原始需求、设计、实施、独立验收均已承接到本目录，Markdown证据链接指向稳定归档位置，不依赖将清理的临时目录。
- 完整归档：`.utmp/ember-task-archives/20261124-build-pipeline-gm-isolation/`。`originals/`为任务全量原件，`player-mirrors/`为六份启动镜像，全部3,940文件/2,430,098,708逻辑字节已核验。
- `archive-manifest.json` SHA-256=`4fc2dccaab75836ba26489ddfb0a2bd3b848a6902f36f57ae98d9cf4d4160ee1`。获取方式为本工程上述归档目录；详情见[archive.json](archive.json)。项目.gitignore的.utmp规则有效，归档无Git跟踪文件。
- 归档内H20及更早handoff为历史快照；本文件承接当前状态。完整证据、原失败和中断不删除。
- 已清理且仅清理`.utmp/ember-workflow/20261124-build-pipeline-gm-isolation/`；操作前已核对绝对路径、ID、所有权、所有祖先/子项无reparse，以及每个源文件/目录与归档一致、84候选/12保护仍匹配、正式链接有效。见[收束检查](closure-check.json)及[清理回执](cleanup.json)。原启动镜像、隔离AppData、完整归档、其他.utmp任务和用户修改均保留。

后续保存/Bump模板、提交、发布、消费升级或扩大平台实测需作为各自授权的后续工作；本地已完成结果无需重新跑同一批验证。

# 初版交付与证据归档索引

任务 `20261126-hidden-object-distribution`，2026-11-30（Asia/Shanghai）收束。用户确认的 Unity 编辑器初版 V01–V08 已完成实施自检、全新对话独立验收及根核对；原完整33AC与延期项没有追认为通过。正式结果见[交付记录](delivery.md)、[独立验收](acceptance.md)和[后续待办](backlog.md)。

## 本地完整包

完整目录：`.utmp/ember-task-archives/20261126-hidden-object-distribution/v1-editor-closeout/`。

| 文件 | SHA-256 / 用途 |
| --- | --- |
| archive-index.json（原路径 `../../../.utmp/ember-task-archives/20261126-hidden-object-distribution/v1-editor-closeout/archive-index.json`） | `779c9288201c3b345276897e8bfdcc68ac06cb955add501ea2cdc488a2b8127a`；完成状态、基线、范围、manifest指纹与清理结果。 |
| archive-file-manifest.json（原路径 `../../../.utmp/ember-task-archives/20261126-hidden-object-distribution/v1-editor-closeout/archive-file-manifest.json`） | `c701cc01b6994d44133791864401e6fb5ba4b2540716984bcbdc7b6b1cc007a9`；逐文件相对路径、长度与SHA。 |

manifest记录 **33,079份文件、4,971,544,348字节**，不含manifest与index自身；二者指纹由本正式记录承接。移动前逐文件取指纹，精确目录移动后复核全部原件一致，再仅更新根交接/协调记录并重新取这两项指纹。完整包保留历史报告、失败、截图、Profiler原件、任务隔离代码和恢复备份。

归档位于项目根 `.utmp/`，已用实际index路径确认命中项目 `.gitignore:13:.utmp/`，`git ls-files -- .utmp/ember-task-archives/`为空。本地归档没有上传共享库或提交Git；需要换机器时必须另行携带完整目录与本记录。

## 核心原件入口

- 最终交接 H74（原路径 `../../../.utmp/ember-task-archives/20261126-hidden-object-distribution/v1-editor-closeout/handoff.md`）：身份、有效范围、授权、阶段与历史变更。
- 实施冻结（原路径 `../../../.utmp/ember-task-archives/20261126-hidden-object-distribution/v1-editor-closeout/freeze-v1.json`）：原件保留实施时的 `SAVED_PENDING_INDEPENDENT_ACCEPTANCE`；之后独立验收通过由本索引和A1报告承接，没有改写历史冻结状态。
- 最终 I7 实施报告（原路径 `../../../.utmp/ember-task-archives/20261126-hidden-object-distribution/v1-editor-closeout/implementation-v1-normal-recovery.md`）及证据索引（原路径 `../../../.utmp/ember-task-archives/20261126-hidden-object-distribution/v1-editor-closeout/evidence/v1-normal-recovery/README.md`）：正常第三关、真实三条进度重进、编译/环境恢复、普通Save回执和378源/236资源指纹。
- I5证据（原路径 `../../../.utmp/ember-task-archives/20261126-hidden-object-distribution/v1-editor-closeout/evidence/v1-closeout/README.md`）：前两关真实通关、误点、正常失败/同Plan重试、新seed与真实存储。
- I6证据（原路径 `../../../.utmp/ember-task-archives/20261126-hidden-object-distribution/v1-editor-closeout/evidence/v1-budget-resume/README.md`）：用户批准64M后的单参数实施、相关合同检查与旧seed质量失败。
- 独立 A1 原报告（原路径 `../../../.utmp/ember-task-archives/20261126-hidden-object-distribution/v1-editor-closeout/acceptance-v1-A1.md`）及证据（原路径 `../../../.utmp/ember-task-archives/20261126-hidden-object-distribution/v1-editor-closeout/evidence/v1-a1/README.md`）：实时保存/冻结核对、三关输入与真实进度原件审计、一次首页→选关烟测及669项磁盘保护。
- 受控真实空区原件（原路径 `../../../.utmp/ember-task-archives/20261126-hidden-object-distribution/v1-editor-closeout/evidence/r6-i4-controlled-empty/README.md`）：固定受控输入、180→189补空和原始导出失败；正式可读说明见[受控验证](controlled-fill-verification.md)。
- 根文档修改前备份（原路径 `../../../.utmp/ember-task-archives/20261126-hidden-object-distribution/v1-editor-closeout/evidence/root-closeout-before-docs/status-and-known-issues.md`）：历史状态原稿；同目录另保留I7点击次数更正前正文及Git状态。

原始日志/脚本中保留取证当时的工作路径和请求ID，仅作历史原件。归档内的可执行脚本不应直接重放旧Play、Save或具名gate；新验证应按当前工程与有效范围重新安排。

## 基线与实际收束

- Unity `6000.5.4f1`，embedded Ember `0.29.0`；Git分支 `codex/release-0.26.0`、HEAD `f0e347a69a5f7cbd502ad47ff99f1a076d147635`，已有未提交工作保留。
- `hidden-object 0.1.0`继承`ui-game 0.3.2`；普通Save `545c5231938e4218a30d913c12bee1f6` completed，Active=Saved=`af8546053deae55359a463e0f159d4d1`，无Bump。
- 实施对话 `01a22148-3d11-7962-8096-8a63393d1ce4` I7 completed；独立验收对话 `01a22bf7-2ab8-7062-b2a1-88bcf40aabef` A1 completed。主对话核实结果后归档，没有实施/验收并行操作。
- A1-V1-001/P3已按原输入轨迹更正报告为10次正确点击＋2次拖动；原稿留存，无产品变动或新增编译需求。
- 精确原工作目录 `.utmp/ember-workflow/20261126-hidden-object-distribution/` 已通过同卷目录移动收束，当前不存在。移动前核绝对路径、任务身份、归属及无symlink/junction/reparse，其他目录未移动。
- 任务归档根原有 `archive.py`保留未动；本轮使用新子目录。深层历史备份超过Windows常规路径长度时，校验使用扩展路径前缀，原件未改写。
- 未Bump、提交、推送、发布、部署消费项目或新增Windows构建。当前完成仅指本地编辑器初版交付，不代表远端版本可获取。

旧Hard seed质量失败、随机成功率未知、8ms超标及其余延期范围继续由正式待办承接；完整失败原件随包保留。

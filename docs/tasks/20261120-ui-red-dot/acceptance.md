# 20261120-ui-red-dot：当前独立验收入口

- 有效需求R2、方案D1、实施I2；2026-11-20，Asia/Shanghai。
- **当前结论：A2本仓库源码与真实UI独立验收通过，RD-A01～RD-A04已关闭，无新增返工问题。**
- AC08正式模板Save/Bump/六子父同步和AC10正式bundle/版本/tag/远端发布仍待后续；不表示整体任务或外部消费验收完成。

| 轮次 | 原始结果与证据 | 当前作用 |
| --- | --- | --- |
| [A2定向复验](acceptance-a2.md) | 103个Editor、4个PlayMode及9次独立内存探针/34组场景通过；证据汇总（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A2/validation-summary.json`） | 当前有效源码/UI验收结论；原4问题关闭，剩余正式模板/发布检查待后续 |
| [A1原始验收](acceptance-a1.md) | 原66Editor/4Play通过，但5额外探针复现4项问题，原结论不通过；历史证据（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A1/README.md`） | 按原字节保存历史失败与复现，不能当作当前仍未修复或覆盖A2结论 |

A2已主动MCP编译、确认本轮域重载和加载程序集，Console错误0。277个当前保护文件及I1/A1/I2证据714文件均保持A2前字节。未改产品、模板、dispatch.json，未Save/Bump、提交、打包或发布；阶段交接见[handoff.md](handoff.md)。

> 正式记录。非链接形式的 `evidence/` 路径相对于本任务永久原始资料 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/`。R3仅调整先提交、暂停发版；R2/D1产品需求与A2结论保持。

# 关前任务确认与计时修复

任务 `20261126-hidden-object-briefing`，2026-11-26 / Asia/Shanghai。沿用原寻物模板完整多对话模式，实施I11、独立验收A5。**功能与独立验收完成，AC01–AC06全部通过；证据归档已核验，已仅清理本任务临时目录。**

选择关卡后先显示任务确认页，展示初始时限、首批目标和数量。玩家点击确认后才准备入场；等场景、界面、转场和输入就绪才启动计时。确认页阅读、加载和教程准备均不消耗关卡时限。确认页与玩法使用同一份生成计划。返回、重复确认、失败重试及准备中断均有完整清理。

独立验收使用自有隔离档和正式Framework PlayMode，三关首可玩时限为75/90/110秒，实际用时0；三关实际通关并正常退出重进读回一致。四比例及模拟安全区通过。采用真实InputSystem/EventSystem/Physics输入链的编辑器自动化；失焦为生产回调模拟、触控为编辑器设备，不声明Windows包、真机或人工手感结果。

| 资料 | 内容 |
| --- | --- |
| [需求](requirements.md) | R1、R01–R06和AC01–AC06；用户来源及授权 |
| [局部方案](design.md) | 同一Plan、确认请求、可玩起点及生命周期 |
| [实施](implementation.md) | I11实际变化、四轮编译、6项相关用例及失败承接 |
| [独立验收](acceptance.md) | A5逐项结果与证据边界 |
| [交接](handoff.md) | 实际模板基线、阶段游标与最终状态 |
| [证据索引](evidence-index.json) | 完整ZIP、SHA、保留与清理状态 |
| [模板手册](../../../Assets/Game/Documentation/hidden-object/README.md) | 当前使用与消费扩展说明 |
| [原任务完成记录](../20261125-hidden-object-template/README.md) | 上一轮历史基线与原始草稿保护归档 |

当前正式模板仍为hidden-object **0.1.0**，父ui-game0.3.2→base0.13.2；普通Save `ace24f5b8bf1430d9135c3685c610d8b` completed、filesCommitted=true、cleanup=completed，contentHash `77caec385420434042cb2e92cbcefd8c`。活动/保存1234项逐字节一致。未Bump、提交、发布、消费部署或新建Windows包。

![编辑器任务确认页](evidence-media/editor-briefing-1280x720.png)

## 原稿与完整证据

完整包位于项目根 `.utmp/ember-task-archives/20261126-hidden-object-briefing/`，已命中仓库`.gitignore`的`.utmp/`规则且无归档被Git跟踪。保存全部需求/方案/实施/验收原稿、实际方法体、日志/失败、截图、隔离存档及写前保护；不是只留成功摘要。

- [完整ZIP](../../../.utmp/ember-task-archives/20261126-hidden-object-briefing/evidence-20261126-040934-UTC.zip)：442条目、53955718字节，已逐条解压回读SHA与CRC。SHA-256 `7c9aff0be1e48fae57c5690b95c01fd9ecbc91a3e630431d01c31cc7f1ce49c6`。
- [逐文件清单](../../../.utmp/ember-task-archives/20261126-hidden-object-briefing/source-manifest-20261126-040934-UTC.json)：SHA-256 `6b7de5aa710c4e038b08ce16f3c409b512aeda1893ed954917c7254a8ee584bd`。
- [归档状态](../../../.utmp/ember-task-archives/20261126-hidden-object-briefing/archive-record.json)。

正式报告内的`evidence/...`、`reference/...`及运行文件名表示ZIP内部相对条目。可按需解压查看，不要直接执行带旧临时路径的历史参考脚本。原任务的1.17GB归档及其中字体/slnx草稿仍在原目录，本轮没有覆盖或重复回填。

清理范围仅`.utmp/ember-workflow/20261126-hidden-object-briefing/`；已仅清理本任务临时目录。保留本轮完整归档、正式文档、旧任务归档及其他任务。

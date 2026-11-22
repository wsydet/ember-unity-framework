# 0.28.2 框架补丁发布准备 P1

**当前补充P2（2026-11-23）：P1-MCP-001已通过正确框架实例的本轮显式编译/domain/Console、实际Embedded0.28.2及正式七模板/六父快照/editing只读校验关闭。下文P1 pending为当时历史；P2结果见文末。当前发布终步仍由主对话在独立增量复核后执行，不预填远端已发布。**

2026-11-23，Asia/Shanghai。用户授权“把这次修复按框架补丁版本发布，保留当前工程草稿，不升模板版本”。本阶段只准备可审查候选，主对话在独立核对后完成commit、annotated tag和origin发布。当前尚未提交、打tag或推送，消费端验收仍待。

## 基线与发布目的

源分支codex/release-0.26.0，HEAD `9190d299d24c5087bbe33ee9235fd62c12494d03`；本地无upstream。P1再次只读确认origin/main和v0.28.1 peeled均为该HEAD，远端v0.28.2不存在。目标为origin/main及唯一annotated v0.28.2，发布前须再次核远端；本阶段不执行推送。

归属为仅框架兼容缺陷修复，版本0.28.1→0.28.2。已先执行`upm-bump-version.ps1 -Version 0.28.2 -Check`预览，再用同脚本正式更新。Windows PowerShell首次执行被本机ExecutionPolicy拒绝、没有写入；随后现有PowerShell7预览及正式写入成功，不采纳脚本输出的批量tag推送建议。package.json仅version字段变化。

## 影响矩阵与证据复用

| 范围 | 实际影响 | 校验/复用边界 |
| --- | --- | --- |
| I2实现12文件 | 11文件raw不变，新增测试225行仅删除12空格；逻辑/行数/GUID不变 | 原始工作区SHA聚合`453bef25d0041fd69d9c90bd71b4a2ef955ca94972b9c5a913feccf0fd557954`，按[实现清单](implementation-files.json)顺序；暂存字节另核Git文本换行转换 |
| 版本/说明/指针 | package0.28.2、CHANGELOG、新release/manifest、发布说明及当前指针 | 不覆盖历史发布文件；0.28.2的实时解析身份单列待核，不把0.28.1编译证据写成0.28.2编译 |
| 七模板/六父快照 | 文件集合/内容/版本/兼容声明/父指针不变 | 15,113个文件与v0.28.1一致；离线按现源码算法复算actual=content=sealed、父actual=parentContentHash；实时正式MCP校验待补 |
| 字体/Shader/共享资源 | 正式候选不变；包内DingTalk草稿排除暂存 | index及明确候选导出检查，保护草稿，不恢复草稿以使检查通过；静态不代表引擎导入或视觉验收 |
| 技能源/生成器/bundle | 无变更、无重新生成 | 原sourceCommit `3e20e2e9890d7d1e8728f111aa82a65f3cf814cc`；14公共技能/38文件，目标声明revision为v0.28.2，内容身份保持 |
| 第三方/完整manifest | 依赖与可选安装目标不变 | 仅完整manifest内com.ember自身tag从v0.28.1改v0.28.2 |
| 当前Assets/ProjectSettings/slnx | 原12草稿不变 | baseline.json逐文件原始长度/SHA核对；不保存、不切模板、不清缓存或Recovery |

复用键至少绑定：实现逐文件raw SHA和聚合、暂存Git blob/SHA、Unity6000.5.4f1、证据包0.28.1/候选包0.28.2、七模板及六父hash、shared资源/Shader/字体正式Git树、生成器脚本与bundle源/manifest、scope为消费完整替换及原Load/planner相关回归、各轮exact名单及结果SHA。除包版本和发布文字外，仅有下列已授权尾随空格差异，I2/A2行为证据按影响复用；实时包身份/Console和正式模板检查没有被旧证据代替。

I1原68项63通过/5失败、932.38秒超5分钟上限保持。I2必要11项11通过/74.08秒，A2独立9项9通过/142.56秒，各自exact范围与原始结果单独复用，不累计成一次68全通过；P1不重跑68或全量。[validation.md](validation.md)承接编译/domain/MVID、测试、原始Recovery及限制。

## 候选与静态检查

精确候选共26路径：实现清单12文件、正式任务README/validation/consumer-acceptance/implementation-files/release-preparation共5文件，以及package、CHANGELOG、包README、Dependencies README、新release/manifest、发布说明、framework-progress和upm-migration-plan共9文件。逐路径暂存；不暂存原12草稿、scripts/__pycache__、模板快照、父快照或技能源/bundle。精确路径、index blob/SHA、工作区raw SHA、候选聚合及cached diff保存在本地P1证据索引，独立验收需重新读取实际index，不只信此文字。

候选git diff --cached --check失败：新增测试文件EmberTemplateReplacementCommitEditTests.cs第225行有尾随空格。此前工作区diff不含该未跟踪新文件，不能复用为cached检查通过。编号P1-STAT-001，属于格式问题；主对话随后明确授权仅清225行尾空白：原A2字节已备份、历史implementation-files.json不变，P1-STAT-001已修正，最终cached检查另有原始结果。必要命令为共享二进制`--revision : --checkout`、字体配置`--revision :`及bundle `-Check`。共享资源检查使用显式index导出及私有检查index，不创建/注册Git worktree，不检出或覆盖当前业务Assets，不混入DingTalk草稿。

## 实时MCP缺口与发布前置

P1首次实例查询只返回`Program@2086d070796de80d`，projectRoot为`C:/Users/wuyu/My/Call Me Heartless/Program`，与本框架不符。对该工程只查询身份/state，没有编译、资源刷新、Resolve、SaveAssets、Load/Save/Bump或测试。框架实例在间隔至少30秒的10次重查后仍未出现，已停止本轮MCP重试，不将其他工程idle作为框架证据。

发布前须连接正确框架实例，核projectRoot、embedded实际包0.28.2、idle/无运行job、Console及正式模板actual/父快照/编辑记录。若需要更新PackageInfo缓存或重新编译，按正式MCP流程显式确认domain/MVID；不ForceUpdate作者资产、不SaveAssets、不用dotnet/BatchMode/Editor.log替代。编译及A2行为证据可按不变源码复用，但本轮实时检查尚未完成，当前不具备“发布准备全部通过”的结论。尾随空白修正属于C#字节变化，恢复后必须主动请求本轮编译并确认domain/MVID/Console，不能只用旧I2编译或单次idle替代。

## 保护、账本与下一步

原12草稿以任务初始baseline.json为唯一基线，包括包内DingTalk；原Python缓存进入P1时另有hash。未创建worktree、切分支、restore/stash或清理现场，原fixture/Recovery全保留。没有修改Windward及任何PackageCache，没有消费升级/重部署。任务待消费验收，不归档清理。

本地同任务P1证据保存于ignored任务目录：release-preflight/before-stage/final保护、release-template-audit、release-remote-preflight、bump-check/正式写入、metadata预览/写入、release-paths、release-candidate-manifest/cached diff、候选导出与静态检查、MCP原始响应、复用键及UTC分类账本。UTC账本分候选准备、模板事务、导入/编译、测试、等待、push、远端核验及归档；未执行项明确未执行，纯传输时间/字节unknown，不把静态文件逻辑字节当网络上传量。

由主对话收取P1后安排独立候选复核，并补齐正确框架MCP实时检查；通过后按授权完成选择性提交、唯一annotated tag及`HEAD:refs/heads/main`和该tag的atomic推送，再分别记录push结束和远端peeled核验时间。发布前仍须核候选未变、无多余暂存与远端基线；本文件不预填已发布状态。

## P1最终差异与静态执行

主对话P1后续明确授权仅删除新增测试第225行尾随空白。旧raw SHA `ca76c3178c13c545c5c32fbe59abdace56b7c0cf0c0581abc6f7f6bd86cf9620`，新raw SHA `2294e988d7fea4909e275affdcce24ae6941bee8c58961d475046538551bdefb`；旧38258字节，新38246字节，520行保持，CRLF保持，其余字节与meta/GUID不变。去每行尾随空白后两版本逐字节等价。历史A2聚合保持`453bef25d0041fd69d9c90bd71b4a2ef955ca94972b9c5a913feccf0fd557954`；当前12文件工作区raw聚合为`4e08b79a84f99366e17f5df146f76e0e84001c87f746fe415d42dcdb4dbca060`，不声称新raw曾由A2运行。精确单行delta及原文件内容寻址blob保留；编译状态为待正确框架MCP。

共享二进制原命令已输出七项byte/字体结构PASS及core.autocrlf=false/true两项PASS，但退出清理在本机连续报WinError145。原失败均保留。随后仅对该次验证进程的tempfile.TemporaryDirectory设置delete=False，完整原仓库校验脚本通过runpy执行，所有验证逻辑/断言不变，保留该次新建检查目录以避免自动删除失败；不修改仓库检查脚本、不忽略验证错误。候选导出为index明确路径，私有index只供静态检查，未注册worktree或覆盖作者资源。最终静态结果见release-binaries-index-checkout-retained-temp.json、release-font-index-candidate.json、release-bundle-check-ps7.json及最终cached检查；限制是该次静态检查临时目录有意保留，未把原命令exit1改写成exit0。

Unity MCP目标实例缺失，不属于已知产品编译报错；本轮没有向Program发送编译请求，也没有实时框架Console或0.28.2解析身份。请连接正确ember-unity-framework实例后继续本轮编译与正式只读模板校验。当前Unity MCP未连接到框架工程，本次未完成Unity编译验证。请在框架Unity中手动触发编译；如仍报错，请提供首条编译错误及完整堆栈。主对话已向用户询问连接状态，本阶段不重复提问。

## P1交付时静态结论

最终cached diff-check退出0；共享二进制及两种换行检出（保留检查临时目录方式）、index/候选字体配置、PS7 bundle Check均退出0。静态检查涉及的SharedAssets、属性、检查/生成器、技能源及bundle与最终index的对应scope完全相同。新说明及正式任务链接全部存在。12草稿、进入P1时Python缓存和editing记录保持；31个本任务引用的原fixture根存在，已登记Recovery receipt与复制证据SHA匹配。该保护检查不冒称重新行为测试或全部fixture逐节点raw重验。

P1静态准备已交付，阻断P1-MCP-001尚在：正确框架实例未出现，空白修正后的主动编译/domain/MVID/Console、实际包0.28.2身份及live正式模板/父快照校验未完成。原命令清理失败与后续保留目录验证区分记录；未提交/tag/push，任务及检查临时目录原样保留。

精确暂存路径如下；候选blob、raw SHA、聚合、UTC账本在同任务本地release-*证据中，主对话独立复核应重新读取实际index。

```text
Packages/com.ember/Core/Editor/EmberProjectSetup.AISkills.cs
Packages/com.ember/Core/Editor/EmberProjectSetup.LoadCommit.cs
Packages/com.ember/Core/Editor/EmberTemplateCommitPlanner.cs
Packages/com.ember/Core/Editor/EmberTemplateTransaction.cs
Packages/com.ember/Core/Editor/EmberProjectSetup.cs
Packages/com.ember/Core/Editor/EmberProjectSetupPanel.cs
Packages/com.ember/Tests/EditMode/EmberTemplateReplacementCommitEditTests.cs
Packages/com.ember/Tests/EditMode/EmberTemplateReplacementCommitEditTests.cs.meta
Packages/com.ember/Tests/EditMode/EmberTemplateDeploymentEditTests.cs
Packages/com.ember/Documentation~/maintenance/repository-architecture.md
docs/dev/template-upgrade-system.md
Packages/com.ember/Tests/EditMode/EmberTemplateDirectoryCommitEditTests.cs
docs/tasks/20261123-windows-consumer-template-redeploy/README.md
docs/tasks/20261123-windows-consumer-template-redeploy/validation.md
docs/tasks/20261123-windows-consumer-template-redeploy/consumer-acceptance.md
docs/tasks/20261123-windows-consumer-template-redeploy/implementation-files.json
docs/tasks/20261123-windows-consumer-template-redeploy/release-preparation.md
Packages/com.ember/package.json
Packages/com.ember/CHANGELOG.md
Packages/com.ember/README.md
Packages/com.ember/Dependencies~/README.md
Packages/com.ember/Dependencies~/release-0.28.2.json
Packages/com.ember/Dependencies~/manifest-0.28.2.json
docs/dev/release-0.28.2.md
docs/dev/framework-progress.md
docs/dev/upm-migration-plan.md
```

## P2实时门禁关闭与候选增量

用户直接确认框架已连接并要求再试后，精确选ember-unity-framework@b23e9b768e85ed30，核真实框架root/Embedded com.ember0.28.2；无需Resolve。P2主动scripts/request单请求后的UTC2026-11-22 compile start22:01:13.246、finish22:01:16.438、domain22:01:25.205已记录，idle/无测试。原60秒readiness超时和随后ping未应答保留；>=30秒后第一次恢复查询成功，未重发编译。Core/test MVID为d1178ef4-da8e-4e33-9c06-cbfc71569d5c/ad2ee039-38c9-4614-83dc-15ab4ddafbe7，P2前后MVID相同，本轮完成依新事件证明。Console error/warning全页0error/2MCP连接warning，未清Console。

正式public API只读核七actual=content=sealed及六父快照/hash/父指针，graphIssues空、editing原值保持。无Load/Save/Bump、父同步、SaveAssets、ForceUpdate或Program写入，没有重跑行为测试；12草稿、原31fixture根/Recovery及所有P1检查临时目录保留。P1-MCP-001关闭，原P1/R1缺口历史不改写为当时通过。

相对R1审查的26路径候选，仅release声明/发布说明和正式任务README/validation/consumer-acceptance/release-preparation六个文档修改为真实验证及发布身份条件；源码/资源/模板/依赖/技能/bundle无新增变化。实际P2清单、复用键及UTC账本在本任务evidence/release-p2-*，P1清单及R1原审查证据保持。主对话收取后回R1做这六文档增量复核，再执行commit、单annotated v0.28.2及origin/main+单tag原子推送，分别记录网络push结束和远端peeled核验时间。P2尚未执行Git发布终步；任务消费验收仍待，不清理现场。

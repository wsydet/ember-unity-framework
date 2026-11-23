# 0.28.3 发布核验

日期：2026-11-23（Asia/Shanghai）。用户明确要求“帮我发布补丁版本”，授权选择性提交、创建annotated tag并推送已配置发布远端。

## 范围与候选

基线 `v0.28.2` peeled commit及发布前远端main均为 `5c2a4dc1f64b9f5543d06800b23e770e56dabdfd`；目标v0.28.3，初检远端不存在该tag。沿用当前checkout，不切分支、不改原有工作区草稿。

影响矩阵：框架Editor部署修复、相关测试、随包说明和发布资料；模板/父快照/兼容0.28.1、技能源/bundle、共享资源及第三方依赖均不变。不Load/Save/Bump模板，不接入或修改消费工程。

实现8文件SHA-256与已完成验证的source-manifest逐项一致。复用同一任务35个不同用例的最终结果和原生图层识别检查；不因包版本/说明变化重跑无关用例。原始失败、修正及定向复验见[任务记录](README.md)和原证据ZIP。

## 发布检查

包版本通过正式upm-bump脚本预览后更新。发布侧检查Unity实际解析版本、显式scripts/request编译完成、域重载/新程序集、Console，以及正式API的七模板实际内容/封存hash、六父快照和图谱。结果由本轮发布证据目录承接，未完成项不能记为通过。

本轮结果：实际解析Embedded0.28.3；一次UPM Resolve及显式scripts/request后的compile开始1795405862740、结束1795405865981、域重载后1795405873110（Unix毫秒），当前idle。Core MVID仍为8e060f24-8cc1-4f46-99f6-fdff9795c2fc、测试程序集0a455d48-8d7d-46f5-a58a-9a516905f219，完成依据是请求后的编译/域重载事件；没有虚称内容不变时发生MVID变化。Console无编译错误，保留4条MCP WebSocket警告。正式GetTemplates/ComputeTemplateContentHash/ValidateTemplateGraph核七actual=content=sealed、六parentActual=parentHash及base0.13.1指针，graphIssues空，editing未变。批量匿名返回探针曾无结果，恢复后用显式循环成功核验，不把空结果记通过。

候选提交/index的共享二进制及两种换行检出、字体策略、14公共技能/38文件bundle均运行仓库原验证脚本。字体检查使用精确候选字节的临时检出，避开包内DingTalk工作区草稿；不改写或提交该草稿，不以旧检查代替候选检查。脚本和临时清理遇到的真实问题保留在本轮日志。

候选检查通过。初次二进制验证各项及两种checkout都PASS，但Windows临时目录清理WinError145导致exit1；随后仅对该次执行设置TemporaryDirectory(delete=False)、保留新目录，完整未修改的原验证脚本通过。原失败与保留目录不删除。编译未用ForceUpdate/显式字体Import，实际引擎导入次数unknown。

## 发布身份与回执

只暂存本任务19个明确文件，审查index后提交；推送当前HEAD到已有origin/main和单个新annotated `v0.28.3`，使用atomic，不force、不批量推tag。发布成立条件是 `git ls-remote` 中main与v0.28.3 peeled commit均等于本次发布提交。

实际push完成与远端核验分别记录UTC时间，保存在 `.utmp/ember-workflow/20261123-template-rendering-layers/release/ledger.json` 与发布回执；纯网络字节/传输耗时不可得时记录unknown。发布提交身份由远端tag和主对话最终交付共同核对，本文不自嵌提交SHA。

本任务原始证据包原样保留；本轮发布证据单独保存，最终消费端效果仍待新包接入后验收，故保留临时任务材料。

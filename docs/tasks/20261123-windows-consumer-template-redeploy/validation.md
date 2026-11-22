# 本地编译与独立定向验收

日期：2026-11-23，Asia/Shanghai；对应需求 R1、方案 D1、实施 I2、独立验收 A2。**框架侧所选范围通过；消费端验收未完成。** 原始证据仍保存在同任务临时目录，不能把下列多轮结果写成一次全量通过。

## 编译与工作区

由 Unity MCP 显式请求脚本编译，核对本轮 compile start/finish、域重载完成、Editor 非编译/非更新及新程序集 MVID，再读取 Console。I2 最终 Core MVID 为 `d1178ef4-da8e-4e33-9c06-cbfc71569d5c`，测试 MVID 为 `01628396-095c-4d5c-8cc3-dc3ec27343dd`；A2 前后再次核对一致，未改源码，复用此编译。没有用 dotnet、BatchMode、Editor.log 或仅 Refresh 成功代替。

未发现编译错误。保留既有 UAC1001/CS0436、连接警告与故障测试输出；MCP 的 error 过滤还返回消息为“模板技能已暂存”、堆栈经过 Debug.Log 的旧测试条目，不声称 Console 完全为空。测后 Editor idle，无测试运行。未强制导入作者字体或保存作者资产，实际引擎导入次数未测量。

12个既有草稿与本任务初始 SHA-256/长度一致；I2交付12文件与A2实查一致。A2最终实现聚合 SHA-256 为 `453bef25d0041fd69d9c90bd71b4a2ef955ca94972b9c5a913feccf0fd557954`：按 implementation-files.json 顺序对 `(path, 实际 SHA-256)` 紧凑JSON的UTF-8取SHA-256。

## 实际测试轮次

| 轮次 | 精确范围 / 结果 | Runner耗时 | 说明 |
| --- | --- | --- | --- |
| I1 | 40新增+28直接相关回归，共68；63通过、5失败、0跳过 | 932.38秒 | 估时失准且MCP间歇中断，超出已约定5分钟上限。达到上限已报告并请求人工停止，MCP无可用同job停止接口，原job后来自行结束。历史失败和超限事实保留。 |
| I2 | 5失败修正、3创建失败边界、3共享planner回归，共11；11通过、0失败/跳过 | 74.08秒；job跨度82.11秒 | 原5失败为3空技能目标准备和2路径比较导致未注入故障。均修复；创建阶段诊断及恢复清单断言也补齐。 |
| A2独立 | 两share成功、两Recovery、删除持锁、refresh后处理及3创建失败，共9；9通过、0失败/跳过 | 142.56秒；job跨度149.17秒 | 新独立运行，低于5分钟上限；原始现场与磁盘再次核对。 |

I1 job：`18f17326eae047a1bc191910711d20b5`；I2：`940826b501b4495c83828b924e0a2af2`；A2：`4c908b81ddc54d53a4c097a71f45bb0c`。I2/A2不重跑未受改动影响的整组，用实际失效范围复验；非全量测试。

## 验收覆盖

| 项目 | 实际证据 |
| --- | --- |
| AC01：共同目录持锁 | 两次独立 share=7/3、access=0x100081 真实子目录句柄。祖先 rename 负对照 Win32=5；同一句柄仍有效时正式消费事务成功，祖先/深层目录及相同文件 identity 保持。 |
| AC02：完整投影/GUID | 五根 raw 等于正式候选，增改删、本地额外清除、空目录/meta-only/类型变化/缺失根、GUID冲突写前拒绝；顶层 sidecar 原字节保持。技能 owner/state、部署记录与原稿基线一致。 |
| AC03：必须移动持锁 | 删除、改名、case-only整根退路均有真实锁失败与原字节恢复结果；错误保留实际 source/destination、BeforeBackup 和 Win32=5。创建/lease失败另外保留精确阶段/路径/索引。 |
| AC04：故障恢复/后处理 | 物理和业务→记录→基线→技能逻辑边界恢复；真正 OS 撤下拒绝及 foreign 内容导致回滚不完整时保留整个stage。I2/A2各两组、每组25物理节点逐一核 raw、存在性、读取错误、owner及完整辅助旧身份；foreign不删。cleanup/committed后处理分别记录，不重放部署。 |
| AC05：原边界 | editing Load opt-in、消费生命周期互斥、embedded来源、技能状态回归通过；GUI确认、操作门禁和场景源码未削弱。真实GUI操作未端到端实跑。 |
| AC06：非Windows | 平台resolver及Windows上的ReplaceRoots成功/回滚分支通过；无Linux/macOS Unity实机结果。 |

A1 曾提出4项问题，I2修复后由A2逐项核源码/原始结果并闭环；A2未发现新的范围内阻断。完整独立验收报告及每轮exact名单、逐例结果、MVID/Console和恢复现场索引均保留于任务资料；必要外部消费结果未到前不标整体任务完成。

## P1候选补充（不改写I2/A2历史）

P1正式脚本推进package至0.28.2后，cached检查发现新增测试225行12个尾随空格。经主对话明确授权仅删除该空白，保留CRLF、520行及其他全部字节/GUID。旧raw SHA`ca76c3178c13c545c5c32fbe59abdace56b7c0cf0c0581abc6f7f6bd86cf9620`、新raw SHA`2294e988d7fea4909e275affdcce24ae6941bee8c58961d475046538551bdefb`；当前12文件raw聚合`4e08b79a84f99366e17f5df146f76e0e84001c87f746fe415d42dcdb4dbca060`。implementation-files.json继续记原A2历史，不将新raw声称A2同hash；行为证据按空白等价复用，不重跑68。C#字节变化后本轮主动编译/domain/MVID/Console仍待正确框架MCP，10次有界实例重查仅发现其他Program工程；不在其他工程编译。P1静态检查及保护、临时目录清理例外见[发布准备](release-preparation.md)。

## P2 本轮编译及实时正式模板校验（P1-MCP-001已关闭）

2026-11-23 Asia/Shanghai，用户确认连接并要求再试后，MCP列表同时出现Program与ember-unity-framework；显式选择后核真实root及Embedded com.ember0.28.2。Program无写入或编译。P2仅发一次scripts/request编译，原readiness返回60秒超时，随后同实例状态查询短暂ping未应答；至少30秒后第一次恢复查询取得本轮编译事件，不重发请求。

UTC2026-11-22 22:01:13.246开始、22:01:16.438完成编译，22:01:25.205域重载完成；测后及模板核验后均idle、非compiling/updating、无运行测试。加载Core MVID d1178ef4-da8e-4e33-9c06-cbfc71569d5c，测试MVID ad2ee039-38c9-4614-83dc-15ab4ddafbe7，P2请求前后相同；测试MVID与I2/A2历史不同，不伪称本轮重新生成不同Core/test MVID。新compile/domain时间晚于22:01:11请求，证明本轮已完成。Console error+warning全页、无截断：0error/2MCP WebSocket warning，未清Console；无新行为测试。

正式public GetTemplates/ComputeTemplateContentHash/ValidateTemplateGraph/GetEditingTemplate核七actual/content/sealed、六ParentSnapshot actual/parentContentHash及base0.13.1父指针，全部匹配v0.28.1；graphIssues=[]，editing base0.13.1/fff38d81226dc2f71272b6f96503463c/loadedAt原值保持。实际UPM与GetFrameworkVersion皆0.28.2，无需Resolve，没有模板Load/Save/Bump、父同步、SaveAssets或资源ForceUpdate调用。12原草稿、原缓存、源码空白delta及全部Recovery保留；引擎实际导入次数unknown。

P1当时缺连接及R1继承阻断的历史保持，当前P1-MCP-001由以上P2原始证据关闭。候选新增变化只有发布验证/状态文档，I2/A2行为证据继续按既有复用键承接；主对话独立增量核对后完成最终commit/tag/远端发布身份校验，消费验收仍待。

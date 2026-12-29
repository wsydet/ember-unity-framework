> 正式归档副本。记录中的 `evidence/`、`prompts/`、`player-witness/` 等相对历史路径统一映射到完整原件目录（原路径 `../../../.utmp/ember-task-archives/20261124-build-pipeline-gm-isolation/originals/`）。当前状态以 [handoff.md](handoff.md) 为准。

# 已授权：真实Windows Player验证

2026-11-24，任务20261124-build-pipeline-gm-isolation，R1/D1/I1/I2/V2。当前84项候选、12项保护一致；V1-001独立关闭。用户在主聊天明确授权：“授权 Windows 验证，按推荐范围继续，验证结束后恢复原始设置。Android 本轮先保留未实测的限制。”。以下Windows范围获准执行，Android本轮不实际构建/运行。

## Windows签收集合

| 用例 | 真实构建与运行 | 主要证据 |
| --- | --- | --- |
| P1 | Dev环境 × Dev | 原GM体验、metadata、实际Development选项、启动及普通业务 |
| P2 | Dev环境 × Release | GM入口及直接调用无副作用、真实非Development、普通业务/背景/帧率 |
| P3 | 第二个验证环境 × Dev | 环境ID/显示名/参数传入真实产物，GM与环境名无关 |
| P4 | 第二个验证环境 × Release，真正独立Profile | Profile实际Player/Quality覆盖、最终options、合法保存后的恢复、版本/metadata与结果 |
| P5 | Unity原生构建API非Development + GAME_DEBUG残留 | 绕过新设置页仍隔离GM，不虚构metadata或推进Ember正式编号 |

- 共5次Windows64真实构建及启动运行，沿用实际base场景；不是空壳替代项目，不伪造UNITY_EDITOR/DEVELOPMENT_BUILD宏。
- 使用任务自有Player witness、独立输出/证据目录，覆盖直接注册/执行、控件和手势/确认、偏好与时间副作用及普通依赖；通过真实截图和必要产物检查补充，不能只接受witness.passed。
- 至少一例无独立Profile、一例真正独立Profile并保留实际配置覆盖。受支持平台预检、既有表格/本地化处理器、真实Player执行器与最终options核对均不可绕过。
- 记录真实版本/资源修订/BuildNo/环境/结果/包内信息及恢复状态，区分模拟、Editor、Player和静态程序集证据。成功流水和结果持久化在任务验证状态下核对，不将测试产物当正式发布。

## 临时改动与恢复

- 当前无Profile的全局列表有失效TopdownArena引用，不能直接构建。请求仅为验证临时使用现有四个有效base场景，结束后恢复EditorBuildSettings原字节/原GUID/原场景顺序，包括恢复该失效项的原始现场；不永久修剪或修改用户场景。
- 任务独有配置/第二环境/Profile/宏与State用于验证；原已存在文件保持写前guard和原字节备份，不存在的配置不被静默当正式配置建立。验证后恢复原活动Profile、宏、临时版本/开发位、场景/配置/状态及用户原文件；保留测试结果、产物和必要证据。
- witness通过Unity MCP普通发现和主动编译，结束清理本任务源码并再次主动编译确认；不保存进模板。
- 不切玩法模板，不保存/Bump、不提交/发布、不升级消费端；原9字体、Build Settings、QualitySettings和slnx的12项保护继续核对。

## 预算与平台边界

- Windows五例预计15—60分钟或更长，首次URP/脚本/着色器/原生工具链和重载耗时不确定。不是全量测试或任意追加构建许可；若需显著扩大范围/更长批次，主聊天说明后再核对。
- 建议本轮先完成Windows；Android APK/AAB保持实现与模型/字段验证，明确未实际构建/设备运行。若用户希望追加Android，另说明约15—60+分钟IL2CPP构建、平台切换/恢复及设备范围后授权；不能把当前Windows授权扩大到它。
- Windows完成后交原验收聊天补验真实证据、关闭实际覆盖的AC；仍缺必要证据时继续待验证，不自动降低标准或清理任务。

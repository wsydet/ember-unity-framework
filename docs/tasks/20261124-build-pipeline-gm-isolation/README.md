# Ember 构建管线基础、环境配置与 GM 隔离

2026-11-24，Asia/Shanghai；完整模式，当前 Ember 维护工程独立验收。

**本地实现及独立验收通过，完整证据归档和本任务临时清理均已完成。** 当前交接入口为 [handoff.md](handoff.md)，最终判定为 [V3 独立验收](acceptance-v3.md)。未提交、未保存/Bump 模板、未发布或升级消费项目。

## 交付结果

- 新增独立设置页 `Project Settings > Ember > Build`，唯一菜单 `Ember/Build/构建管线`。配置、预检和打包使用现有 Unity 平台、有效 Build Profile 与场景登记，不复制另一套场景和平台状态。
- Environment 默认 `dev / Dev`，具有稳定 ID、显示名和参数，可通过项目配置扩展。Environment 与 `Dev / Release` 为两个独立维度；Dev 环境可以打 Release。
- `AppVersion` 为三段，`ResourceRevision` 为非负资源修订号，自动组成四段 `ResourceVersion / BuildVersion`。独立 `BuildNo` 只在构建成功、临时设置恢复和权威成功状态提交完成后持久化。
- 构建前校验版本、目标、场景、输出及调试选项；临时字段写前登记 journal，逐字段应用、回读和恢复；失败/取消不推进编号，合法 Profile 保存和跨域具名恢复有相关验证。
- GM 采用编译条件和执行门控，覆盖启动、旧/新页面、命令注册/执行、控件回调、手势、收藏及直接写接口。普通 UI 初始化、背景和帧率策略保留。

| 实际运行位置 | Environment | GM 行为 |
| --- | --- | --- |
| Unity Editor | 任意，构建页选 Dev 或 Release | 保留调试体验 |
| Development Player | 任意环境 | GM 可用 |
| 非 Development Player / Release | 任意环境，包括残留 `GAME_DEBUG` | 无 GM 入口、可见/命中表面及执行副作用 |

GM 类型、Binding、GUID 和相关资源为兼容保留；本次没有实施全面资源裁剪。

使用说明以 [公共构建手册](../../../Packages/com.ember/Documentation~/manual/build-pipeline.md) 为准；base 的 [GM 接线说明](../../../Assets/Game/Documentation/base/soft-glass-ui.md) 仍是当前 Assets 维护源，尚未正式保存或封存到模板。

## 验证与修复

Windows64 / Mono，Unity `6000.5.4f1`，四个有效 base 场景；Android 本轮未实测的限制由用户明确接受。

| 用例 | 真实构建及运行 | 验证编号 |
| --- | --- | --- |
| P1：dev × Dev | 通过 | 1 |
| P2 初次：dev × Release | 构建成功，后续运行发现 I3-001；失败历史保留 | 2 |
| P3：i3qa × Dev | 通过 | 3 |
| P2 修复重建：dev × Release | 通过 | 4 |
| P4：i3qa × Release，真实 Player/Quality 覆盖 Profile | 通过 | 5 |
| P5：Unity 原生非 Development + `GAME_DEBUG` | 通过；无虚构 metadata，编号不推进 | 不分配 |

共六次真实 BuildPlayer，五份最终通过运行样本；原生构建累计约 435.406 秒，不将配置、桌面及暂停等待计作构建耗时。P1—P4 请求、包内与运行 metadata 对账一致；P5 没有新管线信息仍受 GM 限制。初次 P2 的运行验证在构建事务之外，编号 2 已正常提交，不回退；修复重建使用新编号。

| 问题 | 结果 |
| --- | --- |
| V1-001：Profile 临时字段经正常保存后持续恢复失败 | I2 修复合法持久应用态识别和局部恢复；V2 独立关闭；第三值/额外内容保护保留 |
| I3-001：通用 CompleteShow 重置 CanvasGroup 后 Release GM 再次显现 | 仅抑制 GM 自有渲染/输入表面；修复 P2、P4、P5 的 DLL、运行与截图互证，V3 关闭 |

本轮已通过 Unity MCP 主动编译、域重载和程序集核对，移除临时 witness 后再次编译确认。I1/I2/V2 的相关定向测试、恢复探针和实际 Player 证据分别记录，不冒称全量测试。V3 工具撤下后只做静态/离线复核，复用了仍匹配的本轮编译证据，没有未完成的新代码编译请求。

## 恢复与实际边界

- 50 项备份路径及原不存在性、12 项用户保护文件均匹配；版本、开发选项、宏、活动配置、场景、偏好与草稿恢复。临时 witness/Profile 已移除，正式配置/State 恢复原不存在性，所有验证 Player 已退出。
- 原全局列表的失效 `TopdownArena` 项已按要求恢复其原磁盘字节。后续正常打包需修正该失效引用或使用有效 Build Profile；工具不会悄悄修剪用户列表。Unity 对失效场景的后续内存 enabled 读数与磁盘记录差异已单列留证。
- 两个原 Git 干净 URP 资产只恢复了已识别的原生派生缓存；没有原 raw SHA，不宣称它们具有逐字节备份证明。
- Android APK/AAB、Windows IL2CPP 及其他平台未实测。原生 Unity Cancel 按钮、提交后镜像故障未新增动态注入；完整物理长按、触屏和所有旧 GM 控件未逐项重演。P4 精确 Snapshot dirty 时点缺失，未拼造完整单次时间线。
- Windows 实际 `Application.version` 采用三段 AppVersion；EXE 的 PE 文件版本保留 Unity 引擎版本，不宣称它等于 AppVersion 或四段资源版本。
- 最后 Console 为 0 错误、3 条已记录告警；没有清空 Console 冒报零告警。验证二进制包含临时 witness，仅作证据，不是发布包。

## 记录与证据

- [需求 R1](requirements.md)、[设计 D1](design.md)。
- [I1 实施](implementation.md)、[I2 Profile 修复](implementation-i2.md)、[I3 Windows 验证](implementation-i3.md)。
- [V1 原始验收](acceptance.md)、[V2 定向复验](acceptance-v2.md)、[V3 最终独立验收](acceptance-v3.md)。
- [当前候选文件指纹](candidate-files.json)、[归档登记](archive.json)。
- 完整归档清单（原路径 `../../../.utmp/ember-task-archives/20261124-build-pipeline-gm-isolation/archive-manifest.json`）：3,940 文件，逻辑大小 2,430,098,708 字节，含全部任务原件和六份启动镜像。
- 归档清单 SHA-256：`4fc2dccaab75836ba26489ddfb0a2bd3b848a6902f36f57ae98d9cf4d4160ee1`；逐文件大小/SHA-256 已核对。归档验证回执（原路径 `../../../.utmp/ember-task-archives/20261124-build-pipeline-gm-isolation/archive-verification.json`）。

归档受项目 `.gitignore` 的 `.utmp/` 规则保护，没有加入 Git。原始日志、截图、构建产物、备份与历史检查点完整保留；当前正式记录是唯一有效交接，归档内 handoff 为收束前历史快照。仅本任务 `.utmp/ember-workflow/20261124-build-pipeline-gm-isolation/` 已清理，见[清理回执](cleanup.json)；归档、原启动镜像、隔离验证 AppData 和其他任务资料保留。

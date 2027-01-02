# RV0102 项目中心结构迁移与模板整理

维护工程为 ember-unity-framework，起点为 main 上的 c924a0a8515fcb37a167a0276ff295ba2b6a9abd，框架版本 0.38.1。用户授权逐模板加载、结构迁移、保存、恢复原模板，以及在选择和契约保持不变时签收作者默认扩展绑定。未授权封存、发布或提交。

## 交付

- R1 使用 [项目中心结构迁移](../../../Packages/com.ember/Documentation~/maintenance/project-operations.md#模块脚本和场景标识的结构迁移) 进行受限保存。普通保存保持原有约束。结构草稿需另行授权封存后才能继续修改或交付。
- R2 按职责整理两个 Player 和一个 Narrative。所有移动都带原 meta，程序集边界保持不变。
- R3 [项目独立 Rainbow Folders 规则](../../../Assets/Editor/EmberRainbowFolders.asset) 共 99 条。在当前编辑器已选中，其他工作站可在 Rainbow Folders 的 Current Ruleset 中选择。场景只追加 EditorOnly 规则根和末尾引用。
- R4 已恢复 platformer-2d 和 EmberEmpty 场景。原工程的项目扩展覆盖、构建场景清单和登记文件保持不变。本轮发现的技能旧路径已在后续文档修订中处理。

## 验收

| 模板 | 版本 | 移动脚本 | 场景 | 对照文件数 | 内容哈希 | 项目中心保存操作 |
|---|---|---:|---:|---:|---|---|
| base | 0.13.11 | 0 | 3 | 502 | `d03b4a9933f097e7436f2585f12c1f84` | `206633dfca0915a37bcbe225e9d08e46` |
| hidden-object | 0.4.3 | 0 | 5 | 866 | `060d4edeb0330c37e37785e7f6765a46` | `edda4f23e85b042de0a8fb3ec52aa52d` |
| lane-defense-2d | 0.2.11 | 0 | 4 | 546 | `bdc589205fa0cc36ae70d84f04adbba5` | `1669871e164966685b54a2f975e01008` |
| platformer-2d | 0.14.14 | 70 | 4 | 1264 | `de4d136526766d461aa3221617507ce5` | `a92b6cb5aa4c84c8749eff00df758be8` |
| source3d-2p5d | 0.7.13 | 0 | 4 | 524 | `083816d169367f1eff4ef7e715a4f140` | `71b47956c6146267074fd25c79a32aa0` |
| topdown-2d | 0.2.13 | 16 | 5 | 702 | `7b15533817a31a300d8687e852244999` | `c01f29d9a4899d09944c8c65d874d217` |
| ui-game | 0.3.13 | 0 | 5 | 530 | `0036a087fa716ad0809f9b25e7694239` | `58f71a95276bff959330975c396c6360` |
| visual-novel | 0.23.16 | 36 | 4 | 958 | `5c4b550b2b738e0a61a7af9a92db38b8` | `8abc7d5cfc91c01b28b9c916610a7a9a` |

- AC1 已用原独立封存清单核对脚本、程序集定义、场景及其 meta 共 5,892 个文件。按仓库 v1 规则归一化换行。移动的 122 个脚本保留 GUID。对照模板版本、旧封存哈希、父指针及历史声明均未变化。
- AC2 逐场景将原文件与预期的白名单增量比对，34 个场景中旧对象与父子关系一致。Unity 预览验证 249 条规则。没有逐个窗口人工验色。
- AC3 Unity MCP EditMode 任务 `e1864ef7acb54658b195cba5ba528aac` 共 40 项通过。覆盖两个迁移校验器和两项维护回归。未做全量、发布、消费端或 PlayMode 测试。
- AC4 每个保存结果均核对项目中心记录、磁盘和编辑身份。首次由 visual-novel 切到 hidden-object 时构建场景登记校验阻断，已完整回滚并恢复。后续经 topdown-2d 切换成功。最后加载 `d4833ad0cce3a2e3fdef5dd60acb7554`，场景恢复 `860036202f1d11fd7fa950de6b02c347`，已观察编译完成和域重载，控制台无错误。

本地证据归档在 `.utmp/ember-task-archives/RV0102/`。复核由总控执行，F、H、Scene、Moves 分包负责目录规则、场景工具、场景白名单、脚本迁移检查及相关单测。

## 路径引用后续修订

上表保留首次结构保存的回执。后续核查 8 个模板，修正平台跳跃 3 份技能参考文件、视觉小说 4 份文档和 2 份技能文件，另修复仓库文档的 16 个失效链接。旧交付清单、哈希记录和历史证据保留原文。

| 模板 | 修订后内容哈希 | 保存回执 |
|---|---|---|
| platformer-2d | efb64c22af1c08e1e9c43cd260dad749 | c1c6f9ee3ede689a15e2ca019e245323 |
| visual-novel | 613442098934f8065a0dd5f501e7fee2 | b78a5a09433c0f2f9275f8192c2d04a7 |

项目中心按实际移动清单反向核对引用，旧封存及模板版本保持不变。43 项相关 EditMode 测试通过，任务 ID 为 4a403db0fe6b4580b66db8eddd3e8099。视觉小说技能的确认测试仅做 Python 语法和路径检查，未运行会创建假工程的测试。修订结束时恢复本轮起点 platformer-2d 的 FrameworkScene。

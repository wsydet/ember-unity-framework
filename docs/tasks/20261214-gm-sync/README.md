# 20261214-gm-sync · GM 控制中心模板同步

本记录描述本地项目中心的同步结果。GM 面板提交仅包含 Assets 下的维护源和任务记录。八个模板的封存清单同时包含先前未提交的其他业务变化，快照、封存清单及编辑身份留在本地，单独检出 GM 面板提交不会获得下列模板版本。

2026-12-14，简化模式续接 GM 精修与页签任务。用户授权同步八个模板，选择 A 保护草稿后切换，并明确允许重载三个动态字体资产。基线 main b36f3fe8e 加未提交修改，embedded Ember 0.33.0，Unity 6000.5.4f1。

## 交付与自检

- AC1 通过。通过项目中心加载 base，在 Assets 迁移 11 个 GM 文件，页面仅更新入口尺寸，保留各自图层遮罩。Save、patch Bump，按继承顺序 parent_sync 六个子模板，逐次检查 AcceptParent 路径集合。visual-novel 的父基线 0.13.8 与当前基线还相差 12 个其他脚本，为限定范围单独加载并 Save、Bump 这 11 项，未推进其父指针。后续完整父同步仍需核对遮罩与旧脚本差异。
- AC2 通过。八个模板各 11 文件逐个 SHA-256 校验。六个子模板与 base 一致，visual-novel 与原 GM 修改备份一致。封存哈希与实时内容哈希一致。
- AC3 通过。恢复活动 visual-novel 和 40 项非本轮草稿。五个业务目录 1956 文件及侧边 meta 与切换前磁盘备份比对无差异，无额外文件。Skill 文件一致，安装状态记录由加载流程更新。按授权放弃 FrameworkScene 内存变化，原路径已恢复，场景 clean。按授权对三个字体执行定向导入并卸载重读其动态图集，保留磁盘原文件和原纹理备份。未全局保存。
- AC4 通过。Unity MCP 在两次 Load 和三次维护源切换后主动请求编译。首次加载断连恢复后按原 ID 查证并补发编译请求。核对编译完成、域重载和 Console，运行程序集 MVID 依次为 7fb55c35-383d-4d77-ba9d-75e3c40bd19a、a93df686-cb02-4597-ba18-9936bba3ef86、80cbe521-22fd-45b2-b1cc-b6bf6738ec93、ae89bb96-5825-4544-9487-198c3ad44166、a23ba493-d4ef-4aa0-b276-b6786cbf2c38。最终非编译、非更新，Console 错误 0。重新读取活动预制体，入口 48、缩放 1、圆面 34、三个页签、滑块 SquareTop 关闭。未逐模板 Play、全量重测、提交、推送或发布。交互验证见 [页签精修](../20261214-gm-tabs/README.md)。

## 封存版本

| 模板 | 版本 | 父基线 | contentHash |
|---|---|---|---|
| base | 0.13.10 |   | aa8041fd4f3e2b6cb9822a1f8fe38571 |
| hidden-object | 0.1.11 | ui-game 0.3.12 | cc8ade485c6a632ac8d0f25b33e19e1d |
| lane-defense-2d | 0.2.10 | base 0.13.10 | 0156992a372eebb7667aa486721a03d7 |
| platformer-2d | 0.14.10 | base 0.13.10 | 61bcb6554242597396482a411870ca2b |
| source3d-2p5d | 0.7.12 | base 0.13.10 | b01046c57bd875f2b427285b2cf68e02 |
| topdown-2d | 0.2.10 | base 0.13.10 | 3079b1d16704416dbca7aaeef6d616cc |
| ui-game | 0.3.12 | base 0.13.10 | c109f757c2bd564196907584205622ce |
| visual-novel | 0.23.12 | base 0.13.8 | 39944a96db184168ac348fd9f3146a59 |

## 项目中心回执（均 completed）

| 模板 | 动作 | operationId |
|---|---|---|
| base | bump | 59e4e927d4cb46689d0d34cf41322ac3 |
| visual-novel | bump | da1b9dc970c94a098a3a7e1c642b5cd5 |
| base | load | b88c731e8f524496a070e6cf2790f757 |
| visual-novel | load | 48ddfe4af23e4b4e9dd9746d8a876224 |
| hidden-object | parent_sync | 14f395a03fd54cd7b56870f1525c8644 |
| lane-defense-2d | parent_sync | e17c44f10f624b97af2580e36412f768 |
| platformer-2d | parent_sync | 1a9eb91b234344afa76b91270e1e968e |
| source3d-2p5d | parent_sync | fae4444199634a0daf90a9e2d47df40c |
| topdown-2d | parent_sync | f2ea4fbe90234f688ae9292a52cec95e |
| ui-game | parent_sync | a06b74d8dd13431eb4f099c33a580248 |
| base | save | 6b6b8f2d62a6431bbb3bbda911bf1040 |
| visual-novel | save | 3a80331c03e443cdb4a2a31c5fb3bfc9 |
| base | scene_restore | 4f30587727954455bbbb63de5e323b8a |
| visual-novel | scene_restore | a78acf7a62e44bccb04aaab06b304165 |

完整证据在仓库本机 .utmp/ember-task-archives/20261214-gm-sync/evidence.zip，含 *.result.json、预览、请求、files.csv 校验清单、disk 和 original 原始备份。仅限本机查阅，避免直接整包覆盖工作区。

SHA-256  1F539049DCBB28A579EA9346251E24E99B98C728225194097B2F1D7E552B8414

本地自检完成，归档已核对。

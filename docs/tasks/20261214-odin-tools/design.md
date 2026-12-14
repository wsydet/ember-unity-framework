# 20261214-odin-tools · design r1
2026-12-14 /root/design，依据 handoff r1，基线 b36f3fe8e。以下为方案，未实施或验收。
- R1/AC1 在 Packages/com.ember/Basic/Editor 新增仅 Editor 的共享绘制助手，用实际 SirenixEditorGUI 分组、标题、提示和统一主操作样式。两窗保留 EmberEditorWindow 的生命周期、语言切换和 DrawContent，按需调用助手，避免更改其余窗口。核实程序集依赖，配对布局并恢复颜色、禁用状态、标签宽度。中英文及最小宽度检查，长文本换行或截断带提示。
- R2/AC2 ImageBatchSettingsEditor.cs 64 起保留滚动区与固定底栏。单元标题保留 isEnabled 折叠、路径定位和排序删除，窄时分行。按通用设置、平台覆写、应用分区，保留 ToggleProp 条件和 Apply 原逻辑。不迁移数据或改 JSON。结构变化推迟到循环结束并保持 Undo、脏标记，避免删除或导入中途改变绘制顺序。核对 Assets 快加、单元增删排序、JSON 往返和各平台条件。
- R3/AC3 BatchRenamerEditor.cs 110 起按规则、目标、预览、执行组织。前后缀窄时纵排。保留三菜单及验证、拖放和选择清空时缓存处理、文件夹优先及警告、PendingTargets、无目标禁用、ExecuteRename。检查前后缀下划线和起始编号补零，切换目标核对按钮文案。
- R4/AC4 按 unity-validation.md 用 MCP 请求编译并确认本轮重载，打开两窗检查截图、交互与 Console 布局错误。仅用临时数据验证可逆操作，真实资产批处理禁用，未动态验证项列明静态证据和限制。回退只撤销本次两窗和新助手及其 meta。

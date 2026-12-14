# 20261214-odin-ui · design r1
2026-12-14 /root/design，依据 handoff r1 与当前 Basic/Editor 源码。保留两批未提交工作及原配色板 meta。仅方案，未验收。

三窗沿用 EmberEditorWindow 和菜单，限绘制层复用 EmberOdinToolGUI 分组、Message、PrimaryButton 及 L10n。窄窗长按钮换行、工具行拆行、长内容滚动，确保早退也闭合布局并恢复 GUI 状态。

- R1/AC1 FontReplacementTool.cs 69 起。配置、批量替换、Legacy 转 TMP、尺寸适配分区。保留场景和预制体两个独立动作的缺字体提示，禁止把同一限制扩至转换及适配。核对场景替换更新上次字体与排除词、右键快捷项、Undo、标脏及结果弹窗。
- R2/AC2 LayoutHelperEditor.cs 62 起。偏移向量与两项图标操作使用 GUIContent 重载。面板无选择均禁用，单选复制偏移，多选打组，保留名称、数量和上次偏移。右键复制仍按 activeGameObject 校验。核对选择刷新、长名显示、父子关系与撤销逻辑。
- R3/AC3 EmberPaletteWindow.cs 160 起。以 palette-before.txt 对照，保留实时预览和色块自绘，分区展示草稿、过滤、内置及自定义列表。保留取色、互换、整组与三格式复制、收藏、预览/编辑、另存、更新及确认删除。避免过滤中变更集合导致布局错位。保持 Ember.Basic.Palette.v1、收藏 ID 和 JSON 结构。无目标色块复制，有目标仅对可编辑场景 Image/TMP 应用并保留各自 alpha、Undo 和预制体覆盖。
- R4/AC4 按 unity-validation.md 用 MCP 确认本轮编译重载，实际打开三窗检查窄宽、中英文、可用状态及 Console，留证。禁止写场景、资产或偏好，避免触发 Save、应用和批处理，语言验证也须避免偏好写入。写操作用源码差异核查并标明未实测。回退只撤本批差异。

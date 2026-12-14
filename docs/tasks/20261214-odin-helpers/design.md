# 20261214-odin-helpers · design r1
2026-12-14 /root/design，依据 handoff r1 与当前 Basic/Editor。仅方案，未验收。

四窗沿用 EmberEditorWindow、原入口和 L10n，限绘制层复用 EmberOdinToolGUI 分组、Message 和 PrimaryButton。窄窗长标签拆行，列表滚动，保证 GUI 状态恢复和布局配对。

- R1/AC1 ShadowGeneratorTool.cs 94 起。颜色、二维偏移、排序差值与公式单独分组。保留选择变化时按自身 SpriteRenderer 筛选、计数、逐行定位及无目标禁用。区分字段变更和关窗写偏好、点击生成更新静态快捷参数。保留右键生成/移除和 Undo。
- R2/AC2 ColliderSnapperEditor.cs 87 起。保留六方向枚举顺序及快捷项、层掩码、间距、最大距离、线框开关。参数变化刷新预览和 SceneView，保持场景回调订阅与注销、2D/3D 检测、实际贴合及 Undo 原逻辑。
- R3/AC3 ColliderHelperEditor.cs 51 起。分列 2D 填充与场景 Gizmos 状态、图标和下一步动作。保留透明度判断、上次透明度偏好、场景视图开关及右键校验。明确 Gizmos 影响场景视图整体，验证无活动视图的显示。
- R4/AC4 ConsoleLogExporter.cs 91 起。采集状态、过滤、导出和列表分区。保留暂停/继续、清空、自动滚动、等级、文本、标签及禁用标签过滤。容量 100–50000，列表只显示过滤后末 500 条，行底色与文字同一行，避免消息到达改变同轮布局。保留订阅生命周期和全部/过滤导出，快捷导出仍读 Editor.log 末 100 行。
- R5/AC5 按 unity-validation.md 经 MCP 确认本轮编译重载，实际核对四窗双语、窄宽、状态和布局错误。事前记录选择、语言、偏好键存在性和值，尤其 Ember_ShadowColor、Ember_ShadowOffX/Y、Ember_ShadowOrder，关窗后精确恢复。禁止真实场景和资产写入，不清空或导出用户日志，截图避开日志正文，证据只记状态与数量。写操作据源码差异核查并列明未实测。回退仅撤本批差异。

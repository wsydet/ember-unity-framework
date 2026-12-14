# 20261214-odin-helpers 独立验收 r1
2026-12-14 上海 /root/check，handoff r3、design/build r1。Unity 6000.5.4f1 实例 dfae45d36eab59e6。AC1 有一处待返工，其他本批检查通过。

- AC1 / P1。shadow-cn.png 400×480 无选择时禁用。场景内无 SpriteRenderer，临时选择 SnakeHead.prefab 中 SnakeHeadModel，确认选择 1 项并出现定位和生成按钮。shadow-en.png 显示单项就产生滚动条，图标远离行名。将同一临时目标行复制到 3 项，shadow-list.png 只能看到第 1 项。GUIViewDebuggerHelper 实测 GameObject Icon 在 x26 y220，宽 20 高 258，单行分组高 276，三个名称 y220、503、786。ShadowGeneratorTool.cs 中 GUILayout.Label 只约束宽度，应显式限高 18 至 20 并复验多行、图标对齐。未点击生成或移除。
- AC2 通过。snap-cn.png 与 snap-en.png 400×500。遍历枚举，显示左、右、下、上、后、前，默认向下、全部层、间距 0、检测距离 10，点击预览开关后 false。SceneView 订阅和注销、实际贴合及 Undo 静态核对。
- AC3 通过。helper-cn.png、helper-en.png 400×350。SerializedObject 核对 Physics2DSettings 缺少 m_GizmoColor，实际显示不可用且按钮禁用。当前 SceneView 存在，drawGizmos 为 true，提示作用于所有 Gizmos 且动作是隐藏。无视图及支持该字段路径静态核验，未切换。
- AC4 通过。日志临时实例创建同次调用内取消采集订阅并确认缓存 0，仅直接回调注入模拟记录。容量 510，收到 515 条后保留 510。模拟禁用一个标签后匹配 509、显示最近 500 条，自动滚到底，时间与警告、错误正文同底色行（logs-cn.png）。点击暂停，模拟新增被忽略。关闭信息、文本 SAMPLE 和标签 SimUI,SimHidden 组合筛选后两条（logs-en.png）。直接调用 ExportLogFile 写任务目录 sim-all.txt 和 sim-filtered.txt，前者含禁用标签说明及全部 510 条，后者仅警告与错误两条，类型、堆栈、总数正确。点击清空模拟列表为 0，继续按钮状态生效后立即解绑关闭。未读用户日志、未写桌面、未启动外部程序。
- AC5 已核对加载 MVID ae6fa653-18f4-4863-854a-e9880156de5e。git diff 核对菜单及核心逻辑。临时窗口已关闭，Ember_ShadowColor、Ember_ShadowOffX/Y、Ember_ShadowOrder、Ember_EditorLanguage、Ember_LastPhysics2DAlpha 前后均不存在，选择前后均空，活动场景 isDirty=false。只读取 Console 计数，warning/error 0。

## 独立复验 r2 · 2026-12-14 上海
AC1/P1 修复通过，MVID 2c194ef7-3c29-4ff8-bcd3-99b3121b3240。400×480 中文 shadow-cn-r2.png，临时列表引用四个已有 SpriteRenderer，全部四行可见，图标对齐，短行分组高度由 276 降至 38，定位按钮 70×20。280×520 英文 shadow-en-r2.png，第二行临时借用长名对象 NovelFlashPreferenceValue 检查布局，名称在 144 宽内分两行，分组自动增高至 50.03，未遮挡按钮及相邻行。第一行 SnakeHeadModel 定位按钮实际接收 MouseDown/MouseUp 均为 true，未独立读取 Ping 高亮动画。未生成阴影或更改任何目标。关闭后核对六个偏好键均仍缺省、选择为空、场景未标脏，Console warning/error 0。其余项沿用 r1。

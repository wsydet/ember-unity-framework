# 20261214-odin-helpers · 实施 r1
2026-12-14 上海 /root/build，handoff r2、design r1，main b36f3fe8e。仅 Basic/Editor 四窗接入 EmberOdinToolGUI 和双语标题，保留菜单及前四批工作，待独立验收。

- AC1 ShadowGeneratorTool 分组显示颜色、偏移、排序差及公式，目标数量、空态、定位和固定生成按钮。保留偏好读写时机及快捷参数，关闭窗口时补基类注销。
- AC2 ColliderSnapperEditor 贴合与场景预览分区，六方向沿用原枚举顺序并补中文。选择变化也刷新预览，保留参数刷新、SceneView 回调和注销，关闭窗口补基类注销。
- AC3 ColliderHelperEditor 双区域状态、图标和下一步动作。MCP 只读确认本项目 Physics2DSettings 缺少 m_GizmoColor，旧切换逻辑此时直接返回，面板现明确提示不可用并禁用该按钮。支持时沿用原显示判断和切换方法，不改用其他物理字段。无活动 SceneView 时提示并禁用对应按钮，明确 Gizmos 影响场景视图整体。
- AC4 ConsoleLogExporter 分区展示采集、过滤、导出和列表，Layout 固定最后 500 条匹配记录，时间、正文与底色同一行，保留自动滚动。原快捷导出调用 ReadEditorLog(tailLines: 100) 未改，其底层实际读取最后至多 200 行再跳过空白，未改为严格 100 条。未清空、导出或收集用户日志。
- AC5 四窗菜单属性及分别从 UpdateTargets、UpdatePreview、Toggle2DFill、OnLogReceived 起的处理区与原文一致。git diff --check 无错误，未找到直接对应测试。Unity MCP dfae45d36eab59e6 refresh_unity scripts compile=request，Unix ms 1797207955220 编译结束、1797207962806 重载结束，idle、无更新无待重载，Console warning/error 0，新模块 MVID ae6fa653-18f4-4863-854a-e9880156de5e。日志自检使用独立临时实例，先注销订阅确认空缓存，仅注入模拟数据。容量 600 收到 601 条保留 600 条，后 500 条首项正确，新增模拟警告不改变当轮快照，等级、文本及标签组合过滤命中 1，加入禁用标签后 0。临时实例已销毁。

未写真实资产、用户场景或偏好，未实际切换物理设置或 Gizmos，未执行生成、贴合及文件导出。实际界面和交互待独立验收。未提交或发布。

## 实施 r2 · AC1/P1
2026-12-14 上海。依据 check r1 和 shadow-list.png，仅在 ShadowGeneratorTool 目标行给图标预留 20×20 的独立区域并用 ScaleToFit 等比绘制，避免按图源高度排版。定位按钮限定 70×20，仍调用 PingObject(target.Obj)。静态核对长名使用可变高度的 wordWrappedLabel 和完整名称提示，行本身不限高。
Unity MCP 同实例 refresh_unity scripts compile=request，Unix ms 1797208170577 编译结束、1797208179331 重载结束，idle、无更新无待重载，Console warning/error 0，新模块 MVID 2c194ef7-3c29-4ff8-bcd3-99b3121b3240。git diff --check 通过。实际多行、长名及定位交互待独立复验。

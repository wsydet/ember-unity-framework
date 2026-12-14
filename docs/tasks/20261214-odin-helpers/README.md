# 20261214-odin-helpers 第五阶段
2026-12-14 上海，框架 b36f3fe8e，Unity 6000.5.4f1，Odin 4.0.3。用户继续完整模式，/root 调度 design、build、check，框架独立验收完成。
接续[第四阶段](../20261214-odin-scene/README.md)，16 个窗口均复用 EmberOdinToolGUI，保留菜单和核心处理。
[阴影](shadow-cn-r2.png) · [碰撞体贴合](snap-cn.png) · [可视化](helper-cn.png) · [日志](logs-cn.png)
[设计](design.md) · [实施与编译](build.md) · [逐项验收及限制](check.md)
阴影行高问题已修复复验。原 2D 填充依赖的 m_GizmoColor 在当前项目缺失，显示不可用。未实际生成、贴合或切换场景显示。模拟导出 510 条与筛选后 2 条，原始模拟文件仅留本地包。未测试桌面快捷导出，保留历史读取逻辑。未提交发布。
本地完整证据包 .utmp/ember-task-archives/20261214-odin-helpers/evidence.zip SHA256 63F116A34D6AC5FFEA4099A83478D259E30CB3CFDBFAF35E83C5BF164C257DD1
已清理本任务临时工作目录，保留证据包。

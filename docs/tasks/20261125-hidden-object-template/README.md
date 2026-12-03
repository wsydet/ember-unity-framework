# 寻物游戏模板：完成记录

任务 `20261125-hidden-object-template` 于 **2026-11-26（Asia/Shanghai）** 按用户最终确认的 **R3：仅 Unity 编辑器验证** 完成。方案、实施及独立验收分对话执行；A4 独立验收 **17 项通过、0 失败、0 待验证**，详见[验收记录](acceptance.md)和[需求基线](requirements.md)。

## 交付与使用

正式模板 `hidden-object`（寻物游戏），父链 `hidden-object → ui-game 0.3.2 → base 0.13.2`，当前版本 **0.1.0**。普通 Save `5776a3fc42436bf758fab85fd1510780` 已完成，内容 hash 为 `ccf1c8eeeb2f39e87fe184dedd9d878d`；活动 Assets 与保存快照的 1226 个文件一致。

- 在当前框架项目打开 [FrameworkScene](../../../Assets/Game/Scenes/FrameworkScene.unity)，进入 PlayMode：首页→选关→寻物→结果。
- 制作入口：`Ember/HiddenObject/寻物制作中心`。物品库、标签、池、任务、章节与种子预览的用法见[模板手册](../../../Assets/Game/Documentation/hidden-object/README.md)和[制作操作](../../../Assets/Game/Documentation/hidden-object/authoring.md)。
- 两章共三关，配置位于 `Assets/GameResource/Resources/Config/HiddenObject/`；示例使用 12 个中性自有物品，不迁移旧工程美术。
- 消费端扩展位置与生命周期见[扩展说明](../../../Assets/Game/Documentation/hidden-object/extension-lifecycle.md)。本次为本地模板编辑态交付；**未 Bump/封存、未提交推送、未发布或部署消费项目**，不把普通 Save 当成发布。

模板包含横向浏览与物品命中、1/2/3 条任务、逐条补位和整组推进、组合标签/一物多任务、整关随机生成与诊断、计时压力、提示/加时/清除、章节解锁和长期进度，以及可视制作工具。具体实现与修复见[实施摘要](implementation.md)。

最终资源的编辑器验证画面（1280×720，中性示例）：

![寻物模板编辑器验证画面](evidence-media/editor-gameplay-1280x720.png)

## 验证性质与结果

I10 从正式 Framework 入口，通过真实 InputSystem/EventSystem/Physics 路径在编辑器完成三关（3/3、5/5、6/6），并验证失败重玩、跨章、道具、教程、鼠标/触控、边界/惯性、退出重进 PlayMode 后的统计/设置读回和未完局从头开始。制作窗口通过真实 IMGUI 控件、绘制记录及窗口渲染完成筛选→批量→池→任务→预览→错误定位修正→保存/Undo/冲突恢复。

A4 在新隔离档从正式入口动态复验两项最终 Prefab 修复，并独立核对三关、存档、制作链、画面与原始方法。活动/保存、源码、父快照、15 项设置/字体/URP guard 及原档指纹匹配。

编辑器帧测量（2560×1440、目标66 FPS、VSync0、每组240个不同帧，Ultra 7 265KF / RTX 5060 Ti）：

| 物品数 | 中位帧间隔 | P95 帧间隔 |
|---|---:|---:|
| 160 | 15.1951 ms | 18.9654 ms |
| 300 | 15.1829 ms | 17.3995 ms |

以上是编辑器自动化输入和画面检查；虚拟触控、失焦回调模拟、静态加载预演与真实 PlayMode 转场有分别记录，不冒充人工手感、手机真机或独立包结果。用户已取消 Windows 独立包实玩/重启/性能验收；旧包仅为历史，**不包含最后两项 Prefab 修复，不能当作本次最终版本**。历史夹具清理、Odin/网络和 Windows 输入诊断均保留，没有用最终空 Console 改写历史。

## 原稿、证据与恢复

原有设置、偏好键、场景、制作窗口和默认 Windows 存档已保护与恢复。任务前属于 base 的字体及 slnx 草稿保持保护停放，**没有回填到当前 hidden-object**。原始保护包 14349 文件的内容与恢复清单在证据包的 `evidence/protection/i1-before-load/` 中；如需取回，应先核对原模板身份并逐项选择，不能把整份 base 备份覆盖到当前子模板。

完整原始证据、脚本、截图、失败记录、保护备份与历史构建均已本地归档：

- [完整证据 ZIP](../../../.utmp/ember-task-archives/20261125-hidden-object-template/evidence-20261126-041552.zip)：16823 文件，1,172,114,279 字节；逐条 SHA-256 回读通过。
- ZIP SHA-256：`627609e11524eddd83065cfeadecd8420e57d3f7ad5ba7c6da5a9c033be1cdbc`。
- [原始文件清单](../../../.utmp/ember-task-archives/20261125-hidden-object-template/source-manifest-20261126-041552.json)与[归档索引](evidence-index.json)提供路径、长度和 SHA。

验收正文中的 `evidence/...` 指 ZIP 内同名条目。ZIP 内完整 `implementation.md`、`handoff.md`、`acceptance.md` 保留阶段历史；此目录为当前正式交接。证据目录由项目 `.gitignore` 的 `.utmp/` 规则忽略，不承诺随 Git 跨机器同步；分享时应提供本包并核对 SHA。

临时目录清理结果见[当前交接](handoff.md)。

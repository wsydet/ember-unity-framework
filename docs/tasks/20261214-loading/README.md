# 加载进度条安全区比例定位

2026-12-14，任务 20261214-loading，基线 `b36f3fe8e`，简化模式，框架工程自检。

## 范围和结果

- R1 / AC1 全部模板的 `EUILoadingPage.prefab` 都在页面实例上覆盖安全区 BottomCenter 的上下 Y 锚点为 0.15，m_Cg_Progress 的 Y 偏移为 0。未改共用安全区。按用户选择保留 visual-novel 的字体皮肤 GUID、背景和转场。hidden-object 原有定位已一致，仅更新父基线。
- R2 / AC2 未部署消费项目，未发布。恢复 visual-novel、唯一活动场景 FrameworkScene 和工作区原有的 8 份字体修改。刷新后场景无未保存修改，8 个文件的 SHA-256 与备份逐项一致。

## 项目中心封存结果

| 模板 | 版本 | 父版本 | 重算内容哈希 |
| --- | --- | --- | --- |
| base | 0.13.8 | 无 | 56a04762a90a1b74bec71409c94aee2b |
| ui-game | 0.3.9 | 0.13.8 | 0311b20a140a422057e56c740efba4b1 |
| hidden-object | 0.1.6 | 0.3.9 | e0f3f45c8dfecd95eba0d5c28de1fc57 |
| lane-defense-2d | 0.2.7 | 0.13.8 | 1cfe30f65c5d42ec78dd3ec239bf3ed6 |
| platformer-2d | 0.14.7 | 0.13.8 | f7707e7445c374144b73aa6ee979b7f3 |
| source3d-2p5d | 0.7.9 | 0.13.8 | 187827fe829c5f7405a17e332982ebfe |
| topdown-2d | 0.2.7 | 0.13.8 | f9418be8f7da772d06d9b674707d157f |
| visual-novel | 0.23.11 | 0.13.8 | 99b4a476510d6373417069ae1cdd11c1 |

## 验证记录

- Unity 项目中心校验 8 份 Assets 和 7 份 ParentSnapshot，内容哈希、封存哈希、父版本和父内容哈希均匹配，模板图问题数为 0。ui-game 操作 `b83e0bd082464065a7a7f7aaa61a81e9` 提交文件后读取缓存时报元数据变化，未重放写入。重新读取版本、验证目录与后续 hidden-object 父快照均成功。
- 逐份检查 8 份加载页。7 份与 base 字节相同，visual-novel 只改两条锚点属性和一条偏移。Unity 读取两种页面，将对应 RectTransform 参数复制到临时安全区测量。1920×1080、1080×1920、2560×1080、1024×768 的进度条轴心距底分别为 162、288、162、115.2，均为高度的 15%。未做整页 Play Mode 截图、真机或消费端验收。
- base 和 visual-novel 的加载操作分别为 `9f061602f2ad4013a8dc055b350cc939`、`0a72f259d0fb41d18feda8735fd1a66e`。均经 MCP 主动请求编译并确认编译事件、重载、空闲和 Console 零错误。恢复时 UTC 22:56:10 开始编译，22:56:17 结束，22:56:21 进入重载，Core Editor MVID 为 `8c2d6df7-16cf-4cd9-aafc-c5074d25a62c`。场景恢复 `463ffb3518ea4e2d812def0a66e38087` 完成。资源使用普通 Refresh，实际导入次数未测量。
- 已完成。9 个 visual-novel 模板 Skill 的发现副本同步完成。恢复字体后再次核对哈希，清理了本任务的临时请求、预览结果、检查输出及字体备份，项目中心操作日志仍保留。

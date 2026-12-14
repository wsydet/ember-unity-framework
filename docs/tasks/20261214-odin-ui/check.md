# 20261214-odin-ui 独立验收 r1
2026-12-14 上海 /root/check，handoff r3、design/build r1。三窗界面与安全交互检查通过，英文整窗实绘待验证，写入操作仅静态检查。

- AC1 400×600 font-cn.png，配置与四个独立动作完整。无字体时转换及适配仍可用。git diff 核对仅两项替换调用 HasTargetFont，场景替换保存两个上次值。右键、Undo、标脏及处理方法未变。未点替换或转换等写入与原生弹窗。
- AC2 405×440 layout-cn.png、layout-single.png、layout-multiple.png。空选择禁用两项，单选 DefaultCinemachineCamera 名称可读仅启用复制，多选 2 个对象仅启用打组且数量正确。入口、上次偏移、右键验证和处理方法静态核对。未执行复制打组，已恢复空选择。
- AC3 440×480 palette-cn.png。SendEvent 点击互换，HEX 顺序对调。空收藏筛选显示无结果，取消后滚轮至 y982 可见末组（palette-scroll.png）。点击末组对比，滚动回零，实际草稿变为 #012DA6 与 #FBD53C（palette-preview.png）。临时查询 #fBd53c 命中末组并排除首组。530×685 滚至 y400，草稿区仍固定（palette-wide.png）。内存添加一组测试副本，点击编辑并缩至 440，更新与另存均可见（palette-edit.png）。对照 palette-before.txt，DrawContent 以前数据、收藏、目标、应用和复制代码逐字一致。取色、复制剪贴板、星标持久化、保存、删除、应用和撤销未动态执行。
- AC4 MCP 实例 dfae45d36eab59e6 MVID 73ea9ca7-efe7-4d71-b7b6-cac8f35e41ce 对应 build r1 重载。实际绘制通过 GUIView.GrabPixels 留图。窗口已关，Console warning/error 0，语言与配色偏好不存在，选择为空，未改资产或场景。
- 双语限制：EmberEditorWindow.Lang 直接访问全局偏好，设计禁止写入。中文实际渲染，英文采用源码字符串与窗口实际 IMGUI 绘制样式 CalcSize、CalcHeight 核对，未切换全局语言或生成英文整窗图。字体排除提示可换行，宽 362 需高 36.19。窄窗转换按钮需 189.28/可用 362，复制偏移含图标 126.8/367，配色 Copy 41.66/46、★ Saved 63/72、Base 31.83/36。未发现宽度阻断。

## 英文实绘补验 · 2026-12-14 上海
按入口澄清，允许临时切换并精确恢复语言。相同 MVID，三窗英文实绘通过，替代上文英文待验证状态。font-en.png（400×600）提示换为两行，四项按钮无裁切。layout-en.png（405×440）无选择双按钮禁用，图标、文字完整。palette-en.png（440×480）草稿、筛选、按钮和列表入口正常，内置配色名称沿用原始中文数据。原 Ember_EditorLanguage 键不存在，临时切至英文，finally 恢复缺省并关闭临时窗口。独立 MCP 查询确认语言与配色偏好键均不存在、选择为空，Console warning/error 0。

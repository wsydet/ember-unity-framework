# 20261214-odin-scene 独立验收 r1
2026-12-14 上海 /root/check，handoff r3，design/build r1。四窗本批界面与安全交互检查通过。Unity 6000.5.4f1 实例 dfae45d36eab59e6，临时独立窗口 395×490，SendEvent 交互、GUIViewDebuggerHelper 实际绘制检查、GUIView.GrabPixels 截图。

- AC1 通过。apply-empty.png 为未扫描空列表。点击扫描默认 6 项，打开嵌套开关再扫描 41 项（apply-cn.png、apply-en.png）。路径换行显示，行操作与固定批量按钮可见。注入空行被移除，滚轮滚至 y500，数量保持 41。核对代码确认遍历结束才处理行操作，批量保留确认、倒序及重扫。
- AC2 通过。replace-cn.png 无目标且无选择时禁用，四项默认 true/true/true/false。临时指定 m_Btn_GM 源预制体，实际只取得无预览提示，预留区域高 100。有目标后点击四开关变 false/false/false/true，选中两个对象，按钮标明 2 且启用（replace-en.png）。有预览纹理时的显示分支、缓存及替换后层级、Undo 和选择仅按源码核对。
- AC3 通过。finder-empty.png 空输入禁用。直接调用实际 GetAllSceneObjects 得 287，FindByScript(Image) 得 88，回填至临时列表并追加 null，绘制后 88 项。点击定位选择 1 项，点击全选选择 88 项，滚轮至 y500。输入框插入 x 从 Image 变 Imaxge，脚本引用随之清空。见 finder-cn.png、finder-en.png。为避开原生结果弹窗，未点完整搜索，脚本拖入联动、按名称查找回退及 Assets 入口静态核查。
- AC4 通过。missing-empty.png 无目标，实际点击扫描 m_Btn_GM 没有命中（missing-en.png）。为覆盖旧结果清理，向临时列表加入 null 和一个标为 UI Test Row 的模拟行，非真实丢失脚本。重绘后计数 1 且有移除按钮（missing-synthetic.png）。直接切换 TargetObject 到 m_Pgb_TimeScale，不点扫描，绘制后 MissingList.Count 为 0，_scannedTarget 为空，移除按钮消失并提示重新扫描（missing-cn.png）。切回旧目标仍要求扫描。再次注入测试行后清空目标也清空结果。核对 RemoveAll 入口有目标一致性保护。
- AC5 通过。加载 MVID 351ff661-8800-4ab0-8aae-d1283e2ca2de 与 build r1 一致。git diff 核对四窗原菜单与处理范围，除扫描目标及二次检查外核心逻辑保留。未执行应用、还原、替换、删除或原生确认框。语言和选择在 finally 恢复，临时窗口已关闭，独立查询语言键仍缺省、Selection.objects 仍为 0，活动场景前后 isDirty=false，Console warning/error 0。

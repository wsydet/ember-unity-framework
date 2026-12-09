# 第二次原生图集打包崩溃（暂停打包与产品写入）

2026-12-08 19:13:18，新崩溃目录 Crash_2026-12-08_111318694。日志 second-crash-dump-Editor.log 记录 GetRowSize → CalculateImageSize → GenerateAtlasTextures → PackAtlases → PackAtlasOnJob → EmberAtlasService.ApplyChecked:398 → Apply:259。这是 Unity 原生图集纹理生成过程崩溃，不是 C# 可捕获异常；可以确认触发路径，尚不能据此认定底层是某个平台格式、驱动或 Unity 缺陷。

source3d Load 7dd979eb24794a67bdfe695bfa3e647f 与 scene_restore 571410ea22e84306bb716ee414504174 均已正式查询完成，才进行两图迁移067934456626415c93c46315f438a730（completed）、独立SceneUIEventBubbles组与fresh仅该组预览（1目标、2成员、issues0）。之后一次 Apply(plan,true) 触发本次崩溃。早先 execute_code 编译片段类型错误没有执行；修正后该Apply只执行一次。

原Atlas operationId 1f4b96206e3f401fbadbbae03869f77c，正式GetReceipt及持久receipt均为saved / packed=false / packRequested=true / error空。新atlas已保存，m_PackedSprites尚空，不能宣称已打包；未重放。与12:46前次属于同原生Pack路径，但两次不同时间与输入，本次独立保留证据。

用户已重启，框架主进程95368（19:13:40），61152是其导入worker；64028为Unity Hub服务。project/info重核根G:/d.UnityProject/ember-unity-framework，Unity6000.5.4f1。没有再次启动/关闭任何进程。全局Editor-prev.log实际指向CMH启动日志，不能拿来证明本次崩溃；实际新崩溃目录日志才是本次证据。

当前停在正式编辑source3d0.7.6；两图/配置/新atlas是Assets尚未Save/Bump的明确任务差异。151不在当前source3d Assets，短备份.utmp/aat1-151再次核151 SHA全同。没有改journal/快照/缓存，没有清Library、改驱动或切Unity版本。暂停所有打包与产品写入，待主对话决定安全收束；建议保留失败回执，不重放，先主动编译/Console，只读核atlas/导入设置与新候选覆盖，再决定非打包的正式Save/Bump及回base恢复151是否继续，不能将packed=false报告为完成。

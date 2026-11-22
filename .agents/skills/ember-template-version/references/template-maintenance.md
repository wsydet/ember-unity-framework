# 维护步骤与恢复

调用前读取实际包内 `Documentation~/maintenance/project-operations.md`；公共协议是唯一参数与状态说明。本技能没有另一套文件复制/版本修补脚本。

纯编译使用MCP `refresh_unity(scope=scripts, compile=request)`。源码/资源的文件系统恢复需要发现变化时，先通过MCP执行普通`AssetDatabase.Refresh()`，再请求脚本编译；也可在同一execute_code中普通刷新后显式调用`CompilationPipeline.RequestScriptCompilation()`。不要为纯编译默认选all/assets或依赖if_dirty名称，它们在已核MCP实现中会带ForceUpdate。实际引擎导入次数未测量即写未知；零显式Font Import/零新增诊断图不能写成零导入，不扩展字体诊断。

1. 查询 GetCapabilities 与 GetTemplates/GetEditingTemplate，记录实际包/Unity/正式 ID、各模板 contentHash/versionedContentHash/parentVersion/parentContentHash。核真实模板 hash 和父谱系，不按残留目录猜身份。
2. “有改动”包括：当前 editing 的精确保存差异、非当前模板已经正式保存的 unsealed 内容，以及父基线漂移。建立父先子后的依赖顺序。Assets 属于其他模板时拒绝 Save；不为处理非当前 unsealed 模板先 Load。
3. 当前模板有已授权作者改动时，先保护原始字节、目录与根外 meta、存档、Skill state/owner；按 save 预览检查逐路径增改删。dirty 作者资产若要保存，具名独立持久化并重新 Preview；未知导入 dirty 和其他草稿不代存。确认投影只含授权内容后 save 一次。
4. content!=sealed 才 bump，默认 parameters.versionPolicy=seal_changed、bumpField=2。普通 Save 不等于封存；封存完成再按显式 template_skills 同步发现副本。需要内容不变也升版时用 explicit_target 和具名 targetVersion，重入同目标不再递增。
5. 父级成功后仅对子树中基线改变的模板重新 Preview parent_sync。无冲突采用正式推荐；冲突填写 choices 的逐路径 KeepChild/AcceptParent，不能默认全部接受父级。子内容变化由 ApplyParentSync 原子 patch；仅指针变化不 Bump。已保存未封存的非当前模板先封存，再同步其后代。
6. 正在编辑的子模板若父同步后变 stale，保留作者内容；reload 是独立 load 子操作，不能说与父同步同一事务。无需 Assets 自有迁移的子模板不机械 Load/Save。需要迁移时从 Assets 经正式保存封存。
7. 每子操作独立 ID；批次清单引用原结果与实际身份。重载后查询，不用新 ID 重做未知写入。failed_rolled_back 要核原字节；recovery_required/interrupted_unknown 保留现场并停止依赖写入；committed_cleanup_pending 只处理清理，不能重复版本动作。

实际Load需要绑定原/目标有序SceneSetup。原路径缺失时明确open_target_setup，不能默认遗漏；dirty、用户Untitled或任何PrefabStage先按既有授权处理并重预览。Load停车后提交文件，主动编译并核事件/新domain/MVID/Console，再以独立ID执行scene_restore（parameters.parentOperationId为原Load ID）。Query不开关场景；scene恢复失败只续做scene子步，不能再Load/Bump。新用户scene/dirty/归属不明时保留现场。纯metadata封存/存储快照更新和no_change不机械编译；资源变化刷新验证，真正源码/生成/Load/源码恢复仍必须主动编译。

实际调用通过 MCP execute_code（action=execute），返回服务原 JSON。例如先将如下 request 序列化后传 Preview：

```json
{"schemaVersion":1,"action":"bump","projectRoot":"<已查询的真实绝对路径>","targetIds":["base"],"parameters":{"bumpField":2,"versionPolicy":"seal_changed"}}
```

Apply 使用相同参数，补充 `operationId`（N 格式 GUID）、服务返回的 `previewToken`、`authorization`。authorization.source 引用用户本任务实际授权；actions/targetIds 只写本次动作/模板，paths逐一列出已授权预览增改删路径；backupSkillIds 只写已授权备份的 owned Skill。该字段记录授权，不产生新授权。

同内容重复请求应 no_change；同 ID 相同参数返回原结果，不同参数 operation_id_conflict。父变后不能复用先前子 token。输出中把 Save/Bump/父同步、文件提交/导入/编译、是否重载、是否会话重载分别说明。待消费升级使用原项目中心 Patch/冲突恢复技能，不修改 manifest/lock/PackageCache。

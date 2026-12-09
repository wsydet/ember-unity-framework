# 迁移、回执与人工边界

先记录实际消费路径、GUID、Resources地址、配置、Catalog、Prefab/场景及制作来源。`EmberArtAudit.InspectConsumers(path)`给候选；没有命中不等于没有消费者。拼接地址、反射、二进制/未知编码、存档、外部内容及服务端配置均保留人工判断。

1. 规则配置迁移走 `EmberArtRulesMigration.Preview(legacyRoot)`，检查新旧根及GUID，再显式Apply。静态读取不会创建配置。
2. 为每个资产列 `EmberArtMove`：准确guid/from/to、用途、消费者证据及地址审查。目标目录的显式预备是独立写步骤，不能把整个执行脚本称为只读。
3. `EmberArtMigrationService.Preview(moves, operationId, optionalFileChanges)`本身不移动、不导入、不保存或建资产。检查源/meta/子资源标识、脏资产、目标占用、重复目标、路径与规则/正式身份变化。
4. 审查后Apply通过AssetDatabase.MoveAsset保GUID/fileID，记录逐步状态、备份和回执。调用方文本修改须提供原字节hash、完整新字节及人工审查；拒绝把通用文本替换用于Binding生成结果。
5. 同ID查询 `GetReceipt(operationId)`，不要重放未知结果。完成后同一原请求幂等；重新预览已到目标者为no_change。输入变化要新预览，不覆盖作者新改动。
6. 回退先 `PreviewRollback(operationId)` 再Apply返回计划，仅回退本次已完成且执行后未被作者改变的字节。作者已改、部分恢复或未知结果单列recovery_required，不伪称全回退。

Sample迁移保Prefab GUID与样式，设置Delivery/owner/group后由中心生成Binding/页面注册，跳过NoCodeGeneration。不能保旧Resources Prefab又接受同GUID的新Sample副本。先保留真正子修改；未子修改的公共示例采用父新版时一并接收其新的直接依赖组件，避免只搬路径却漏运行引用。保模板业务页面注册和字体默认皮肤。

BUI的Atlas图片必须显式给atlasScope；图片预检与Atlas子计划合并，导入后只接受预定新图/meta和必要新目录。保存、打包、代码及Prefab结果分列，失败按原回执查询。既有图片导入保持原GUID、切片、border、PPU和平台设置；共享Apply对既有资产不覆盖源图，也不声称已修设置。显式皮肤九宫编辑属于具名作者操作。

新图Apply的调用方要在执行前登记本次新目标，并在导入失败时只清理本次未交付目标；图片表与皮肤入口据此回退，不删除既有作者图片。非法图片不能生成TextureImporter时报告IMAGE_IMPORT_FAILED，不把失败说成成功导入。

VN立绘/背景真实消费者加载Sprite，仍按DynamicTexture用途独立；皮肤多切片复制保导入语义，不能变成Single。HO世界Sprite不走UI目录或UI图集，PPU128/FullRect/hammer pivot属世界几何约束；不匹配时需要具名修复，不重置未知作者元数据。

CMH仅交接，参见[后续升级](cmh-upgrade.md)；本轮未修改消费项目或缓存。用户已取消隔离/消费Player验证，原隔离副本已删除。


## AAT-001新增地址映射

Progress：UI/Module/UIFoundation/Atlas/BuiPilot/Progress → UI/Module/UIFoundation/StaticTexture/BuiPilot/Progress。两张SceneUI：UI/Module/SceneUI/Atlas/{UI_Main_EventBubble_Finish_Light,UI_Main_Event_Build_Bubble} → UI/Module/SceneUI/Atlas/EventBubbles/同名。对应PNG/meta保GUID/Importer，真实制作来源/消费者见evidence/rework1/classification-decisions.md与address-audit.json。模板内代码/表/BUI/制作器没有活动精确旧地址命中；历史制作回执保留，不改成新执行。外部请求、拼接地址、存档/服务器内容必须人工核，用户自行升级消费端。

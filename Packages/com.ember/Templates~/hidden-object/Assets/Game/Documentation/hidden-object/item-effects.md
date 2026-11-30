# 寻物物品动效

物品动效只控制表现。Session仍是收集、奖励、扣时、任务和胜负的唯一事务来源；driver没有Session、Transform或存档接口。正式世界和制作预演共用HiddenObjectEffectPlayer。Catalog提供默认参数，关卡可逐项覆盖并选择自定义定义；生成时冻结有效参数、recipe、依赖签名和每实例运动余量，重试直接复用原Plan，新建Session和driver。

## 配置与替换

制作中心“关卡任务 → 物品动效”提供总开关、拖动/按压/正误分项开关、高级数值和关卡覆盖来源。总开关关闭后生成identity recipe、零运动余量。修改配置需要重新生成，不会在原冻结重试计划中热替换效果。自定义效果资产在其Inspector维护；制作中心只引用、冻结和校验，不代保存第四份资产。依赖磁盘或序列化内存变化（包括未SetDirty的变化）都会使候选过期。

消费样例位于`Assets/Game/Module/HiddenObject/Samples/ConsumerEffects/Runtime/`，独立程序集`Game.HiddenObject.ConsumerEffects`仅引用公开运行时合同和基础SO依赖。对应SO在`Assets/GameResource/HiddenObject/Samples/ConsumerEffects/`，正式Catalog默认不引用样例。复制样例资产到自己的业务资源目录，在制作中心选择它即可。样例沿实际二维速度的正交方向轻摆、薄荷色正确反馈和紫红错误反馈与内置效果可区分；不要求修改核心源码或注册全局字典。

创建自己的`HiddenObjectItemEffectDefinition` SO，实现`Freeze(HiddenObjectItemEffectSettings)`，返回不可变`HiddenObjectItemEffectRecipe`。recipe声明稳定Id、正整数Revision、完整ContentHash、Limits、正确/错误最大时长（均不得超过.25秒）和Create工厂。每次Create返回独立`IHiddenObjectItemEffect`，不能共享可变driver。Freeze必须复制所有可变配置；不要把定义SO、可改数组或Unity全局Random留给局内动态读取。

## 数值合同与时间

`HiddenObjectVisualPose`只有world单位位移、相对Z角、正uniform缩放倍率和Tint。透明度对活体保持1；收集后尾段才可淡出。`HiddenObjectEffectContext`给独立phase、稳定实例信息、物品响应倍率、局部枢轴、冻结参数和limits。`HiddenObjectEffectFrame`给主机时钟、有限dt、归一化实际相机速度、状态和状态时间。driver不要读Time、EditorApplication或全局随机；暂停时主机冻结clock，恢复时重置wall-clock样本，不补跑后台时间。

默认设置：横拖角度2°、位移.018world，跟随时间常数.055秒、回正.14秒；按压1.02倍/.06秒，释放.10秒、取消.12秒；正确尾段.18秒、错误.22秒（位移.025world、角1.6°）。frame提供ActualCameraVelocityWorld与NormalizedCameraVelocity2D。H按可见宽、V按高、Both按较短边归一，并经范数限幅；兼容标量NormalizedCameraSpeed在H/Both取x、V取-y。提示/窗口恢复跳变不作为拖动输入；Both实现使用Vector2，不伪造单主轴。Context的Both.ActiveAxes为one、AxisDirectionWorld为zero；world位移的二维欧氏长度须不超过声明TranslationMax，不能每轴各用满幅。静止后主机停止无效Tick。没有每物品Update或每帧Collider重建。

唯一基准矩阵为B=T(position)R(baseAngle)S(baseScale)，局部枢轴c的world位置Q=B*c。常规姿态M=T(Q+offset)R(delta)S(ratio)T(-Q)B。VisualRoot应用B.inverse*M；world位移不再乘base旋转/scale，偏pivot补偿不省略。真实命中使用M.inverse把world点还原Sprite-local，再查原生alpha。静态包络Collider只产生候选，透明孔洞和空白不调用收集、不扣时。

## 按压与安全余量

按下捕获完整M_down和真实alpha内world点p。所有Pressed帧从同一捕获矩阵求M_press=T(p)S(r)T(-p)M_down，故M_press*(M_down.inverse*p)=p；不逐帧累乘。Pressed自定义driver只能提交倍率和Tint，不能另加位移或旋转。每帧允许倍率还受Frame.MaxPressRatio限制，恢复中再次按压不能无限累计放大。抬起仍用当前真实alpha精筛；移入透明孔或移出实体会取消。

设ρ为基准world轮廓相对Q的最大距离。通用regular上界为T+ρ(max|s-1|+2Smax*sin(θ/2))；press另加max|r-1|*ScaptureMax*2ρ，TailExtra再保守叠加。消费recipe默认使用该通用上界。成对基准实体间距须达到静态Spacing+d_i+d_j，地图边距也包含d_i；动态全过程保留原间距，无需每帧N²避碰。limits影响PlanHash，不得生成后扩大。

仅sealed内置默认状态机使用`default.uniform-pin.v1`证书。每个实际矩阵都检查绝对倍率1≤a≤S、附加角|δ|≤θ、中心漂移|b|≤T+(a-1)ρ。再次捕获时r≤S/a；恢复在(b,a,δ)上连续插值，凸约束保持，禁止矩阵元素直接Lerp。由二维uniform算子范数，padding=T+ρ(sqrt((S-1)^2+4S*sin²(θ/2))+(S-1))+epsilon。消费者不能靠覆写证书字符串获得该紧式；主机按sealed类型分派，未知实现仍走通用保守上界。真实矩阵不变量失败会立即停用该driver、Dispose并回合法基准，输出具名诊断，不将非法矩阵应用给Renderer。

## 生命周期与故障

Reset、Notify、Step、Dispose均由主机隔离自定义异常；构造/Freeze失败拒绝候选，局内非法数值/NaN/越界/抛错明确诊断并安全停用。driver可用自身owner的Tween或Animator适配器，但必须只把受支持数值交回主机，并在暂停/Dispose时停止自己创建的句柄。禁止KillAll、修改父级TRS、任意改mesh或从动画回调调用业务事务。异步回调必须校验自己的generation和释放状态。

正确收集立即逻辑死亡、退出输入候选；原Renderer可保留有限尾段。Clear删除实例直接隐藏释放，不播放一次奖励。终局立即关闭输入和计时，只给最后触发反馈最多.25秒呈现；保存来自原Session，在等待动画之前派发。结果页等待有page/world/session owner，强退立即结束呈现。暂停/Focus冻结当前合法姿态，Continue后.12秒恢复；退出、加载取消、部分准备失败和retry均精确释放自己创建的driver，不销毁输入Settings或原生设备。

## 预演与证据

制作中心全图默认为静态；“启动代表窗动态预演”创建独立表现owner。左键按压/抬起收集、按冻结H/V/Both模式拖动相机；暂停/继续/关闭、模拟第二指取消、临时Correct/Wrong按钮用于作者检查，不构成正式通关。Overlay区分基准轮廓、余量AABB、当前轮廓与pin。导出2秒实际Editor帧保存PNG、world矩阵/状态时间线与输入轨迹，保留原始时间戳，不插帧伪造60fps。关闭/改配置/离开页签释放owner，空闲取消Editor update。

当前实现的测试/正式输入/性能与候选完成状态以本轮实施交付记录为准；解析合同、静态图或单个driver测试不能代替真实输入、动态安全和最终视觉验收。

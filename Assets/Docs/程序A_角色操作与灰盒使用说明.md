# 程序 A：角色操作与灰盒使用说明

## 开始试玩

使用 Unity **2022.3.55f1c1** 打开工程，等待包还原和编译完成。输入包锁定为 **Input System 1.7.0**，Active Input Handling 为 **Input System Package (New)**。首次切换输入后端需要重启编辑器。

打开 `Assets/Scenes/CharacterSandbox_A.unity`，或菜单 **Tools → CrashKombat → Open Character Sandbox A**，点击 Play，并将焦点放在 Game 视图。失焦会自动暂停，可用 **Pause / Resume** 恢复。

灰盒验证角色操作和外部状态执行。双方可以穿过，不执行正式命中、身体阻挡、平衡条或比赛胜负。调试按钮模拟程序 B 的结果。场景采用纯色背景，移除参考地面、网格、刻度和操作说明，只保留角色、辅助线、两个玩家调试面板及 Event trace；移动出镜后使用 Reset。

## 操作

| 行为 | 玩家一 | 玩家二 |
| --- | --- | --- |
| 左／右 | A / D | ← / → |
| 推手／蓄力／角力点按 | W | ↑ |
| 撤步 | 双击 A | 双击 → |

玩家一固定朝右（+X），玩家二固定朝左（-X），不根据双方位置自动转向。玩家一的前进／后退为 D／A，玩家二为 ←／→；重置只改变出生位置，不改变玩家所属方向。

- 短按攻击后松开：推手，有前摇、有效期和收势，没有额外推手冷却。
- 攻击按下立即停止普通移动；达到 0.2 秒进入蓄力，按下起 1 秒蓄满。
- 蓄力中松开：取消。保持攻击按住，新按前进：冲撞。先前一直按住前进不会自动释放。
- 冲撞中松开攻击不会再发动动作；新按反向键中止并制动，不能反向冲撞。
- 双击后退触发撤步，无无敌、无减伤。蓄力中可以直接撤步取消；冷却中则保持蓄力。
- 左右同时按住时方向为零，不发动方向动作。
- 角力中只将独立攻击按下计为点按，普通方向不移动。双击后退发出请求，需要批准后才执行撤步。
- 失焦、暂停、控制锁定或重置后，原先按住的键必须先松开再按。

### 输入冲突约定

回合重置／控制锁定／外部状态优先于主动操作。初次攻击按下优先于同一时间的方向按下。蓄力中可用撤步优先于普通动作；攻击松开与前进按下同一时间发生时取消蓄力。冲撞中止的按下不计入撤步，收势期间没有攻击或双击预输入缓存。

## 调试面板

- **Pause / Resume / Step：**暂停后 Step 推进 0.02 秒；UI 保持可操作。暂停会清除输入手势并取消尚未释放的蓄力，已释放动作和外部反应保持在当前位置等待继续。
- **0.25x / 0.5x / 1x：**改变动作、位移和冷却的模拟速度。物理按键的短长按和双击判定使用输入事件时间，不因慢放改变操作难度。
- **Hit / Stagger / Down：**注入受击、失衡、倒地；前两者默认退后 0.6 单位，倒地默认原地，结束后自动恢复。
- **Grapple / Exit：**单独进入／退出角力；进入角力时先松开已按住的攻击键，再点按。
- **Approve retreat / Reject：**处理该玩家待决的角力撤步请求。本工具不同时裁决两人的收益或惩罚。
- **Push -X / +X：**给角力角色排入一次 0.3 单位的外部位移，下个逻辑步执行一次。
- **Parameters：**暂停并显示该玩家的全部浮点参数；Apply 校验范围、重置该玩家，并只修改运行时副本。Close 恢复原暂停状态。持久调参请退出 Play 后修改 `DefaultCharacterTuning.asset`。
- **Toggle control：**模拟 C 的控制开关；锁定时停止角色动作。
- **Event trace：**显示最近 10 条事件，内部保留最近 100 条。Console 控制日志输出。暂停、单步、全体重置和速度按钮收纳在该面板内。

状态面板中的 Input 为逻辑按住状态，Raw 为 Input Actions 对应控制当前物理状态；`#` 是攻击动作编号。有效阶段只表示 A 正在执行攻击，命中由 B 判定。

辅助线：白色为固定身体轮廓，黄色为推手距离，青色为当前蓄力对应冲撞距离，粉色为撤步距离。姿势形变不会修改身体判定体。

## 结构与接口

### 输入与时间

`CharacterControls.inputactions` 的 Player1 / Player2 各含 Left、Right、Attack 三个 Button Action，DebugUI 含鼠标 Point、Click、ScrollWheel。无 Tap/Hold/MultiTap Interaction，双击和长按由逻辑层统一解释。

`CharacterInputSource` 为每个玩家创建独立输入资产实例，只启用对应 Action Map。事件按回调顺序入队，携带按钮、按下／松开及 Input System 时间；固定步消费一次。禁用产生的 canceled 不作为主动松手。

`CharacterWorld` 是 A 灰盒的时钟驱动器：Dynamic Update 之后以 0.02 秒固定步推进，使用独立 accumulator，暂停和慢放不改全局 Time.timeScale。长时间卡顿时每帧最多计入 0.1 秒真实时间，避免调试恢复时角色瞬移。

### 程序 B 接入

通过 `CharacterActor.Snapshot` 读取玩家、状态、位置、面向、动作编号、攻击阶段、蓄力比例、冲撞强度、冷却和输入。通过 `Machine.AttackStarted / AttackEnded` 订阅攻击生命周期；使用 `(PlayerId, ActionId)` 去重命中。动作编号在重置后仍递增，避免旧结算命中新动作。动作结束后编号为 0，非攻击状态下不要使用强度判定命中。

```csharp
actor.ApplyReaction(CharacterState.Hit, displacement, duration);
actor.ApplyReaction(CharacterState.Unbalanced, displacement, duration);
actor.ApplyReaction(CharacterState.KnockedDown, displacement, duration);
actor.EndAttack();
actor.EnterGrapple();
actor.QueueGrappleMotion(displacement);
actor.ResolveGrappleBackstep(approved);
actor.ExitGrapple();
```

`GrappleAttackPressed(actor, time)` 提供有效点按；`GrappleBackstepRequested(actor)` 提供待裁决撤步。请求期间仍留在角力，批准后才消费冷却。反应、退出、控制锁定或重置都会取消待决请求。

`ApplyReaction` 由 B 提供时长和总位移，A 在持续时间内均匀执行。小／大击飞轨迹与强度不在 A 内决策；需要复杂击飞曲线时由 B 扩展位移执行契约，不直接写 Transform。

`CharacterMotor.Constraint` 接受 `ICharacterMotionConstraint`，提供从当前位置到提议位置的修正。当前 BoxCollider2D 是固定大小 Trigger，Rigidbody2D 为 Kinematic；B 应通过约束或统一协调器实现阻挡，不能仅依赖物理刚体自动阻挡。

**调用时序：**B 在角色步进前统一读取双方快照并提交结果；互撞与同时撤步必须先收集双方数据再裁决。当前 A 的逐角色驱动不保证双方碰撞结算对称，B 接入正式对战时应接管双人移动提议和统一约束阶段。禁止两套驱动器同时推进同一角色。

### 程序 C 接入

```csharp
actor.SetControlsEnabled(false); // 停止动作并锁定主动操作
actor.SetControlsEnabled(true);
actor.ResetCharacter(spawnPosition);
world.SetPaused(true);
world.SetPaused(false);
```

重置恢复可控制状态、清除冷却及外部位移、恢复出生位置；面向固定由玩家编号决定。若倒计时期间需要保持锁定，在 ResetCharacter 后调用 SetControlsEnabled(false)。暂停时不推进动作；恢复需要重新按键。

### 表现接入

两个玩家的 `Pose` 节点均挂载 SpriteRenderer 和 Animator，分别使用 `Player 1.controller` / `Player 2.controller`。`CharacterPoseView` 按逻辑状态选择各自的 `P1_` / `P2_` 动画：Idle、WalkForward、WalkBackward、Push、Charge、Dash、DodgeBack；按下攻击等待短按／长按判定时保持待机，蓄力取消或动作结束后回到待机。走路前后以玩家固定面向判断。

待机与走路循环，推手、冲撞、撤步在逻辑动作时长内完整播放一次，蓄力帧跟随 Charge01，蓄满停在末帧。动画采样使用逻辑状态时间，因此暂停、慢放和单步与逻辑同步，不依赖动画事件触发命中。玩家二统一由 SpriteRenderer.flipX 镜像；正常动作使用图集原始姿势，受击、失衡、倒地和角力暂时保留灰盒姿态反馈。Pose 的基础局部位置、旋转和大小会保留。

`CharacterPoseView` 只改变 Pose 子节点。正式动画可替换该组件，继续消费 `SnapshotUpdated`、状态和阶段；不能通过动画回调决定逻辑有效期。角色身体尺寸保持在根节点 BoxCollider2D 上。

## 默认参数

| 参数 | 默认 |
| --- | --- |
| 移速 | 3 单位/秒 |
| 长按 / 满蓄力 | 0.2 / 1 秒 |
| 推手前摇 / 有效 / 收势 | 0.08 / 0.10 / 0.20 秒 |
| 取消恢复 | 0.08 秒 |
| 冲撞距离 / 时长 | 2～6 单位 / 0.25～0.50 秒 |
| 冲撞收势 / 中止额外制动 | 0.20 / 0.12 秒 |
| 双击窗口 | 0.25 秒 |
| 撤步距离 / 时长 / 收势 | 1.20 单位 / 0.15 / 0.15 秒 |
| 撤步冷却 | 1 秒，从成功发动开始 |
| 调试受击 / 失衡 / 倒地 | 0.25 / 0.60 / 1.20 秒 |

以上都是首测参数，不是最终战斗平衡数值。

## 验证与开发构建

- **Tools → CrashKombat → Tests → Run EditMode：**纯角色逻辑测试。
- **Tools → CrashKombat → Tests → Run PlayMode：**虚拟键盘绑定与实际场景集成测试。
- 测试结果保存在 `Logs/CharacterSandbox/` 下的 JSON 和 status 文件，Logs 被 Git 忽略。
- **Tools → CrashKombat → Build Windows Character Sandbox：**仅以灰盒场景导出 Windows x64 Development Build，输出 `Build/CharacterSandbox/CrashKombat_A.exe`，不修改正式场景构建列表。
- Play 状态下 **Capture Sandbox Screenshot** 保存 Game 画面到 `Logs/CharacterSandbox/sandbox.png`。

人工双人验收：双方分别执行移动、短按、蓄力取消、冲撞、中止、撤步；再同时操作并验证键盘多键冲突。软件测试不能证明实体键盘不存在按键冲突。

## 当前边界

本轮完成 A 的操作和反应执行。B/C 接入前，灰盒不提供命中反馈、平衡条、真实角力胜负、角色阻挡、出界或回合结束。无动画和声音依赖。调试面板使用英文内置字体，中文操作与接口说明见本文。

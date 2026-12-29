# 项目框架

本文是 Edge of Plain 的架构参考，说明各程序集的分工、依赖方向、状态的归属与生命周期、内容装配、模拟推进和联机协作的契约，以及新增能力应接在哪里。

它优先记录在正常迭代和大型重构中应当保持稳定的结构、边界与取舍，不充当进度报告或配置清单：某项功能是否已经接入、具体数值和默认策略，以源码、配置和测试为准。文中出现现有类型和入口是为了给架构落点，不表示这些实现细节被冻结。

该文档由AI生成，已经人工审阅

## 1. 全景

Edge of Plain 是一个用 C# / .NET 编写、支持原生 .NET 模组的像素风即时战略游戏。代码把以下职责尽量分开：

- **机制**放在 `EdgeOfPlain.Core`：内容模型、ECS、命令、触发器和快照等。
- **默认玩法规则**放在 `EdgeOfPlain.Content.Base`，它本身就是一个内置模组。
- **客户端 API** 放在 `EdgeOfPlain.Client.Api`（类型命名空间为 `EdgeOfPlain.Client.Api.*`）：客户端 mod 契约（`ClientMod`、`ClientModContext`、`IClientHost`）、UI/HUD/主题/XML 标记与富文本 API。该程序集不依赖 SFML、Net 或 Content.Base，只依赖 Core。
- **平台与表现**桌面端的客户端放在 `EdgeOfPlain.Client`：SFML 窗口、渲染、场景、客户端 mod 宿主和对局编排。移动端仍在计划内，但SFML3并不支持移动端，未来我可能使用其他框架去兼容。

程序集引用关系如下，箭头表示直接引用：

```text
EdgeOfPlain.Client ──► EdgeOfPlain.Client.Api, EdgeOfPlain.Content.Base, EdgeOfPlain.Net, EdgeOfPlain.Core
EdgeOfPlain.Content.Base ──► EdgeOfPlain.Client.Api, EdgeOfPlain.Core
EdgeOfPlain.Client.Api ──► EdgeOfPlain.Core
EdgeOfPlain.Net ──► EdgeOfPlain.Core

tools/mapEditor ──► EdgeOfPlain.Content.Base, EdgeOfPlain.Core
```

`Client.Api` 是客户端 mod 和 UI/HUD 的公共契约；`Content.Base` 引用它，是因为同一个模组程序集可以同时提供玩法逻辑和客户端扩展。

| 项目 | 主要职责 | 关键约束 |
| --- | --- | --- |
| `EdgeOfPlain.Core` | 定义与内容注册表、ECS 蓝图、模拟内核、固定点数学、快照、触发器、资源/模组加载、图形与输入抽象 | 不引用 SFML、Avalonia 或 LiteNetLib；测试可以直接引用 |
| `EdgeOfPlain.Content.Base` | 默认地形、单位、建筑、炮塔、移动与死亡规则、示例 HUD，以及内容 TOML 和基础资源 | 通过模组扩展点接入 Core，是内置的“第一方模组”；同一个模组程序集可以同时包含 `Mod` 与 `ClientMod`，因此也引用 `Client.Api` |
| `EdgeOfPlain.Net` | LiteNetLib 之上的房间、回合帧协议、客户端/服务端节点、快照传输与重同步 | 依赖 Core 的 `GameCore`、`GameContent` 和命令模型，不依赖 Client |
| `EdgeOfPlain.Client.Api` | 客户端 mod 契约与 UI/HUD API：`ClientMod`、`ClientModContext`、`IClientHost`、UI 树与控件、主题、XML 标记、HUD 与富文本 | 不依赖 SFML、Net 或 Content.Base，只依赖 Core；程序集名和类型命名空间都按 `EdgeOfPlain.Client.Api` 组织 |
| `EdgeOfPlain.Client` | 程序组合根、SFML 实现、地图渲染管线、场景、客户端 mod 宿主（`ClientModHost`）、`MatchSession` / `MatchLoop` | 拥有窗口、线程和客户端资源的生命周期 |
| `tools/mapEditor` | 地图与触发器编辑器，使用 Avalonia 和 MVVM | 复用 Core、Content.Base，不依赖客户端渲染 |
| 测试工程 | 分 Core/Base/Net、Client、MapEditor 三组；客户端测试使用假窗口和假渲染目标 | 让不依赖显卡的逻辑可单独验证，注意，Client测试仍然需要设备拥有图形功能，但不依赖具体的图形设备，即使使用了一个虚拟的图形设备，也应当通过Client测试|

仓库还有构建期资源工具 `tools/atlas`。`res/core`、`res/base`、`res/client` 是随程序集嵌入的资源；`resraw/base` 是在 `res/base` 之上由 atlas 合并生成的内容，在构建时进入 `obj` 并一起嵌入。

## 2. 生命周期：谁拥有什么

阅读客户端代码时，最容易混淆的是几个都叫“会话”的对象。它们不是同一层：

| 对象 | 范围 | 持有内容 | 释放方式 |
| --- | --- | --- | --- |
| `ClientContext` | 整个客户端进程 | 窗口、字体、UI 表面、相机状态、客户端资产缓存、主题、着色器加载器、客户端 mod 会话、HUD 注册表 | `Program` 最外层释放 |
| `EngineSession` | 一次引擎装载 | 挂载文件系统、`GameContent`、内容资源、已加载模组和程序集上下文 | `ClientContext.AttachSession` 会释放被替换的旧会话；客户端退出时释放当前会话 |
| `ClientModSession` | 一次客户端扩展装载 | 已初始化的客户端 mod、客户端注册上下文、客户端程序集上下文 | 由 `ClientContext` 释放；失败时回滚注册并卸载客户端程序集上下文 |
| `MatchSession` | 一局对局 | `ClientNetNode`、房主可选的 `ServerNetNode`、地图缓存、`GameCore` 和本地 `GameMap` | 由 `GameScene` 拥有并在退出时释放 |
| `GameCore` | 一局的模拟状态 | 玩家、全局资源、命令队列、若干 `GameWorld` | 通常随 `MatchSession` 释放 |
| `GameWorld` | 一个地图世界的模拟状态 | Arch `World`、`GameMap`、tick、单位注册表、寻路、触发器、世界级命令队列、资源与服务 | 由 `GameCore` 管理 |

长生命周期对象由组合根显式创建并逐层传递，不依赖进程级服务定位器。Core 中的 `Arch` 注册表是一个需要单独说明的例外，见第 7 节。

### 启动顺序

`Program.Main` 先创建窗口、事件泵、输入、字体、UI 表面和 `ClientContext`，再进入显示加载进度的 `LoadingScene`。装载工作在后台任务中调用 `EngineHost.Load`；引擎装载完成后，流程会调用 `ClientModHost.Load` 装载内置和随包附带的客户端 mod，再把 `EngineSession` 与 `ClientModSession` 一起交给 `ClientContext`，随后进入主菜单。

`EngineHost.Load` 是内容和模组的装配入口，主要阶段如下：

1. **建立虚拟文件系统。** `FileMountTable` 管理数据、模组和资源目录，`ModFileSystem` 按命名空间提供资源。基础资源挂在 `base`，客户端附加资源挂在 `client`，模组包提供自己的命名空间。
2. **建立内容根。** `GameContent.CreateDefault()` 创建注册表，并登记通用 ECS 组件；资源读取器注册基础资源操作符和地图操作符，客户端再追加图片、纹理、着色器和字体操作符。
3. **注册并发现模组。** `EngineHostOptions.BuiltInMods` 中的 `BaseMod` 先进入注册表；启用包加载时，再读取模组目录顶层的 `.zip`，校验清单、提取所需程序集并解析依赖顺序。
4. **初始化模组代码。** 按顺序调用 `ModInitializer`：先向 `SchemaRegistry` 登记模组声明的类型，再调用模组的 `Preload` 和 `InitMod(ModContext)`。此时模组注册特征绑定器、系统、命令处理器、触发器等，并创建 `GameContent` 上的扩展对象。
5. **加载数据与资源。** 刷新 schema 后，`ModResourcePipeline` 读取各模组 `/assets/<modId>/Contents/**` 下的 TOML 定义并写入 `ContentStore`；客户端资源加载器也在这条管线中注册。随后加载本地化资源。
6. **封存与校验。** 默认调用 `GameContent.Seal()` 冻结内容注册表、蓝图、命令、系统、触发器和组件注册；冻结资源命名空间，最后计算 `ModChecksum`。这个校验和是内容与命令集合的一致性指纹，用于核对联机双方是否在相同规则下运行，不用于证明代码未被修改。

`--safe-mode` 会关闭外部模组包加载，但仍会加载内置的 `BaseMod`；`--skip-mod` 可以按模组 ID 跳过指定包。模组装载失败时会逆序清理已创建的程序集上下文、包和文件挂载，避免半初始化的会话继续运行。

`UiScene` 的 XML 热重载只是客户端的开发便利，不代表内容或模组可以热重载。`EngineSession` 在内容封存后按只读设计使用；要重新装载，应重新走 `EngineHost.Load` 并替换会话。

## 3. 内容、实体与模组

### 3.1 内容定义和引用

`Definitions` 中的类型是策划数据，不是运行中的单位。例如 `EntityDef` 保存生命值、碰撞半径、纹理、移动类型和一组 `TraitDef`；`TerrainDef`、`TilesetDef`、`TileRendererDef`、`ResourceDef` 等也是同类定义。定义通过 `ContentDef` 派生，并由 `ContentTypeNameAttribute` 给出类型名。

每个定义都有全局键 `ContentKey`，格式为 `mod:type/id`。`ContentStore` 按来源模组区分同名定义：

- 模组内可写局部引用 `type/id`。有来源定义时，先在来源模组内解析；没有来源时，在所有同 ID 候选中解析。
- 跨模组应写完整键。局部引用出现多个候选时会抛出 `ContentResolutionException`，不会默默选择加载顺序靠后的那个。
- 内容封存后 `ContentStore` 使用冻结字典，不能再增删定义；这保证了蓝图和运行期不会遇到“加载到一半又多出一种定义”的状态。

`GameContent` 是这些注册表的聚合根：`Schema`、`Localization`、`Store`、`Components`、`Blueprints`、`Commands`、`Systems`、`Triggers`、`Icons`，以及供模组保存进程内扩展对象的扩展字典。`GameContent` 属于会话，不属于某个世界。

### 3.2 从定义到 ECS 实体

蓝图系统把静态定义编译成可快速创建实体的 `EntityBlueprint`：

1. 每个实体先获得基础组件：生命、变换、归属、移动类型和碰撞。
2. `BlueprintManager` 应用已登记的全组件贡献，再遍历定义的 traits。每个 `TraitDef` 由对应的 `ITraitBinder<TTrait>` 转成若干 ECS 组件和生成回调。绑定器查找会沿 trait 的实际类型向基类查找。
3. 全 trait 是没有被实体自身 trait 覆盖时附加的默认贡献。
4. 同一实体最终得到一组组件类型和赋值动作；同一个组件类型重复贡献会直接报错。蓝图按定义缓存，`SpawnEntity` 只负责实例化并走生成生命周期。

所以“增加一种单位”通常不需要写一个单位类：组合已有的 `EntityDef`、trait 和绑定器即可。要增加一种**新机制**，则要同时提供新的数据定义、trait/绑定器或系统，并在 Core 或模组中登记。ECS 存储由 Arch 负责，模组注册的组件必须是非托管结构；`ComponentCatalog` 另外记录运行期组件类型与快照编解码所需的信息。

`GameMap` 是地图定义的运行时形式。`Map` 是可序列化的数据（瓦片网格、图块集、区域、触发器、变量），`GameMap.Build` 会校验图块、解析图块集与渲染器、划分渲染区块，并把触发器编译为 `TriggerProgram`。地图编辑器导出的就是同一种 `Map` 数据，因此编辑器和游戏共用地图语义。

### 3.3 模组如何接入

`Mod` 只有少量钩子：`RegisterTypes` 提供需要进入序列化 schema 的类型，`Preload` 做预加载，`InitMod(ModContext)` 注册行为。`ModContext` 是注册门面，会记录本次修改；初始化抛异常时通过 `Return()` 回滚，避免失败模组留下半套绑定器或系统。

| 想扩展的内容 | 接入点 | 说明 |
| --- | --- | --- |
| 新定义类型、定义实例 | `ContentDef` 派生类；`RegisterTypes`；TOML 文件 | 已有类型的新实体通常只需要 TOML 和已有 trait |
| 新的实体机制 | `TraitDef` + `ITraitBinder<TTrait>`，经 `AddTraitBinder` 登记 | 通过 `EntityBlueprintBuilder` 贡献组件和生成回调 |
| 玩家或系统意图 | `ICommand` + `ICommandApplier<TCommand>` 或 `ICoreCommandApplier<TCommand>` | 经 `ModContext.AddApplier` / `AddCoreApplier` 登记 |
| 每帧、队列或生命周期逻辑 | `IFrameSystem`、`IQueueSystem`、`IEntityLifecycleListener` | 分别通过 `AddFrameSystem`、`AddQueue`、`AddEntityLifecycle` 登记 |
| 地图触发器 | 事件、条件、动作的编译器接口及 `AddTrigger*` | Core 提供执行外壳与基础事件，Base 添加变量比较、生成单位等动作 |
| 可存档、需同步的状态 | `IWorldSnapshotParticipant`，以及组件的快照编解码登记 | 未登记的状态不会自动出现在快照里 |
| 运行期数据和资源加载 | `ModResourcePipeline.TryRegister`；`AssetReader` 操作符 | 数据进入 `ContentStore`，客户端资源进入 `ClientAssetStore` |
| 服务对象 | `GameWorld.RegisterService<T>` / `GetService<T>`；`GameContent` 扩展对象 | 方便系统间共享会话级或世界级对象 |
| 客户端扩展（主题、控件、HUD 等） | `ClientMod` + `ClientModContext`（`EdgeOfPlain.Client.Api`），由 `ClientModHost` 装载 | 同一个玩法模组程序集可以同时包含 `Mod` 与 `ClientMod`；也可在包内 `Client/*.dll` 提供纯客户端程序集；客户端扩展不参与 `ModChecksum` |

模组加载顺序先放置 `PrimaryModId` 指定的模组（默认 `base`），其余按依赖和模组 ID 稳定排序。依赖中的 ID 必须存在，提供者版本不能低于声明版本；缺依赖或循环依赖会报错。加载失败的诊断会区分发现、初始化和提交等阶段，非严格模式可把部分资源错误收集为 `ModLoadIssue`。

托管模组程序集由可回收的 `AssemblyLoadContext` 装载。Core、Arch、FixedMathSharp、Zio、Tomlyn 等宿主程序集共享；宿主还可通过 `SharedAssemblies` 共享 `EdgeOfPlain.Content.Base`、`EdgeOfPlain.Net`。声明了依赖的模组可以借助提供者的上下文解析程序集。这里解决的是版本隔离和装载顺序，**不是安全沙箱**：模组代码在进程内有完全信任，可回收也不等于所有资源都已被卸载，详见第 7 节。

## 4. 模拟内核

### 4.1 一局由什么组成

`GameCore` 是一局模拟的组合对象：它持有共享的 `GameContent`、`PlayerTable`、玩家全局资源管理器、核心命令总线及派发器，以及按 `WorldKey` 管理的多个 `GameWorld`。

`GameWorld` 是实际执行模拟的地方，持有：Arch `World`、`GameMap`、当前 `Tick`、`UnitRegistry`、`WorldPathfinding`（占用、路径与流场缓存）、触发器运行时、世界级命令队列及派发器、资源视图，以及供扩展系统查找的服务表。实体在 ECS 中使用 Arch 实体句柄，跨模块和持久状态则使用 `UnitId`、`EntityHandle`、`StableEntityId` 等更稳定的身份，避免把 Arch 的内部代际值当成存档 ID。

Core 和 World 各有一个叫 `Resources` 的东西，含义不同：

- `GameCore.Resources` 是 `ResourceManager`，管理玩家的**全局资源**。
- `GameWorld.Resources` 是 `WorldResources`，管理该世界中的资源，底层与 `GameCore` 共用同一个 `ResourceManager`，但提供世界范围的接口。

资源修改先写入待结算列表，在模拟结算阶段统一应用，并处理下限和仓储上限。它不是可以随时读写的一袋数值。

`GameCore` 在结构上管理多个 `GameWorld`，每个世界由 `WorldKey` 区分。某个客户端场景开放几个世界、怎样组合它们，是上层的选择，不改变这条边界：世界级状态属于 `GameWorld`，跨世界的玩家、全局资源和核心命令由 `GameCore` 拥有。

### 4.2 固定步长与推进顺序

一帧模拟的调用顺序是确定的：

```text
GameCore.Step(delta)
  1. 应用核心命令（CoreCommandDispatcher）
  2. 按顺序对每个 GameWorld 调用 Step(delta)
  3. 结算全局资源

GameWorld.Step(delta)
  1. 运行帧系统 IFrameSystem（注册顺序）
  2. Tick 自增
  3. 运行 TriggerRuntime
  4. 运行队列系统 IQueueSystem
  5. 应用世界命令（CommandDispatcher）
  6. 结算世界资源
```

理解这个顺序比记住某个系统名字更重要：

- 帧系统每世界有独立实例；实例由工厂在第一次需要时创建并缓存。它们看到的是本 tick 中尚未应用新世界命令的状态。
- 触发器按地图编译出的程序执行，运行时状态保存在 `TriggerRuntime`。它实现 `IWorldSnapshotParticipant`，已触发次数、启用状态和变量会进入快照。
- 队列系统通过 `QueueWorld` 查询和入队，适合在帧系统之后把待处理对象转成命令。
- 世界命令在帧系统、触发器和队列之后才应用。因此网络输入或系统入队的命令，对更早的帧系统要到下一个 tick 才可见。核心命令则在世界步进之前应用。需要严格时序的逻辑必须考虑这一点。
- 命令是结构体值类型，按具体命令类型分别排队；同一类型保持先进先出，但不同类型之间不是一个全局顺序。Applier 可以继续入队新命令，派发器在一步内以有限轮次处理这些级联命令，避免无限扩散；找不到 Applier 的命令会记录警告后被丢弃。轮次上限是可调策略，不是扩展点可以依赖的时序保证。
- 命令派发器/系统注册都属于封存前配置。运行期改变状态应通过命令或系统，而不是临时注册新处理器。

一些接口按职责分担不同意图：`IWorldScopedCommand` 带 `WorldKey`，`GameCore.Enqueue` 据此路由到世界队列；`IPlayerCommand` 带玩家归属；网络输入还需要 `INetworkCommand`。注册了 Applier 的网络命令会自动进入 `CommandRegistry` 的网络表，封存时按稳定签名生成协议 ID。因此命令类型及其注册集合也是规则的一部分，不能把网络 ID 当作与内容无关的普通常量。

### 4.3 状态快照

`GameSnapshot` 不是存档格式的外围功能，而是模拟状态可验证性的核心组成。

- `CaptureAsync(GameCore, …)` 要求核心处于暂停状态、命令队列已清空、资源没有待结算修改；它捕获世界、实体和已注册组件、稳定 ID 状态、tick、地图及各个 `IWorldSnapshotParticipant` 段落，并在后台完成压缩编码。
- `DecodeAsync` 在后台解码和校验。`Apply` 先完整构造新的世界状态；全部成功后才通过 `GameCore.ReplaceWorlds` 原子替换，并把旧世界对象 `Adopt` 到新状态上。失败不会先破坏当前世界。
- `ComputeStateHash` 对规范化快照计算摘要，联机中用它发现不同步。摘要与快照校验用来确认数据完整性以及同一状态是否复现出一致结果，不是身份认证，也不证明状态来自可信的参与者。

这也意味着快照的完整性是扩展责任：新增可影响后续模拟的字段、缓存或模组状态时，必须同时扩展组件编解码或快照参与者，否则状态恢复或哈希校验就会出现遗漏。快照的格式版本、展开大小限制和参与者 `SectionId` 唯一性都是这个契约的一部分。

## 5. 客户端

### 5.1 时间、线程与场景

`WindowRunner` 把事件处理和游戏循环分开：窗口所有者线程负责事件泵和 `WaitForEvents`，独立的游戏线程激活图形上下文后执行更新与绘制，退出时等待线程结束并关闭窗口。`IGameWindow` 等接口隔离具体窗口实现，测试可提供替代实现，但客户端测试仍需要可用的图形能力。

`GameLoop` 是通用固定步长循环：每帧经过时间有计入上限，每帧只进行有限次追赶，超出追赶能力的积压会被丢弃，避免一次卡顿后长时间补帧。`LogicTime` 提供固定的 `Delta`，`RenderTime` 提供用于插值的 `Alpha`；`Camera2DState` 也提供 `Push` 和 `Evaluate(alpha)`。逻辑模拟只应消费逻辑时间，表现层可以使用渲染时间的 `Alpha` 做平滑，是否采用由具体渲染器决定；拥有这两个时间量不等于自动获得插值效果。具体步长、追帧次数等是运行时配置和策略，不属于模拟规则。

场景由 `SceneManager` 管理，通过 `IScene` 接入更新与绘制；启动流程用 `LoadingScene`、主菜单和对局场景等组成。`GameScene` 是客户端对局的组合处，拥有 `MatchSession`、`MatchLoop` 和渲染管线，并在退出时解绑事件和释放它们。场景是客户端生命周期的所有者，不把模拟状态藏进进程级单例。

### 5.2 对局循环是另一套驱动

一般场景的更新由上面的实时 `GameLoop` 驱动；进入对局后，推进 `GameCore` 的是 `MatchLoop`，两者不应混用同一个 tick 概念：

- `MatchLoop` 只在房间已开始且本地世界已建立后工作。它反复尝试按“下一个预期 tick”应用服务器已广播的帧，单次调用最多追赶一个实现上限，防止长时间落后后无界消耗一帧的时间预算。
- 没有可应用的帧时，它为下一个 tick 收集并提交本地输入，然后等待帧；帧未到达不会凭空步进世界。
- 服务器按固定回合间隔广播帧；客户端收到帧后，`TryStepWorld` 先校验并解码这一帧的命令，再调用 `GameCore.Step`。因此 `MatchLoop` 使用输入中的逻辑 `Delta`，但推进权取决于网络帧，而不是由墙上时钟直接决定。

`MatchSession.Host` 可以在同一进程内创建服务器，再通过回环地址连接本地客户端。由此，单人或离线场景可以复用同一套帧协议、输入收集和确定性推进路径，不需要另一条绕过命令系统的“离线快捷模拟”。是否采用回环组合是上层选择，不是 Core 的约束。

固定步长与回合间隔由配置决定，模拟节奏最终落在固定点 `Fixed64` 和整数 tick 上，而不是由每台机器的帧率累计浮点时间。命令输入和网络帧只是通往 `GameCore` 的入口，游戏规则不应直接依赖 `EdgeOfPlain.Net`。

### 5.3 渲染、资源与 UI

客户端渲染是只读表现层。`MapRenderPipeline` 从 `GameMap` 的图块集、渲染器定义、材质和着色器构建按块组织的顶点缓冲，按相机范围裁剪并绘制地形；`WorldDebugRenderer` 等调试绘制同样消费世界状态，不应改变模拟。`IRenderPipeline`、`IRenderTarget`、`ISpriteBatch` 等抽象在 Core 中声明，SFML 实现留在 Client。地图可以有不同的渲染管线，画面表现不决定地图数据和模拟规则。

客户端资源有两次转换：Core 的 `AssetReader` 从虚拟文件系统读出字节或中间资源；`ClientAssetCatalog` 按 `UPath` 懒加载并缓存 GPU 资源或客户端对象，并在释放时统一清理可释放项。`TextureLoader`、`ShaderLoader` 等把客户端资源目录注册到 `ModResourcePipeline`，所以模组只要遵循资源命名空间，就能参与同一条加载管线，而不必直接依赖客户端的具体实现。

UI 的公共层位于 `EdgeOfPlain.Client.Api`：`UiRoot`、`UiElement`、布局、控件、主题与主题注册表、XML 标记加载/绑定、HUD 与富文本 API 都在这里，不依赖 SFML。`UiScene` 位于 `EdgeOfPlain.Client`，负责场景集成、输入分发和 SFML 表面；界面可以用代码在 `BuildUi` 中构建，也可以通过 `UiDocumentPath` 指向 XML 文档。`UiXmlLoader` 使用当前会话的本地化、图标和主题创建控件，`UiBindings` 按名称绑定点击处理，未处理的输入可交给场景。`UiDevHotReloader` 在开发时监听文档文件并重建 UI；它只重载界面文档，不重载玩法内容或模组代码。

### 5.4 客户端 mod 与 HUD

`EdgeOfPlain.Client.Api` 还定义客户端扩展入口：`ClientMod`（`InitClient(ClientModContext)` / `Dispose`）和 `ClientModContext`。`Program` 在 `EngineHost.Load` 后调用 `ClientModHost.Load`：先初始化宿主传入的内置客户端 mod，再扫描已加载玩法模组程序集中的 `ClientMod` 类型，最后读取模组包内可选的 `Client/*.dll` 客户端程序集。因此模组不需要拆成服务端和客户端两个项目：同一个程序集可以同时提供 `Mod` 与 `ClientMod`，`Client/*.dll` 只是可选的客户端专用补充。客户端 mod 装载失败时会回滚已经登记的客户端内容并清理客户端程序集上下文；它们不参与 `ModChecksum`，不能作为模拟规则一致性的依据。

`ClientModContext` 可以注册 XML 控件工厂、属性绑定器和值转换器、主题、HUD 工厂、HUD 覆盖层，以及活动 HUD 键解析器；这些注册在失败或释放时回滚。`GameHudRegistry` 按模组限定的键管理 HUD，并允许按显式键、活动解析器、本地阵营定义选择界面，最后回退到默认 HUD。`GameHudContext` / `IMatchSessionView` 提供 HUD 所需的会话、对局、世界、本地玩家、队伍、阵营和玩家列表，并暴露 `SubmitCommand` 作为玩家意图入口。`XmlGameHud` 负责加载 XML、应用主题、驱动更新和开发期文档热重载。`Content.Base` 中的 `BaseClientMod` 注册 `base:example` 示例 HUD，正是同一个 base 模组程序集同时包含玩法与客户端内容的例子。

### 5.5 表现层与模拟层的边界

渲染、场景表现和 UI 可以读取会话、对局或世界状态，但状态改变必须走对应所有者的入口：玩家意图变为命令，模拟规则由系统、触发器或命令 Applier 执行，表现层不直接改写 ECS 或资源。UI 的快与慢、帧率高低和相机运动都不应成为规则输入。

判断一项能力是否真正进入游戏路径，应看它是否贯穿“输入 → 命令 → 模拟 → 可观察表现”，而不是只看存在某个接口或渲染器。接口定义了可接入的位置，具体场景组合了哪些能力是正常迭代会改变的东西，不应等同于架构本身。

## 6. 网络与多人同步

### 6.1 角色和权威

`MatchSession.Host` 在本地创建 `ServerNetNode` 和一个连向回环地址的 `ClientNetNode`；加入者只有客户端节点。房主也是管理员，负责开始对局、分配队伍、添加 AI 和提供重同步快照。

关键点是：**服务器不运行 `GameCore`，不是权威模拟器。** 每个参与者，包括房主玩家，都在自己的进程里运行模拟。服务器负责房间状态、地图分发、输入汇总、协议与边界校验、超时、状态哈希比较和快照中继。这是帧同步/锁步思路的架构，与“服务器计算真值、客户端只预测和显示”的权威服务器架构不同。

`ClientNetNode` 和 `ServerNetNode` 都通过 `PollEvents` 推进，不各自建立玩法线程。两者共享 `EdgeOfPlain.Net` 中的自定义二进制协议 `TurnProtocol`，它使用 LiteNetLib 的可靠有序通道，消息都带版本和长度检查。

### 6.2 从输入到模拟步

1. 房主用 `StartMatch` 把地图序列化为 TOML，计算地图哈希并广播地图信息。客户端可从服务器取 `MapData`，也可从验证过键、地图 ID 和哈希的缓存读取。客户端用共享的 `GameContent` 建立本地 `GameMap`、`GameCore` 和世界，确认世界就绪后发送 Ready。
2. 所有人类玩家就绪后，服务器把房间置为 `Running` 并广播 `Start`。每位客户端在下一个 tick 把本地的 `INetworkCommand` 编成载荷提交；管理员另外为 AI 玩家提交由 `IAiClient.BuildCommands` 产生的内容。这样 AI 和本地玩家最终都表现为带玩家归属的命令，不绕过模拟内核。
3. 服务器只接受当前待收集 tick 的输入，每个玩家在该 tick 至多一份，并检查载荷格式和大小。到回合间隔时，它把各活跃玩家的载荷（未提交则为空载荷）组成 `TurnFrame` 广播，然后推进到下一个 tick。单个玩家没有按时提交不会让服务器停帧。
4. 客户端用 `ClientNetNode` 检查帧的 tick 是否连续并排队。应用时，`NetworkCommands.Enqueue` 解码命令并改写玩家归属，`GameCore.Step` 才真正改变世界。`AppliedTick` 只有在对应帧成功解码并步进后才前进，缺帧或错序不会被当作空输入悄悄跳过。

### 6.3 校验、状态哈希与重同步

先要区分“一致”和“可信”。`ModChecksum` 核对双方内容与命令注册是否处于同一版本和组合，地图再用自身哈希核对；它们解决的是“是否声明在跑同一套规则和同一张地图”。运行中的状态摘要比较的是同一 tick 的模拟结果，用来发现版本不符、计算分歧或数据损坏。**这些校验码、哈希和摘要都不防作弊**：它们不证明对方运行了未修改的客户端，不证明其提交的命令合法，也不能阻止主动伪造声明或摘要；传输摘要只保证收到的字节与发送方给出的摘要相符。

运行中，绑定了 `GameCore` 的客户端按配置的 `StateHashInterval` 发送 `GameSnapshot.ComputeStateHash` 的结果。服务器比较同一 tick 从不同玩家收到的哈希；发现不一致就进入重同步流程：

1. 服务器广播 `Pause(id, tick, administrator)`。客户端继续应用已收到的帧，直到暂停 tick，确认帧队列与暂停点对齐后再暂停自己的 `GameCore`，返回 `Paused`。
2. 全部所需玩家暂停后，服务器向管理员请求快照。管理员的 `ClientSyncController` 调用 `GameSnapshot.CaptureAsync` 捕获**自己当前的模拟状态**，服务器接收分块、核对长度与 SHA-256 后，把快照转发给其他玩家。
3. 接收端按偏移组装，校验摘要并在后台解码、构建状态，成功后应用到本地的 `GameCore` 并回报 `SnapshotApplied`。所有接收端确认后，服务器广播 `Resume(nextTick)`，客户端从暂停点之后继续，`MatchLoop` 根据新的 `AppliedTick` 重置进度。

因此，快照以管理员（也就是房主玩家）的本地状态为基准，而不是服务器根据回放计算出的真值。服务器核对传输完整性和摘要，但不判断该状态是否符合游戏规则，也没有独立依据来证明这份状态是正确模拟出来的。接受管理员的快照为恢复基线，是这套受信任帧同步模型的信任假设，不只是普通的传输细节。

重同步失败或超时不能被当作“已经对齐”。当前协议采用失败关闭的策略：无法完成同步时终止同步流程或房间，而不是带着未知差异继续运行；同一时刻只有一个同步流程，新的失配不能并发开启竞争性的暂停。同步流程把暂停点、快照和恢复 tick 绑定在一起，新增消息或恢复手段时必须保持这条因果链完整。快照重同步处理的是已连接参与者之间的状态分歧，不等于持久化、断线续玩或主机迁移；这些能力若需要引入，必须另行设计会话恢复和权威问题，不能默认由快照机制附带保证。

联机协议对参与人数、每玩家输入、地图、快照、分块和快照展开大小都有显式上限；部分可配置，部分还有不可越过的硬上限。具体数值属于协议与运行时配置。协议读取器对长度、数量、枚举、偏移和尾随字节都做检查，拒绝畸形或越界输入；这属于健壮性边界，同样不等于防作弊或对端可信。`NetworkOptions` 还提供加入、加载、回合和同步超时，以及底层连接重试参数。

## 7. 架构评阅：应保持的特质与固有取舍

下面讨论的是结构与信任模型带来的长期收益、约束和代价，不是进度清单，也不是按优先级排列的开发路线图。

### 7.1 值得保持的设计

**依赖方向和组合方式清楚。** Core 不依赖具体图形库、网络库或编辑器；Base 通过与其他模组相同的 `Mod` / `ModContext` 接口提供默认规则，并可在同一个程序集内同时提供客户端扩展；`Client.Api` 承载客户端 mod 与 UI/HUD 契约且不依赖 SFML；Client 才是把窗口、渲染、网络、内容和客户端 mod 拼起来的地方。编辑器能只引用 Core 和 Base 工作，正是这条边界的直接收益。平台扩展应当替换平台适配器，而不是把具体窗口、图形或传输 API 带进模拟内核。

**可变状态的生命周期是显式的。** 会话、对局和世界各有所有者，装载和失败路径有清理，`GameScene` 也不把对局塞给全局静态对象。内容在启动后封存，命令和资源通过延后结算改变状态，快照先构造再替换，这些都是比“到处可改的全局管理器”更可靠的选择。新增服务或缓存时，首先应能回答它属于哪一层、由谁释放、是否能被快照覆盖。

**扩展点划分到了恰当的粒度。** 内容定义、trait 绑定器、命令及 Applier、帧/队列系统、触发器和快照参与者分别对应“数据”“从数据组装实体”“玩家意图”“持续规则”“地图脚本”“持久状态”。默认内容模组本身已经使用这些入口，这比只给第三方留一个未经验证的插件接口更可信。扩展应优先通过已有接入点组合，只有通用能力和新的生命周期契约才上升为 Core 的职责。

**为确定性模拟提供了成套基础设施。** 固定点数学、统一 tick、整数或枚举化协议字段、命令队列、规范化状态哈希和可验证快照彼此配套。需要注意这是设计方向和已有机制，并不等于已经证明所有系统在任意平台上都完全确定；确定性是每条规则和每个扩展都必须维护的性质，不能只依赖底层类型。

**测试接缝与平台边界一致。** Core/Net 的逻辑可以不起窗口测试；Client 则需要验证真实图形后端下的表现和生命周期，测试用的窗口或图形设备只是可替换的实现，不能把客户端测试降格为完全无图形。协议边界、快照往返、重同步、超时和失败清理都应在各自所属层验证，避免用模拟内核的单测替代对网络或图形集成的检验。

### 7.2 必须明确的约束与取舍

**1. 联机架构是“受信任参与者之间的帧同步”，不是零信任或权威服务器。** 服务器只校验协议形状、输入归属、回合时机和有界载荷，不运行规则，也不判断一条命令在玩法上是否合法；每个客户端都在本地执行完整模拟。状态哈希可以发现诚实的参与者之间的计算结果分歧，但不能证明提交者诚实，也不能阻止房主提供与自己的模拟不符的快照。校验码只用于版本与内容一致性，**不防作弊，也不是安全边界**。

这不是靠更换校验算法或增加一次摘要核对就能补上的问题：服务器没有独立模拟，就没有判断客户端状态的权威依据。若安全模型需要抵抗被篡改的客户端或不信任的主机，就必须改变信任边界，例如引入权威模拟、服务端验证关键规则、权限与身份管理；那是另一种架构，不能把当前帧同步描述成已经具备这些性质。当前模型适合作为协作和一致性机制，但所有关于“完整性”的表述都必须限定在传输和一致性，不得暗示防篡改、防作弊或零信任。

**2. 确定性、快照完整性和恢复正确性由规则作者共同维护。** 新状态即使能正常运行，只要未进入组件编解码或 `IWorldSnapshotParticipant`，恢复后就可能丢失；影响未来模拟的缓存、计时器或模组状态也同样受此约束。摘要只能比较被规范化快照覆盖的状态，漏掉的状态不会因为 SHA-256 而自动被保护。新增系统、组件、触发器动作或模组状态时，应把“捕获、恢复、摘要一致”视为和业务逻辑同等的完成条件。

**3. 原始 ECS 和世界级服务很开放，纪律必须显式承担。** `GameWorld.World` 是公开的 Arch 世界，调用方可以直接销毁实体，绕过 `DestroyEntity` 中清理寻路、注销单位、通知监听器的流程；`RegisterService` / `GetService` 虽方便模组，但隐藏依赖关系，也让快照接管时迁移哪些服务成为需要维护的细节。默认应把 `SpawnEntity`、`DestroyEntity`、`QueueWorld` 和命令队列作为正常路径，只在确有性能或批处理需要时使用底层 ECS；如保留这种开放度，就应明确哪些绕过方式被允许，并为其后果负责。

**4. 可回收的程序集上下文不等于模组完全卸载，更不等于隔离。** Arch 的组件和数组注册表是进程全局的。模组只要注册了自定义非托管 ECS 组件，其类型就会被 Arch 保留，对应的可回收程序集上下文无法真正被 GC 收回；`EngineSession.Dispose` 保证的是逻辑会话隔离和引用清理。模组自行写入的静态缓存、注册到其他全局表的对象或启动的线程，也不会因回滚注册表而自动消失。因此整套内容会话的重载只能在能够接受这些保留对象的环境中做，若要求频繁热重载或强隔离，应优先考虑进程级隔离或明确限制模组程序集。模组在进程内是受信任代码，清单、校验和与程序集隔离解决的是兼容性、版本和装载顺序问题，不是恶意代码防护。

**5. 两套驱动承担不同契约，不能把渲染节奏当成模拟权威。** 通用 `GameLoop` 负责实时场景更新与渲染机会，`MatchLoop` 负责根据网络帧推进对局，回环运行则让单人复用网络路径。`GameLoop` 的追帧与丢弃积压策略属于实时调度，`MatchLoop` 的追赶上限属于输入帧消费，两者使用不同的 tick 和预算，不能混用。`RenderTime.Alpha` 只供表现插值，不能回写逻辑状态或决定网络帧是否成立；模拟只能消费固定的逻辑时间和已确认的输入。若未来增加其他对局驱动，应复用同一套命令、系统与快照契约，而不是复制或绕过模拟内核。

**6. 名称相近的对象需要按职责区分。** `GameCore` 是模拟状态组合，`GameContent` 是会话级内容注册；Core 的 `Resources`、World 的 `Resources` 和资源文件里的“资源”也是不同概念。`Core` 同时容纳通用框架与游戏规则，不能因为名称就把它当作与游戏无关的引擎。新增 API 时保持 `Content`、`Definitions`、`Blueprint`、`World`、`Asset` 的用词稳定，优先按对象职责和所有权判断落点，而不是按名称或调用方便程度放置状态。

## 8. 新代码放在哪里

| 需求 | 首选落点 | 需要同时检查的事项 |
| --- | --- | --- |
| 新单位、建筑、地形等已有类型的数据 | `res/base` 或模组的 `Contents` TOML | 引用使用来源内局部 ID 或完整 `mod:type/id`；确认蓝图能由现有 trait 组装 |
| 新玩法机制 | 优先作为 Base 或模组扩展；只有真正通用的基础设施才进 Core | 定义/trait/绑定器/组件成套设计；若进模组要正确登记 |
| 新玩家操作或系统间意图 | 结构体 `ICommand` 加 Applier；世界状态放 `IWorldScopedCommand`，玩家放 `IPlayerCommand` | 需要联机输入时实现 `INetworkCommand` 并注册 Applier；考虑命令在哪一轮生效、是否需要快照 |
| 持续规则 | `IFrameSystem`、`IQueueSystem` 或触发器 | 遵守 4.2 的顺序；区分“每 tick 处理”和“收到意图后改变状态”；跨世界状态不要默认属于单个世界 |
| 新的持久模拟状态 | 组件编解码或 `IWorldSnapshotParticipant` | 捕获/恢复/摘要测试；确保数据在封存前登记 |
| 新的网络消息或规则 | 现有 `TurnProtocol` / 节点只在协议本身要变时修改；玩法输入优先走命令 | 版本与兼容策略，边界校验、超时与重同步测试；不要把一致性校验当作权限或反作弊 |
| 新界面（HUD、控件、主题等） | 公共契约和控件放在 `Client.Api` 的 `UI` / `Markup` / `Hud`；SFML 表面、场景集成和宿主在 `Client`；客户端扩展入口是 `ClientMod` | 界面只读会话/对局状态并发起意图，不直接成为模拟状态的拥有者；通过 `ClientModContext` 注册 |
| 新渲染表现 | Client 的 `Rendering` / `Resource`；通用接口才放 Core `Framework.Graphics` | 不把 SFML 类型带进 Core；处理资源释放和相机/时间语义 |
| 新地图编辑能力 | `tools/mapEditor`，共享的数据结构放在 Core | 保持其产物仍是 `Map` 数据，不让编辑器成为运行时依赖 |

### 建议的源码阅读顺序

1. `src/EdgeOfPlain.Client/Program.cs`、`ClientContext.cs`：先弄清进程里有哪些长期对象，以及如何装载会话。
2. `src/EdgeOfPlain.Client.Api/Mods/ClientMod.cs`、`Mods/ClientModContext.cs`、`UI/`：看客户端 mod、UI/HUD 扩展契约和客户端 API 边界。
3. `src/EdgeOfPlain.Core/Mods/Loading/EngineHost.cs`、`Mods/ModContext.cs`、`Mods/ModResourceLoader.cs`：看内容如何从包变成已封存的 `GameContent`。
4. `src/EdgeOfPlain.Core/Game/GameContent.cs`、`Definitions/ContentDef.cs`、`Game/Blueprints/BlueprintManager.cs`：看数据如何成为实体。
5. `src/EdgeOfPlain.Core/Game/Worlds/GameCore.cs`、`GameWorld.cs`、`Game/Commands/`、`Game/Snapshots/GameSnapshot.cs`：看一局的状态归谁、如何推进、如何保存和验证。
6. `src/EdgeOfPlain.Net/TurnProtocol.cs`、`Client/ClientNetNode.cs`、`Client/ClientSyncController.cs`、`Server/ServerNetNode.cs`：看帧从哪里来、何时能步进、失配后如何恢复。
7. `src/EdgeOfPlain.Client/Net/MatchSession.cs`、`MatchLoop.cs`、`Scenes/GameScene.cs`、`Rendering/MapRenderPipeline.cs`：最后看客户端如何把会话、输入、模拟和画面接起来。
8. `src/EdgeOfPlain.Content.Base/BaseMod.cs`：把它当作“怎样正确写一个模组”的实例来读。

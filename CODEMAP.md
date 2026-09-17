# 《坠塔》代码目录（CODEMAP）

| | |
|---|---|
| 用途 | 功能 / 类 / 接口 / 数据表 → 文件路径的索引，**动代码前先在这里定位** |
| 更新时机 | 🔴 新建、移动、删除任何脚本、配置、场景、prefab 时，必须在**同一次提交**中更新本文件 |
| 读者 | 开工前必读——人类与 AI 同样适用 |
| 边界 | 只记"代码在哪、干什么"；协作动态进 `BOARD.md`，规则进 `DEVELOPMENT.md` |

## 使用规则（写给人类和 AI）

1. **修改任何代码之前**：先在下表定位目标文件；表中找不到 → 全局搜索找到后**必须回填本文件**，再动手改。
2. **新建文件之前**：先确认目录归属（§1），新文件建完立即登记到对应表格。
3. 表格"职责"列**不许留空**——一句话说不清这个类干什么，说明它不该被合入。
4. 优先修改已有文件；确需新文件又不确定归属，先在 BOARD.md 待办里登记问题，不要随手丢在根目录。

## 1. 目录结构（规划；标注「已建」为已落地）

```
Assets/
├── _Project/                 # 项目代码（全部自有代码只放这里）
│   ├── Core/                 # 待建：纯 C# 规则引擎，无 UnityEngine（asmdef: Core）
│   ├── Networking/           # 待建：NGO 封装、意图/分发、会话（asmdef: Networking）
│   ├── Gameplay/             # 【已建】MonoBehaviour 表现层（asmdef: Gameplay）：第一人称占位控制器 + 场景流
│   │   └── flow/             # 场景流：SceneTransition / SceneDoor / SceneFlow（休息区↔房间切换）
│   ├── UI/                   # 【已建】uGUI 界面（asmdef: UI，引用 UnityEngine.UI / Unity.TextMeshPro）
│   │   ├── boot/             # Boot 场景根 + 主菜单（BootSceneRoot / MainMenuPanel + prefab）
│   │   └── settings/         # 设置面板（SettingsPanel + prefab）
│   ├── Data/                 # 待建：ScriptableObject / JSON 数值配置
│   ├── Tests/                # 待建：EditMode / PlayMode
│   └── ThirdParty/           # 待建：外部代码，每个独立 asmdef，不改源码
├── Codely/
│   └── Fonts/                # TMP 中文回退字体（NotoSansSC-Regular + SDF，OFL 许可）
├── TextMesh Pro/              # TMP Essentials 基础资源
├── Scenes/
│   ├── Boot.scene             # 入口场景：主菜单（Build 首场景）
│   ├── Game.scene             # 休息区大厅场景：两扇 E 键门进入通用 Room
│   ├── Room.scene             # 通用事件房场景：两路共用，出口门回大厅（事件待接）
│   └── SampleScene.scene      # 引擎模板场景，已被 Boot 替代，待删除（Lobby 待建）
└── UOSLauncherEncrypt/       # UOS SDK 自带代码，【禁止修改】
```

## 2. 模块索引

| 模块 | 职责 | 状态 | 关键类/接口 | 路径 |
|---|---|---|---|---|
| Core 规则引擎 | 属性/伤害/恢复/内奸抽取/投票/事件结算/对局状态机 | 待建 | — | `Assets/_Project/Core/` |
| Networking | 意图上行、按可见性分发下行、会话与重连 | 待建 | — | `Assets/_Project/Networking/` |
| Gameplay | 场景内表现：移动、动画、交互、战斗演出 | 已起步（第一人称占位控制器 + 场景流） | FirstPersonController、SceneDoor、SceneFlow | `Assets/_Project/Gameplay/` |
| UI | 界面与面板，只订阅 Core 事件做渲染 | 已起步（主菜单落地） | MainMenuPanel、SettingsPanel、BootSceneRoot | `Assets/_Project/UI/` |
| GM/调试 | F1 面板：指定内奸、发道具、跳层、加速 | 待建 | — | `Assets/_Project/Gameplay/GM/` |
| 遥测 | 每局 JSON 日志落盘（种子+意图流+结果） | 待建 | — | `Assets/_Project/Networking/Telemetry/` |

## 3. 接口与公共 API

> 登记标准：被其他模块调用的公共类型。格式：`接口/类 ｜ 模块 ｜ 职责一句话 ｜ 文件路径`

| 接口/类 | 模块 | 职责 | 文件路径 |
|---|---|---|---|
| MainMenuPanel ｜ UI ｜ 主菜单按钮分发（开始游戏/一起玩为待接入桩） ｜ `Assets/_Project/UI/boot/MainMenuPanel.cs` |
| SettingsPanel ｜ UI ｜ 设置面板：音量与开关 ｜ `Assets/_Project/UI/settings/SettingsPanel.cs` |
| BootSceneRoot ｜ UI ｜ Boot 场景根：实例化主菜单 ｜ `Assets/_Project/UI/boot/BootSceneRoot.cs` |
| FirstPersonController ｜ Gameplay ｜ 第一人称占位移动/视角控制器（旧 Input Manager + CharacterController） ｜ `Assets/_Project/Gameplay/FirstPersonController.cs` |
| SceneTransition ｜ Gameplay ｜ 占位场景流：门 ID 跨场景静态传递，决定"回到来时的门" ｜ `Assets/_Project/Gameplay/flow/SceneTransition.cs` |
| SceneDoor ｜ Gameplay ｜ 场景门：玩家入触发区按 E 切换场景（Interact() 为共用入口） ｜ `Assets/_Project/Gameplay/flow/SceneDoor.cs` |
| SceneFlow ｜ Gameplay ｜ 场景引导：按门 ID 在对应出生点实例化玩家 prefab ｜ `Assets/_Project/Gameplay/flow/SceneFlow.cs` |

## 4. 数据表（数值配置）

> 所有数值只进数据不进代码（DEVELOPMENT.md §2.6）。新增表必须登记。

| 数据表 | 内容 | 格式 | 路径 |
|---|---|---|---|
| （待建：出身表、武器表、事件池、段位系数、纪要文案…） | | | |

## 5. 场景与关键 Prefab

| 名称 | 用途 | 路径 |
|---|---|---|
| Boot | 入口场景：主菜单（只含 BootSceneRoot prefab 实例，Build 首场景） | `Assets/Scenes/Boot.scene` |
| SampleScene | 引擎模板场景，已被 Boot 替代，**待删除**（Lobby 待建） | `Assets/Scenes/SampleScene.scene` |
| MainMenuPanel | 主菜单面板（开始游戏/一起玩/设置/退出游戏） | `Assets/_Project/UI/boot/MainMenuPanel.prefab` |
| SettingsPanel | 设置面板（音量，默认隐藏，由主菜单按需实例化） | `Assets/_Project/UI/settings/SettingsPanel.prefab` |
| BootSceneRoot | Boot 场景根管理器（Camera + EventSystem + 菜单引用） | `Assets/_Project/UI/boot/BootSceneRoot.prefab` |
| Game | 休息区大厅场景（蓝 Door_A / 橙 Door_B 按 E 进 Room；占位物块待美术替换） | `Assets/Scenes/Game.scene` |
| Room | 通用事件房场景（两路共用；绿出口门回大厅；事件待接） | `Assets/Scenes/Room.scene` |
| PlayerFirstPerson | 第一人称占位玩家 prefab（CharacterController + 主相机 + 控制器，由 SceneFlow 实例化） | `Assets/_Project/Gameplay/PlayerFirstPerson.prefab` |
| （待建：正式事件房间、其余 UI 面板、怪物 prefab…） | | |

## 6. 第三方依赖

> 引入审批流程见 `DEVELOPMENT.md` §9；详细版本与验证记录在 `Docs/依赖清单.md`。

| 包 | 用途 | 状态 |
|---|---|---|
| cn.unity.uos.launcher | UOS 服务入口（中继等） | 已装 |
| NGO（Netcode for GameObjects） | 联机框架 | 待引入，先分支验证团结兼容 |
| 语音 SDK（Photon Voice / Vivox） | 分路语音 + 吞声 | 待验证选型 |

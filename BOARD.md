# 《坠塔》项目公示板（BOARD）

| | |
|---|---|
| 用途 | 成员间同步"做了什么 / 在做什么 / 接下来做什么" |
| 更新时机 | 🔴 **每次向 GitHub 提交必须同步更新本文件**，文档与代码不同步的提交视为不完整提交 |
| 读者 | 开工前必读——人类与 AI 同样适用 |
| 边界 | 本文件只记协作信息：规则进 `DEVELOPMENT.md`，代码位置进 `CODEMAP.md` |

## 使用规则（写给人类和 AI）

1. **开工前**：`git pull` → 通读 `DEVELOPMENT.md` → 通读本文件「进行中」「待办」两节，确认接下来做什么、避开他人正在改的文件。
2. **完工后**：把本次成果写进「最近更新」，更新「进行中」「待办」的状态，再连同代码一起提交。
3. **只追加不删除**：历史条目不删，超过 10 条把最旧的剪进「归档」。
4. 条目格式见各节模板，不要自创格式——下游读者是 AI，格式一致它才读得懂。

## 项目当前状态

- 当前里程碑：**W1-2 网络底座**（4 人联机、主机权威、分路语音验证）
- 引擎：团结引擎 1.10.3 ｜ URP 切换：**未开始**（当前仍是 Built-in，P0 待办）
- 网络栈：NGO + UOS Sync-Relay（未接入）
- 语音 SDK：**未定**（Photon Voice / Vivox，W1 双验证后定）
- Demo 范围红线：见 `DEVELOPMENT.md` §8

## 进行中

> 格式：`- [ ] 任务（负责人 ｜ 分支名 ｜ 涉及文件 ｜ 开始日期）`；完成或放弃必须移走，本节不留死条目。

- （暂无）

## 待办（按优先级）

> 格式：`- [ ] P0/P1/P2 任务描述（建议负责人）`；完成后移入「最近更新」。

- [ ] P0 URP 管线切换：工程当前是 Built-in，趁工程为空立刻做，切完锁定
- [ ] P0 搭建 `Assets/_Project/` asmdef 骨架：UI / Gameplay 层已建（Gameplay 2026-09-17 随第一层灰盒落地），Core / Networking 待建
- [ ] P0 GitHub 仓库初始化，首次提交（代码 + 三文档 + .gitignore/.gitattributes）
- [ ] P1 NGO + UOS Sync-Relay 打通：两台机器跨网 4 人联机（W1-2 验收项）
- [ ] P1 语音 SDK 双验证：Photon Voice vs Vivox，硬指标=程序化分频道 + 服务端强制静音
- [ ] P1 TargetRpc 私密消息通道验证（塞一张假内奸卡，验证不进广播）
- [ ] P1 Core 规则引擎第一批单测：分配守恒 / 恢复上限 27 / 内奸权重抽取 / 投票阈值
- [ ] P2 主菜单入口接通：开始游戏→Game 场景加载、一起玩→NGO 大厅（待 Game 场景与联机里程碑落地后触发）
- [ ] P2 Room 事件闭环：房内事件（战斗/解密等，策划案 §7）完成→回大厅（待 Core 规则引擎）
- [ ] P2 用户侧实测 E 键门交互（两门分别进出，旧输入管线无法程序注入）

## 最近更新

> 格式：`### YYYY-MM-DD 模块: 摘要（提交人）`；正文三行以内：做了什么 / 关键文件 / 遗留问题。

### 2026-09-17 Gameplay: 休息区大厅 + 通用房间场景切换（AI）
- 重建 Game.scene 为休息区大厅（蓝 Door_A/橙 Door_B 按 E 进 Room）；新建通用 Room.scene（绿出口门回大厅，回到"来时的门"侧出生）；场景流三件套 SceneTransition/SceneDoor/SceneFlow；Build Settings 注册 Boot/Game/Room；运行时已验证回环（进门→房内碰撞→出门→出生点 x=-9 精确命中）
- 关键文件：Assets/_Project/Gameplay/flow/、Assets/Scenes/Game.scene、Assets/Scenes/Room.scene
- 遗留：房内无事件（待按策划案接 Core）；DEVELOPMENT.md §4"只保留 Boot/Lobby/Game 三场景"与现状 Boot/Game/Room 不一致，待技术负责人更新规则；真实 E 键待用户自测；Layer1World.prefab 已删除

### 2026-09-17 Gameplay: 第一人称控制器与第一层灰盒场景（AI）
- 新建 Gameplay asmdef 与第一人称占位控制器（WASD+鼠标，旧 Input Manager）；程序化搭建第一层灰盒：选路大厅→双路径各 3 事件房→歇脚平台→封印下行口；运行时已验证穿越全路径（后随场景流改造，灰盒双路径布局已被"休息区+通用房"替代，见下条）
- 关键文件：Assets/_Project/Gameplay/（Gameplay.asmdef、FirstPersonController.cs、PlayerFirstPerson.prefab、materials/）
- 遗留：灰盒物块待美术替换；正式房间需按数据表拆 prefab；事件逻辑/网络同步未接

### 2026-09-17 UI: 主菜单按钮点击反馈修复（AI）
- 排查"按钮点不动"：EventSystem/射线/按钮全链路实测正常，根因=桩按钮无可见反馈+悬停色差过弱；新增 toast 占位提示与高亮增强
- 关键文件：Assets/_Project/UI/boot/MainMenuPanel.cs、MainMenuPanel.prefab（Toast 子物体+按钮色差）
- 遗留：开始游戏/一起玩仍为桩（仅提示语）；用户侧若仍"瞄准按钮点不中"，需反馈显示器缩放/Game 视图缩放信息排查 Tuanjie 映射

### 2026-09-17 UI: 主菜单页与 Boot 入口场景（AI）
- 新增 Boot.scene 入口场景与 `_Project/UI` 层 asmdef；主菜单（开始游戏/一起玩/设置/退出游戏）+ 设置面板（音量）；配置 TMP 中文回退字体
- 关键文件：Assets/Scenes/Boot.scene、Assets/_Project/UI/（UI.asmdef、boot/、settings/）、Assets/Codely/Fonts/
- 遗留：开始游戏/一起玩为桩（待 Game 场景与 NGO 大厅接入）；设置音量未持久化；Core/Networking/Gameplay asmdef 待建

### 2026-09-16 工程: 仓库与协作工作流初始化（提交人）
- 建立三文档工作流（DEVELOPMENT.md / BOARD.md / CODEMAP.md），确定 Git + GitHub，废弃 Plastic
- 关键文件：DEVELOPMENT.md、BOARD.md、CODEMAP.md、.gitignore、.gitattributes
- 遗留：URP 未切换；网络与语音 SDK 均未验证

## 归档

> 「最近更新」超过 10 条后，把最旧的剪贴到这里。

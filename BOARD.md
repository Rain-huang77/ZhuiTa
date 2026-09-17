# 《坠塔》项目公示板（BOARD）

| | |
|---|---|
| 用途 | 成员间同步"做了什么 / 在做什么 / 接下来做什么" |
| 更新时机 | 🔴 **每次向 GitHub 提交必须同步更新本文件**，文档与代码不同步的提交视为不完整提交 |
| 读者 | 开工前必读——人类与 AI 同样适用 |
| 边界 | 本文件只记协作信息：规则进 `DEVELOPMENT.md`，代码位置进 `CODEMAP.md` |

## 使用规则（写给人类和 AI）

1. **开工前**：`git pull`（永远是第一步）→ 通读 `DEVELOPMENT.md` → 通读本文件「进行中」「待办」两节，确认接下来做什么、避开他人正在改的文件；推送被拒就 `git pull --rebase` 再推，**禁止 force push**。
2. **完工后**：把本次成果**追加**进「最近更新」，更新「进行中」「待办」的状态，连同代码一起 commit；push 非直连 `main` 时发 PR，由另一人合并。
3. **只追加不删除**：历史条目不删，超过 10 条把最旧的剪进「归档」；解决本文件的合并冲突时**保留双方条目**。
4. 条目格式见各节模板，不要自创格式——下游读者是 AI，格式一致它才读得懂；署名用 `@GitHub用户名`。

## 项目当前状态

- 仓库：https://github.com/Rain-huang77/ZhuiTa （私有，**共享仓库模式**：两人都有写权限，禁 Fork 流程，走分支 + PR）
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
- [ ] P0 搭建 `Assets/_Project/` asmdef 骨架：UI 层已建（2026-09-17 随主菜单落地），Core / Networking / Gameplay 待建
- [ ] P1 NGO + UOS Sync-Relay 打通：两台机器跨网 4 人联机（W1-2 验收项）
- [ ] P1 语音 SDK 双验证：Photon Voice vs Vivox，硬指标=程序化分频道 + 服务端强制静音
- [ ] P1 TargetRpc 私密消息通道验证（塞一张假内奸卡，验证不进广播）
- [ ] P1 Core 规则引擎第一批单测：分配守恒 / 恢复上限 27 / 内奸权重抽取 / 投票阈值
- [ ] P2 主菜单入口接通：开始游戏→Game 场景加载、一起玩→NGO 大厅（待 Game 场景与联机里程碑落地后触发）

## 最近更新

> 格式：`### YYYY-MM-DD 模块: 摘要（@GitHub用户名）`；正文三行以内：做了什么 / 关键文件 / 遗留问题。条目只追加不覆盖。

### 2026-09-17 文档: 协作工作流落地共享仓库模式（@Rain-huang77）
- 明确禁 Fork、分支→PR 互审合并、pull 纪律（开工/推前各一次）、冲突保留双方条目、大文件 50MB 报备
- 关键文件：DEVELOPMENT.md §5（升 V1.1）、BOARD.md 使用规则与待办
- 遗留：Kato-Shoko705 首次 clone 与 PR 闭环验证待完成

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

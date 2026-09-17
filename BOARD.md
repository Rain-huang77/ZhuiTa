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
- [ ] P2 主菜单入口接通：创建房间→NGO 主机房间、加入房间→NGO 客户端、图鉴→图鉴页、成就→成就页（待 Game 场景/数据表/联机里程碑落地后触发）

## 最近更新

> 格式：`### YYYY-MM-DD 模块: 摘要（@GitHub用户名）`；正文三行以内：做了什么 / 关键文件 / 遗留问题。条目只追加不覆盖。

### 2026-09-17 UI: 组过渡改为同步"滑动+渐隐/渐显"（AI）
- 用户反馈纯位移太突兀：改为旧组向左滑动（300px）同步渐隐、新组自右同步滑入并渐显（交叉进行，0.5s smoothstep）；中途帧截图+alpha 序列双重验证
- 关键文件：Assets/_Project/UI/boot/MainMenuPanel.cs（_groupSlideDistance/_groupSlideDuration）
- 遗留：无

### 2026-09-17 UI: 组过渡改为向左滑出滑入（AI）
- 应用户要求过渡由淡变改为位移：旧组向左滑出画面（-2200px）后隐藏消失，新组自右侧滑入复位；smoothstep 缓动+单帧推进钳制，每段 0.5s；四阶段逐帧采样（各 85 帧）验证单调平滑、终态归位
- 关键文件：Assets/_Project/UI/boot/MainMenuPanel.cs（GroupTransitionRoutine/SmoothStep）、MainMenuPanel.prefab（_groupSlideDuration/_slideOffscreenDistance）
- 遗留：无

### 2026-09-17 UI: 组过渡改为先后淡出淡入并钳制帧推进（AI）
- 修复"切组像瞬间消失"：编辑器低帧率（实测 ~20fps）下 0.3s 渐变只跨 4 帧即被跳完；改为旧组淡出尽→新组再淡入（各 0.5s），单帧推进钳制 50ms，实测每段 10 个均匀中间帧
- 关键文件：Assets/_Project/UI/boot/MainMenuPanel.cs（GroupTransitionRoutine）、MainMenuPanel.prefab
- 遗留：无

### 2026-09-17 UI: 菜单组切换淡入淡出过渡（AI）
- 主菜单组↔房间选择组改为 CanvasGroup 交叉淡变（0.3s，alpha 采样验证平滑）；过渡期间两组不可交互；悬停位移增加 OnDisable 重置
- 关键文件：Assets/_Project/UI/boot/MainMenuPanel.cs（GroupTransitionRoutine）、MainMenuPanel.prefab（组挂 CanvasGroup）
- 遗留：无新增

### 2026-09-17 UI: 开始游戏→房间选择子菜单（AI）
- 点击开始游戏隐藏主菜单组（含标题），同位置出现"创建房间/加入房间"（同款文字按钮样式）+弱化"返 回"；同场景双组切换，不加载新场景
- 关键文件：Assets/_Project/UI/boot/MainMenuPanel.cs、MainMenuPanel.prefab（MainMenuGroup/PlaySubMenuGroup 双组结构）
- 遗留：创建/加入房间为 toast 桩（待 NGO W1-2 接入）；本机录屏取证受 Game 视图实例干扰，已改用 ScreenCapture 截图验证

### 2026-09-17 UI: 菜单改为场景层级直置（AI）
- 移除运行时生成：删除 BootSceneRoot.cs（唯一职责是 Instantiate），菜单 prefab 嵌入根 prefab、设置面板嵌套进菜单 prefab，编辑器层级可直接查看调试
- 关键文件：Assets/_Project/UI/boot/MainMenuPanel.prefab、BootSceneRoot.prefab、MainMenuPanel.cs（_settingsPanel 直连嵌套实例）
- 遗留：无新增；未来 Boot 流程（加载/BGM/过场）落地时再重建根管理器脚本

### 2026-09-17 UI: 主菜单牢房主题视觉重构（AI）
- 按 falltower-ui 参考稿重构：AI 生成牢房背景图+鎏金"坠塔"艺术字；左侧文字菜单（开始游戏/图鉴/成就/设置/退出）+退出确认弹窗+古金配色 toast/设置面板
- 关键文件：Assets/_Project/UI/boot/（menu_bg.png、title_logo.png、MainMenuPanel.prefab、MenuButtonMotion.cs）、settings/SettingsPanel.prefab
- 遗留：图鉴/成就为桩；开屏视频未做（用户明确跳过）；背景交互热区（锁/笔记本/光洞缩放演出）未接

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

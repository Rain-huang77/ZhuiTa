using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using FallTower.Data;
using FallTower.Inventory;

namespace FallTower.Gameplay
{
    // 单局会话（V2.0(3) §1/§3.1/§20.2）：阶段状态机 + 会话级沙漏的唯一时钟源。
    // 静态状态 + SessionHost（DontDestroyOnLoad）跨场景存活；Boot/Lobby 视为局外（会话结束/复位）。
    //
    // 走停表（§1.2/§20.2 demo 等比）：
    //   走表 = 选路大厅/探索（含战斗，战斗耗时烧沙漏是设计核心）/王座厅/撤离读条；
    //   停表 = 短休整/平台休整/集结/结算。
    //   demo：沙漏 18:00、短休 25s、平台休整 90s、延时累计上限 180s（正式版 360s）。
    // 延时来源统一走 AddTime（急速清场 +30 已接战斗系统；沙漏碎片 +45/回响钟 +90 待各自系统调用）。
    // 归零 = 坠塔结局（§1.6）：判负演出 → 回 Boot。
    // 集结（Rally）阶段为多人仪式预留，demo 单机不进入。
    public static class SessionFlow
    {
        public enum Phase { Idle, Rally, RouteHall, Explore, RoomRest, PlatformRest, ThroneHall, Evacuation, Settle }

        public static event Action<Phase> PhaseChanged;
        public static event Action TimeAdded;   // 延时到账（HUD 闪烁钩）
        public static event Action Collapsed;   // 坠塔触发

        // —— demo 配置（正式版按人数档调整，§1.2/§16.9）——
        public static float InitialSeconds = 18f * 60f;  // demo 18 分钟（等比缩减）
        public static float DelayCapSeconds = 180f;      // demo 等比延时上限（正式版 +6 分钟 = 360）
        public static float RoomRestSeconds = 25f;       // §20.2 demo 短休 25s
        public static float PlatformRestSeconds = 90f;   // demo 平台休整 90s
        public static float EvacuationSeconds = 30f;     // §14-3 撤离仪式读条（game_config 注入）——BOSS 击破后走表读条，归零即坠塔
        public static int RoomsPerFloor = 3;             // Job8 扩产（2026-10-28）：每层 3 房（game_config 注入口径同此）
        public static int ForgeUsesPerFloor = 1;         // §12 每名玩家每层 1 次锻造（强化或修复二选一）

        private static float _evacuationElapsed;         // 撤离读条已走时长（Evacuation 相位内累计）

        public static Phase Current { get; private set; }
        public static bool Running { get; private set; }
        public static int Floor { get; private set; }
        public static float Remaining { get; private set; }
        public static float DelaysUsed { get; private set; }
        public static float ElapsedSeconds { get; private set; } // 对局真实时长（休整停表段一并计入）
        public static int RoomsCompletedThisFloor { get; private set; }
        public static bool PlatformRestDoneThisFloor { get; private set; } // Job8：层末平台休整只在 RestHub 厅发生一次（防重进刷停表）
        public static bool CollapsedFlag { get; private set; }
        public static float RestRemaining { get; private set; }
        public static float EvacuationRemaining => Mathf.Max(0f, EvacuationSeconds - _evacuationElapsed);

        // 段位（§11.1 表 11-1：2/2/3 分段——1-2 层壹段、3-4 层贰段、5-7 层与王座厅叁段）
        public static int TierOf(int floor)
        {
            if (floor <= 2) return 1;
            if (floor <= 4) return 2;
            return 3;
        }

        public static int CurrentTier => TierOf(Floor);

        // —— 房间奖励候选（§12.1 房间波次结算时登记，短休整面板三选一消费）——
        public static System.Collections.Generic.List<ItemDefinition> PendingRewards { get; } =
            new System.Collections.Generic.List<ItemDefinition>();

        // —— 纪要（§17.1 纪要碑：本层各路径实际事件公示，逐层回看）——
        public sealed class ChronicleEntry
        {
            public int Floor;
            public string Text;      // "房1：解密（星盘对位）✓" / "房2：战斗（塔鼠群）胜"
            public string Timestamp;
        }
        private static readonly System.Collections.Generic.List<ChronicleEntry> _chronicle =
            new System.Collections.Generic.List<ChronicleEntry>();
        public static System.Collections.Generic.IReadOnlyList<ChronicleEntry> Chronicle => _chronicle;

        // 锻造权（每层 1 次，§5.7；平台休整消费）
        public static bool ForgeUsedThisFloor { get; private set; }

        // —— 事件每局限次（§10.6 E7 每局 1 次 / §10.7 R2 每局 2 次；成功结算才计次，失败可重试）——
        private static readonly System.Collections.Generic.Dictionary<EventDefinition, int> _eventUses =
            new System.Collections.Generic.Dictionary<EventDefinition, int>();

        public static int EventUses(EventDefinition def) =>
            def != null && _eventUses.TryGetValue(def, out int n) ? n : 0;
        public static bool EventExhausted(EventDefinition def) =>
            def != null && def.MaxUsesPerMatch > 0 && EventUses(def) >= def.MaxUsesPerMatch;
        public static void RegisterEventUse(EventDefinition def)
        {
            if (def == null) return;
            _eventUses.TryGetValue(def, out int n);
            _eventUses[def] = n + 1;
        }

        // —— 精英首杀（§8.4 首杀 +5 币；会话级去重——demo 单局口径，联机版随存档迁移）——
        private static readonly System.Collections.Generic.HashSet<string> _eliteFirstKills =
            new System.Collections.Generic.HashSet<string>();

        // 首次击杀返回 true（发放首杀奖励），重复击杀返回 false
        public static bool RegisterEliteFirstKill(string monsterId) =>
            !string.IsNullOrEmpty(monsterId) && _eliteFirstKills.Add(monsterId);

        private static SessionHost _host;

        public static bool ClockWalking => Running && !CollapsedFlag &&
            (Current == Phase.RouteHall || Current == Phase.Explore ||
             Current == Phase.ThroneHall || Current == Phase.Evacuation);

        // —— 生命周期 ——

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            // 配置注入（DEVELOPMENT §3 初始化引导类例外，备案）：数值家在 game_config.asset，
            // 资产缺失时保持下方字段默认值 = 收编前行为，直开场景测试不受影响
            ApplyConfig(Resources.Load<GameConfigAsset>("game_config"));

            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single); // 首场景兜底（直开探索场景测试也能起会话）
        }

        // 会话级数值从配置资产灌入（§2.6 数值不进代码；字段保留默认值作资产缺失兜底）
        public static void ApplyConfig(GameConfigAsset cfg)
        {
            if (cfg == null) return;
            GameConfigAsset.SetActive(cfg);
            InitialSeconds = cfg.sandglassInitialSeconds;
            DelayCapSeconds = cfg.delayCapSeconds;
            RoomRestSeconds = cfg.roomRestSeconds;
            PlatformRestSeconds = cfg.platformRestSeconds;
            EvacuationSeconds = cfg.evacuationSeconds;
            RoomsPerFloor = cfg.roomsPerFloor;
            ForgeUsesPerFloor = cfg.forgeUsesPerFloor;
            Debug.Log("[Session] 配置注入：沙漏 " + FormatTime(InitialSeconds) + "、延时上限 " + DelayCapSeconds
                + "s、短休 " + RoomRestSeconds + "s、平台 " + PlatformRestSeconds + "s、每层 " + RoomsPerFloor + " 房");
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            string name = scene.name;
            if (IsOutOfMatch(name))
            {
                if (Running) EndMatch("回到局外");
                return;
            }
            if (!Running) StartMatch();

            int floor = FloorOfScene(name);
            if (floor > Floor)
            {
                Floor = floor;
                RoomsCompletedThisFloor = 0;
                PlatformRestDoneThisFloor = false;
                ResetForge(); // 锻造权每层恢复（§12 每名玩家每层 1 次）
                var attrBody = PlayerAttributesBody.Latest;
                if (attrBody != null) attrBody.BeginNewLayer(); // 短休恢复资格随新层恢复、不结转（§12.2）
                LogChronicle(floor >= ThroneFloor ? "踏入王座厅——锁链的巨像在王座上醒来" : "下行至第 " + floor + " 层");
                Debug.Log(floor >= ThroneFloor
                    ? "[Session] 踏入王座厅（塔顶，叁段）"
                    : "[Session] 下行至第 " + floor + " 层（短休恢复资格/锻造权已恢复）");
            }
            if (name == ThroneSceneName)
            {
                SetPhase(Phase.ThroneHall);
                return;
            }
            if (name == RestSceneName)
            {
                // 层末平台休整厅（Job8，2026-10-28）：本层房间数已毕且未休整过 → 进厅即平台休整
                // （RestPanel 在厅内弹出，纪要/重分配/锻造就地可用）；已休整过则照常走表，防重进刷停表
                if (RoomsCompletedThisFloor >= RoomsPerFloor && !PlatformRestDoneThisFloor)
                {
                    PlatformRestDoneThisFloor = true;
                    BeginPlatformRest();
                }
                else SetPhase(Phase.RouteHall);
                return;
            }
            SetPhase(IsRoomScene(name) ? Phase.Explore : Phase.RouteHall);
        }

        // 场景身份口径（同 IsOutOfMatch 的硬编码先例；改名需连场景与 RestDownRouter 一起改）
        public const string ThroneSceneName = "ThroneHall";  // 王座厅（FloorOfScene 记第 8 层）
        private const string RestSceneName = "Rest";         // 平台休整厅（RestHub）
        public const int ThroneFloor = 8;                     // HUD 塔身刻度顶格；叁段（5-7 层与王座）

        // Job8 场景矩阵扩产后的房间名口径：Room/Room2/Room3（F1 不带层前缀）、FloorN_Room/Room2/Room3、支线 SampleScene 系
        private static bool IsRoomScene(string sceneName)
        {
            return sceneName.StartsWith("Room", StringComparison.Ordinal)
                || sceneName.Contains("_Room")
                || sceneName.Contains("SampleScene");
        }

        private static bool IsOutOfMatch(string sceneName)
        {
            return sceneName == "Boot" || sceneName == "Lobby";
        }

        private static int FloorOfScene(string sceneName)
        {
            if (sceneName == ThroneSceneName) return ThroneFloor; // 王座厅=第 8 层（HUD 塔身刻度顶格；叁段含王座）
            if (sceneName.StartsWith("Floor") && sceneName.Length > 5)
            {
                int underscore = sceneName.IndexOf('_');
                int n;
                if (underscore > 5 && int.TryParse(sceneName.Substring(5, underscore - 5), out n)) return n;
            }
            return 1; // Game/Room/SampleScene = 第一层（不改名口径）
        }

        public static void StartMatch()
        {
            if (Running) return;
            Running = true;
            CollapsedFlag = false;
            Floor = FloorOfScene(SceneManager.GetActiveScene().name);
            Remaining = InitialSeconds;
            DelaysUsed = 0f;
            ElapsedSeconds = 0f;
            RoomsCompletedThisFloor = 0;
            PlatformRestDoneThisFloor = false;
            _evacuationElapsed = 0f;
            PendingRewards.Clear();
            _chronicle.Clear();
            _eventUses.Clear(); // 事件每局限次随新对局复位（E7 每局 1 次/R2 每局 2 次）
            _eliteFirstKills.Clear(); // 精英首杀随新对局复位
            ForgeUsedThisFloor = false;
            EnsureHost();
            SetPhase(Phase.RouteHall);
            Debug.Log("[Session] 对局开始：沙漏 " + FormatTime(Remaining) + "（demo 等比 18 分钟）");
        }

        public static void EndMatch(string reason)
        {
            if (!Running) return;
            Running = false;
            CollapsedFlag = false;
            SetPhase(Phase.Idle);
            PendingRewards.Clear();
            if (_host != null) { _host.EndHost(); _host = null; }
            // 随会话存活的局内 UI 单例必须随会话销毁：TowerTransitionUI（楼层横幅 sort=5000）与
            // RestPanel（sort=95）此前跨局残留，回主菜单后仍浮在 Boot 上（2026-10-29 实测泄漏）
            TowerTransitionUI.Shutdown();
            RestPanel.Shutdown();
            // 跨场景静态接力（背包物品/回响币/属性状态）必须随会话清空：玩家 OnDestroy 在场景卸载时
            // 会把当前状态写回静态缓存——死亡判负回 Boot 的路径不清场，下一局玩家会恢复上一局的
            // 死亡状态"出生即死"（2026-10-30 桥接实测抓到）。Gameplay 不能引用 Inventory 程序集，
            // 反射清（同 InGamePauseMenu.BackToMenu 的口径；该方法只覆盖暂停菜单退出路径）
            ClearCarryStatics();
            Debug.Log("[Session] 对局结束：" + reason);
        }

        // 反射清 PlayerInventory._carryOver/_carryCoins 与 PlayerAttributesBody._carry；
        // 目标类型缺失（程序集裁剪等）时静默跳过——不清场的后果是状态泄入新对局
        private static void ClearCarryStatics()
        {
            int stacks = 0;
            var invType = System.Type.GetType("FallTower.Inventory.PlayerInventory, Inventory");
            if (invType != null)
            {
                var listField = invType.GetField("_carryOver", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                if (listField != null && listField.GetValue(null) is System.Collections.IList list)
                {
                    stacks = list.Count;
                    list.Clear();
                }
                var coinsField = invType.GetField("_carryCoins", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                if (coinsField != null) coinsField.SetValue(null, 0);
            }
            var attrType = typeof(PlayerAttributesBody);
            var carryField = attrType.GetField("_carry", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            if (carryField != null)
                carryField.SetValue(null, System.Activator.CreateInstance(carryField.FieldType));
            Debug.Log("[Session] 静态接力已清空（背包 " + stacks + " 堆），新对局从零开始");
        }

        // —— 房间奖励候选（§12.1：房间波次结算时登记，短休整三选一消费）——

        // 从已装载的 ItemDefinition 池随机抽 count 件登记为待选奖励（demo 简化：全局资产池抽取）
        public static void RegisterRoomReward(int count)
        {
            if (!Running) return;
            PendingRewards.Clear();
            var loaded = Resources.FindObjectsOfTypeAll<ItemDefinition>();
            var usable = new System.Collections.Generic.List<ItemDefinition>();
            foreach (var d in loaded)
                if (d != null && !string.IsNullOrEmpty(d.ItemId) && d.name.StartsWith("item_", StringComparison.OrdinalIgnoreCase))
                    usable.Add(d);
            // 去重（Resources.FindObjectsOfTypeAll 可能返回重复引用）
            var unique = new System.Collections.Generic.HashSet<ItemDefinition>(usable);
            var bag = new System.Collections.Generic.List<ItemDefinition>(unique);
            for (int i = 0; i < count && bag.Count > 0; i++)
            {
                int pick = GameRandom.Index(bag.Count);
                PendingRewards.Add(bag[pick]);
                bag.RemoveAt(pick);
            }
            Debug.Log("[Session] 登记房间奖励候选 " + PendingRewards.Count + " 件");
        }

        // 玩家三选一：取第 index 件入背包，未选消失
        // （PlayerInventory 注入由 Flow 层回调完成——Gameplay→Inventory 成环不可直引）
        public static Action<ItemDefinition> RewardDeliverer;

        // —— 战利品币通道（同 RewardDeliverer 模式，Flow 层注入）——
        // 正=发放（战斗掉币/精英首杀/E01 斩杀奖励）、负=偷取（H06 拾荒，死亡不归还 §8.3）
        public static Action<int> CoinTransfer;

        public static ItemDefinition TakePendingReward(int index)
        {
            if (index < 0 || index >= PendingRewards.Count) return null;
            var picked = PendingRewards[index];
            RewardDeliverer?.Invoke(picked);
            PendingRewards.RemoveAt(index);
            LogChronicle("奖励取得：" + picked.DisplayName); // 纪要挂在数据层：无论面板/脚本哪条路径选取都入账（§17.1）
            Debug.Log("[Session] 奖励选取：" + picked.DisplayName);
            return picked;
        }

        public static void ClearPendingRewards()
        {
            PendingRewards.Clear();
        }

        // —— 纪要（§17.1 纪要碑）——

        public static void LogChronicle(string text)
        {
            _chronicle.Add(new ChronicleEntry { Floor = Floor, Text = text, Timestamp = DateTime.UtcNow.ToLocalTime().ToString("MM-dd HH:mm") });
        }

        public static void ConsumeForge()
        {
            ForgeUsedThisFloor = true;
        }

        public static void ResetForge()
        {
            ForgeUsedThisFloor = false;
        }

        // —— 沙漏（宿主每帧驱动）——

        internal static void Tick(float unscaledDt)
        {
            if (!Running || CollapsedFlag) return;
            ElapsedSeconds += unscaledDt;
            if (Current == Phase.RoomRest || Current == Phase.PlatformRest)
            {
                RestRemaining -= unscaledDt;
                if (RestRemaining <= 0f) EndRest();
                return;
            }
            if (ClockWalking)
            {
                Remaining -= unscaledDt;
                if (Remaining <= 0f)
                {
                    Remaining = 0f;
                    TowerCollapse();
                }
            }
            // 撤离仪式（Job10 复刻原型 game.ts runThrone/表14-3）：读条走表——沙漏归零已被上面的
            // TowerCollapse 收割（坠塔优先于撤离成功，归零之音类手段打不掉撤离仪式）；走完才判 escape 胜利。
            if (Current == Phase.Evacuation)
            {
                _evacuationElapsed += unscaledDt;
                if (_evacuationElapsed >= EvacuationSeconds)
                {
                    LogChronicle("撤离仪式完成——逃离坠塔");
                    BeginVictorySettle();
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                    SessionHud.ShowVictory("逃离坠塔",
                        "王座既空，锁链巨像轰然跪伏。撤离读条走完的刹那，塔门在你身后合拢——黎明刺破塔顶的黑暗。");
                }
            }
        }

        // 延时来源统一入口（§1.4）：急速清场 +30 / 沙漏碎片 +45 / 回响钟 +90 / 捷径门 +60 / 塔之垂怜 +30
        public static void AddTime(float seconds, string source)
        {
            if (!Running || CollapsedFlag || seconds <= 0f) return;
            float room = DelayCapSeconds - DelaysUsed;
            if (room <= 0f)
            {
                Debug.Log("[Sandglass] 延时已达上限 +" + DelayCapSeconds + "s（" + source + " 无效）");
                return;
            }
            float granted = Mathf.Min(seconds, room);
            DelaysUsed += granted;
            Remaining += granted;
            TimeAdded?.Invoke();
            Debug.Log("[Sandglass] +" + granted.ToString("0") + "s（" + source + "）剩余 " + FormatTime(Remaining)
                + (granted < seconds ? "（累计延时触顶，溢出无效）" : ""));
        }

        // 烧沙漏（§10.3 解密失败烧 20 秒/陷阱绕行耗时等惩罚性扣时）：
        // 与 AddTime 的延时上限相互独立——上限只管"赚"，罚时间直扣；可把沙漏直接烧到坠塔（§10.3 设计明示）。
        public static void BurnTime(float seconds, string reason)
        {
            if (!Running || CollapsedFlag || seconds <= 0f) return;
            Remaining -= seconds;
            TimeAdded?.Invoke();
            if (Remaining <= 0f)
            {
                Remaining = 0f;
                Debug.Log("[Sandglass] -" + seconds.ToString("0") + "s（" + reason + "）剩余 00:00");
                return; // 归零由宿主下一帧 Tick 收尾（触发坠塔流程）
            }
            Debug.Log("[Sandglass] -" + seconds.ToString("0") + "s（" + reason + "）剩余 " + FormatTime(Remaining));
        }

        // —— 休整（§12 停表阶段；Job7 接面板后由面板驱动；超时自动确认）——

        public static void BeginRoomRest()
        {
            if (!Running || CollapsedFlag) return;
            if (Current == Phase.RoomRest || Current == Phase.PlatformRest) return;
            RestRemaining = RoomRestSeconds;
            SetPhase(Phase.RoomRest);
            Debug.Log("[Session] 短休整 " + RoomRestSeconds + "s（沙漏停表）");
        }

        public static void BeginPlatformRest()
        {
            if (!Running || CollapsedFlag) return;
            RestRemaining = PlatformRestSeconds;
            SetPhase(Phase.PlatformRest);
            Debug.Log("[Session] 平台休整 " + PlatformRestSeconds + "s（沙漏停表）");
        }

        public static void EndRest()
        {
            if (Current != Phase.RoomRest && Current != Phase.PlatformRest) return;
            if (Current == Phase.RoomRest)
            {
                RoomsCompletedThisFloor++;
                // Job8（2026-10-28）：层末平台休整不再在房间内自动链入——移师 RestHub 厅：
                // 第 3 房短休结束回探索，玩家出东门进 Rest 厅，OnSceneLoaded 检层毕即 BeginPlatformRest。
            }
            SetPhase(Phase.Explore);
            Debug.Log("[Session] 休整结束，恢复走表");
        }

        public static void SkipRest()
        {
            RestRemaining = 0f;
            EndRest();
        }

        // 王座厅胜利（B01 击破，Job8）：停表进结算相位；结算画面由 SessionHud.ShowVictory 接管
        // （统计/回 Boot 按钮/30s 超时兜底均内建；回 Boot 后由场景钩子 EndMatch 收尾）
        public static void BeginVictorySettle()
        {
            if (!Running) return;
            SetPhase(Phase.Settle);
            Debug.Log("[Session] 王座既空——胜利结算（停表）");
        }

        // 玩家死亡判负（Job10 补，原型 game.ts outcome=allLoyalDead 同口径）：同域两项归零后
        // 单机无队友可续——停表进结算相位出判负画面。此前死亡只停用 FPC：玩家冻结在原地、
        // 光标锁定、战斗内则卡在败北面板，无任何出路（2026-10-29 用户实测）。
        // 联机版按存活人数分流转（有人可续=观战/救援；全灭=此结算），阶段 2 接管。
        public static void OnLocalPlayerDied()
        {
            if (!Running || CollapsedFlag) return;
            SetPhase(Phase.Settle);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            SessionHud.ShowDefeat("全　灭", "同域两项归零——你倒在塔的黑暗里，再没有站起来。（单机判负）");
            Debug.Log("[Session] 玩家倒下——判负结算（停表，出判负画面）");
        }

        // 撤离仪式（表14-3，原型 game.ts runThrone 复刻 2026-10-28）：BOSS 击破后 30s 读条走表——
        // 读条期沙漏归零仍是坠塔（ClockWalking 分支收割）；走完才判 escape 胜利（Tick 收尾出结算画面）。
        public static void BeginEvacuation()
        {
            if (!Running || CollapsedFlag) return;
            _evacuationElapsed = 0f;
            SetPhase(Phase.Evacuation);
            Debug.Log("[Session] 撤离仪式读条 " + EvacuationSeconds.ToString("0") + "s（沙漏走表——归零即坠塔）");
        }

        // —— 坠塔（§1.6：塔身合拢 → 全队判负 → 内奸胜）——

        private static void TowerCollapse()
        {
            CollapsedFlag = true;
            SetPhase(Phase.Settle);
            Debug.Log("[Session] 沙漏归零——坠塔（内奸胜，单机判负）");
            Collapsed?.Invoke();
            // 结算画面（含回主菜单按钮+超时兜底）由 SessionHud 接管；回 Boot 后由场景钩子 EndMatch
        }

        // —— 调试/验证口 ——

        public static void DebugSetRemaining(float seconds)
        {
            Remaining = Mathf.Max(0f, seconds);
        }

        internal static void SetPhase(Phase phase)
        {
            if (Current == phase) return;
            Current = phase;
            PhaseChanged?.Invoke(phase);
        }

        private static void EnsureHost()
        {
            if (_host != null) return;
            var go = new GameObject("SessionHost");
            _host = go.AddComponent<SessionHost>();
            UnityEngine.Object.DontDestroyOnLoad(go);
        }

        internal static void ClearHostRef()
        {
            _host = null;
        }

        public static string FormatTime(float seconds)
        {
            int total = Mathf.CeilToInt(Mathf.Max(0f, seconds));
            return string.Format("{0:00}:{1:00}", total / 60, total % 60);
        }
    }
}

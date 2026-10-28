using UnityEngine;

namespace FallTower.Data
{
    // 全局玩法配置（DEVELOPMENT §2.6 数值不进代码）：沙漏/休整/延时/急速清场/石碑档线/盲盒概率等
    // 会话级数值的唯一家，经「FallTower/生成游戏配置与数据表」落盘到 Values/Resources/game_config.asset，
    // 由 SessionFlow.Bootstrap 注入（Resources.Load 字符串路径属 §3 红线的"初始化引导类唯一例外"，此处备案）。
    // 字段默认值 = 2026-10-20 收编前的代码硬编码值：资产缺失或未注入时，行为与收编前完全一致。
    [CreateAssetMenu(fileName = "game_config", menuName = "FallTower/Game Config")]
    public class GameConfigAsset : ScriptableObject
    {
        [Header("沙漏（§1/§20.2 demo 等比缩减）")]
        public float sandglassInitialSeconds = 1080f;   // demo 18 分钟
        public float delayCapSeconds = 180f;            // 延时上限（正式版 360）
        public float evacuationSeconds = 30f;           // 撤离仪式读条（§14-3 表：BOSS 击破后走表，归零即坠塔）

        [Header("休整（§12/§20.2，沙漏停表段）")]
        public float roomRestSeconds = 25f;             // 房间后短休整
        public float platformRestSeconds = 90f;         // 层末平台休整

        [Header("塔层结构（Job8 扩产：2026-10-28 起每层 3 房）")]
        public int roomsPerFloor = 3;
        public int forgeUsesPerFloor = 1;               // §5.7/§12 每名玩家每层锻造次数

        [Header("王座厅（§20.1 demo：3 下行层后进简化王座厅；正式版 7）")]
        public int floorsBeforeThrone = 3;              // RestHub 下行门路由：第 N 层平台休整后进王座厅

        [Header("战斗（§5.1）")]
        public float swiftClearBonusSeconds = 30f;      // 急速清场：2 轮内终局的沙漏奖励

        [Header("石碑侦读（§11.3 三档：智≥8 真实 / 模糊 / ≤3 误读）")]
        public int routeStoneVagueMinWit = 4;           // 模糊诗句档下限（≥8 走 CheckGates.Basic）

        [Header("黑市盲盒（§10.5 E3 概率表，单位 %；四档与文案精确一致：60/20/5/10 合计 95%，剩余 5% 缺口兜底归普通档——2026-10-21 用户拍板）")]
        public int blindBoxCommonPercent = 60;
        public int blindBoxRarePercent = 20;
        public int blindBoxEpicPercent = 5;
        public int blindBoxEmptyPercent = 10;

        private static GameConfigAsset _active;

        // 全项目消费口：未注入（直跑测试/资产缺失）时退回内存默认实例——数值与收编前硬编码一致
        public static GameConfigAsset Active
        {
            get
            {
                if (_active == null) _active = CreateInstance<GameConfigAsset>();
                return _active;
            }
        }

        public static void SetActive(GameConfigAsset cfg)
        {
            if (cfg != null) _active = cfg;
        }

        // 是否已由真实资产注入（验证用：false = 正在跑内存默认值）
        public static bool IsAssetBacked => _active != null;
    }
}

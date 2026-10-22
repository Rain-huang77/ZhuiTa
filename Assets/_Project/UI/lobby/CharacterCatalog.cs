using System;
using UnityEngine;

namespace FallTower.UI
{
    // 角色目录数据入口（DEVELOPMENT §2.6：罪行文案与基础数值不进代码，统一放 Resources 下的 JSON，
    // 策划改数值/文案只动数据文件）。本类属于初始化引导类，是 §3「字符串路径 Resources.Load」唯一
    // 豁免口——除本文件与图元小人配色解析外，任何新代码不得再引用 Resources 字符串路径。

    [Serializable]
    public class PrisonerDef
    {
        public string job;
        public string name;
        public string crime;
        public string accessory;
        public string bodyColor;
        public string accentColor;
        public int power;
        public int agility;
        public int intellect;
        public int spirit;
        // 人物设定案 V0.1 的档案展示字段（2026-10-12 需求）：选人特写时随信息面板展示
        public string age;         // 档案行：年代 · 年龄 · 性别
        public string personality; // 性格
        public string reason;      // 入塔理由
        public string hook;        // 叙事钩子（设定案无独立钩子的角色用塔志文案）
    }

    [Serializable]
    public class PrisonerTable
    {
        public PrisonerDef[] prisoners;
    }

    public static class CharacterCatalog
    {
        public const int FigurePageCapacity = 4;

        private static PrisonerDef[] _prisoners;

        public static PrisonerDef[] Prisoners
        {
            get
            {
                if (_prisoners == null) TryLoad();
                return _prisoners;
            }
        }

        // 首次访问时从 Resources 读取 prisoners.json；失败返回 false（调用方按零角色处理，
        // 不抛异常——引导期缺数据只影响本界面，不应打断对局链路）。
        public static bool TryLoad()
        {
            if (_prisoners != null) return _prisoners.Length > 0;

            var text = Resources.Load<TextAsset>("prisoners");
            if (text == null)
            {
                Debug.LogError("[Lobby] 找不到 Resources/prisoners.json——角色目录数据缺失");
                _prisoners = Array.Empty<PrisonerDef>();
                return false;
            }

            var table = JsonUtility.FromJson<PrisonerTable>(text.text);
            _prisoners = table != null && table.prisoners != null
                ? table.prisoners
                : Array.Empty<PrisonerDef>();
            return _prisoners.Length > 0;
        }

        // 出身总点数恒 36（DEVELOPMENT §6 出身表约束）：编辑 JSON 后可用本校验提示策划配错。
        public static bool IsStatSumValid(PrisonerDef def)
        {
            return def.power + def.agility + def.intellect + def.spirit == 36;
        }

        // "#RRGGBB" → Color；非法写法回退为中性灰并告警，不让一个配色笔误毁掉整屏人物。
        public static Color ParseColor(string hex, Color fallback)
        {
            if (string.IsNullOrEmpty(hex)) return fallback;
            if (hex[0] != '#') hex = "#" + hex;
            return ColorUtility.TryParseHtmlString(hex, out var color) ? color : fallback;
        }

        public static int PageCount(int total)
        {
            return Mathf.Max(1, Mathf.CeilToInt(total / (float)FigurePageCapacity));
        }
    }
}

namespace FallTower.Core
{
    // 玩家伤害公式（V2.0(3) §5.2.1/§5.2.3）：属性"当前值"进入修正，武器/媒介威力与强化、词条另行叠加。
    // 物理伤害至少为 1（§6.1 徒手 W01 红线）；精神伤害受 4 点软上限约束（精神流不跨过物理主战线）。
    // "对怪物无效的精神伤害"由战斗层按目标类别拦截，本公式只算数值。
    public static class DamageMath
    {
        public const int SpiritSoftCap = 4;

        // 属性修正表（当前力量→物理、当前神志→精神共用）：0-3:-1 / 4-7:0 / 8-10:+1 / 11-12:+2
        public static int AttributeModifier(int currentValue)
        {
            if (currentValue <= 3) return -1;
            if (currentValue <= 7) return 0;
            if (currentValue <= 10) return 1;
            return 2;
        }

        // 物理 = 武器威力 + 当前力量修正 + 强化 + 词条；至少 1（徒手红线）
        public static int Physical(int weaponPower, int strengthCurrent, int enhancement = 0, int traitBonus = 0)
        {
            int raw = weaponPower + AttributeModifier(strengthCurrent) + enhancement + traitBonus;
            return raw < 1 ? 1 : raw;
        }

        // 精神 = 媒介威力 + 当前神志修正 + 词条；软上限 4、下限 0
        public static int Spirit(int mediumPower, int sanityCurrent, int traitBonus = 0)
        {
            int raw = mediumPower + AttributeModifier(sanityCurrent) + traitBonus;
            if (raw < 0) raw = 0;
            if (raw > SpiritSoftCap) raw = SpiritSoftCap;
            return raw;
        }
    }
}

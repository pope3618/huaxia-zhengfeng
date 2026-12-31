using System.Collections.Generic;
using BattleCore.Math;

namespace BattleCore.Combat
{
    public enum BattleSide : byte
    {
        SideA = 0,
        SideB = 1
    }

    public sealed class UnitSetup
    {
        public int EntityId;
        public int GeneralId;
        public BattleSide Side;
        public int Row;      // 0 前排 / 1 中排 / 2 后排
        public int Col;      // 0..2
        public string TroopId;
        public int Level;
    }

    public sealed class BuffState
    {
        public int TypeId;
        public int RemainingTicks;
        public Fixed64 Value;
    }

    public sealed class UnitState
    {
        public int EntityId;
        public int GeneralId;
        public string Faction;
        public string Class;
        public string TroopId;
        public BattleSide Side;
        public int Row;
        public int Col;
        public int Level;

        public Fixed64 MaxHp;
        public Fixed64 Hp;
        public Fixed64 Atk;
        public Fixed64 Def;
        public Fixed64 CritRate;
        public Fixed64 SkillPower;
        public Fixed64 AttackSpeed;
        public Fixed64 Energy;
        public Fixed64 BaseDamageReduction;

        public int CooldownTicks;
        public int AttackCooldownTicks;
        public bool Alive = true;
        public readonly List<BuffState> Buffs = new List<BuffState>();

        // 机制基准值（由配置初始化，机制每 tick 重算修正比例，避免复利叠加）
        public Fixed64 BaseMaxHp;
        public Fixed64 BaseAtk;
        public Fixed64 BaseDef;
        public Fixed64 BaseSkillPower;

        // 势力机制修正比例（每 tick 清零后由各机制重算）
        public Fixed64 MechanicAtkBonus;
        public Fixed64 MechanicDefBonus;
        public Fixed64 MechanicHpFactorBonus;
        public Fixed64 MechanicSkillPowerBonus;
        public Fixed64 MechanicDrBonus;
        public Fixed64 MechanicSpeedBonus;
        public Fixed64 MechanicRangeBonus;
        public Fixed64 MechanicLifesteal;

        // 持久机制状态（纳入战报哈希）
        public int ShotCount;
        public bool TengjiaIgnited;

        public bool EnergyFull => Alive && Energy.Raw >= BattleCore.Config.BattleConstants.EnergyMax * Fixed64.One;
    }
}

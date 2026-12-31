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

        public bool EnergyFull => Alive && Energy.Raw >= BattleCore.Config.BattleConstants.EnergyMax * Fixed64.One;
    }
}

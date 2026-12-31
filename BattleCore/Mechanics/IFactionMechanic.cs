using BattleCore.Combat;
using BattleCore.Math;

namespace BattleCore.Mechanics
{
    /// <summary>
    /// 势力机制效果器接口。机制按 (BattleSide, Faction) 实例化，双方同势力互不干扰。
    /// 所有实现必须只用整数/Q16.16 运算，禁止浮点与不确定遍历顺序。
    /// </summary>
    public interface IFactionMechanic
    {
        string MechanicId { get; }

        void OnBattleStart(BattleContext ctx, BattleSide side);

        void OnTick(BattleContext ctx, BattleSide side, int tick);

        void OnBeforeDamage(BattleContext ctx, BattleSide side, UnitState attacker, UnitState target,
            ref Fixed64 damageScale, ref Fixed64 effectiveDef, bool isSkill);

        void OnAfterDamage(BattleContext ctx, BattleSide side, UnitState attacker, UnitState target,
            Fixed64 dealt, bool isSkill);

        void OnKill(BattleContext ctx, BattleSide side, UnitState killer, UnitState victim);

        void OnSkillCast(BattleContext ctx, BattleSide side, UnitState caster);
    }

    /// <summary>空实现基类，机制只需覆写关心的生命周期钩子。</summary>
    public abstract class FactionMechanicBase : IFactionMechanic
    {
        public abstract string MechanicId { get; }
        public virtual void OnBattleStart(BattleContext ctx, BattleSide side) { OnTick(ctx, side, 0); }
        public virtual void OnTick(BattleContext ctx, BattleSide side, int tick) { }
        public virtual void OnBeforeDamage(BattleContext ctx, BattleSide side, UnitState attacker, UnitState target,
            ref Fixed64 damageScale, ref Fixed64 effectiveDef, bool isSkill) { }
        public virtual void OnAfterDamage(BattleContext ctx, BattleSide side, UnitState attacker, UnitState target,
            Fixed64 dealt, bool isSkill) { }
        public virtual void OnKill(BattleContext ctx, BattleSide side, UnitState killer, UnitState victim) { }
        public virtual void OnSkillCast(BattleContext ctx, BattleSide side, UnitState caster) { }

        protected static Fixed64 Percent(int p) => Fixed64.FromInt(p) / Fixed64.FromInt(100);

        /// <summary>读取/写入按 (side, 机制ID) 隔离的确定性状态槽。</summary>
        protected static int[] State(BattleContext ctx, BattleSide side, string id)
            => ctx.GetState(side, id);
    }
}

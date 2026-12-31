using BattleCore.Combat;
using BattleCore.Config;
using BattleCore.Math;

namespace BattleCore.Mechanics
{
    /// <summary>楚·破釜：生命低于 50% 时每损失 10% 生命 +6% 攻击，上限 +30%，并获 15% 移速。</summary>
    public sealed class ChuPoFu : FactionMechanicBase
    {
        public override string MechanicId => "破釜";

        public override void OnTick(BattleContext ctx, BattleSide side, int tick)
        {
            var s = State(ctx, side, MechanicId);
            int maxTiers = 0;
            for (int i = 0; i < ctx.Units.Count; i++)
            {
                var u = ctx.Units[i];
                if (!u.Alive || u.Side != side || u.Faction != "楚" || u.MaxHp.Raw <= 0) continue;
                int ratio = (int)(((long)u.Hp.Raw << Fixed64.Shift) / u.MaxHp.Raw);
                int tiers = ratio < 32768 ? (32768 - ratio) / 6553 : 0;
                if (tiers > 5) tiers = 5;
                if (tiers < 0) tiers = 0;
                if (tiers > maxTiers) maxTiers = tiers;
                Fixed64 bonus = Percent(6 * tiers);
                if (bonus.Raw > u.MechanicAtkBonus.Raw) u.MechanicAtkBonus = bonus;
                Fixed64 spd = Percent(15);
                if (spd.Raw > u.MechanicSpeedBonus.Raw) u.MechanicSpeedBonus = spd;
            }
            s[0] = maxTiers;
        }
    }

    /// <summary>秦·连坐：上阵 ≥3 秦将且无阵亡时全军减伤 12%，阵亡 1 人减半、2 人失效。</summary>
    public sealed class QinLianZuo : FactionMechanicBase
    {
        public override string MechanicId => "连坐";

        public override void OnBattleStart(BattleContext ctx, BattleSide side)
        {
            var s = State(ctx, side, MechanicId);
            int qin = 0;
            for (int i = 0; i < ctx.Units.Count; i++)
            {
                var u = ctx.Units[i];
                if (u.Alive && u.Side == side && u.Faction == "秦") qin++;
            }
            s[2] = qin; // 记录开局上阵秦将数，阵亡不撤销机制条件
        }

        public override void OnKill(BattleContext ctx, BattleSide side, UnitState killer, UnitState victim)
        {
            if (victim.Side == side) State(ctx, side, MechanicId)[0]++;
        }

        public override void OnTick(BattleContext ctx, BattleSide side, int tick)
        {
            var s = State(ctx, side, MechanicId);
            if (s[2] == 0) OnBattleStart(ctx, side);
            int drPct = 0;
            if (s[2] >= 3)
            {
                if (s[0] == 0) drPct = 12;
                else if (s[0] == 1) drPct = 6;
            }
            Fixed64 dr = Percent(drPct);
            for (int i = 0; i < ctx.Units.Count; i++)
            {
                var u = ctx.Units[i];
                if (!u.Alive || u.Side != side) continue;
                if (dr.Raw > u.MechanicDrBonus.Raw) u.MechanicDrBonus = dr;
            }
            s[1] = drPct;
        }
    }

    /// <summary>赵·胡服骑射：骑兵移速 +12%、射程 +10%，普攻附带 8% 溅射。</summary>
    public sealed class ZhaoHuFuQiShe : FactionMechanicBase
    {
        public override string MechanicId => "胡服骑射";

        public override void OnTick(BattleContext ctx, BattleSide side, int tick)
        {
            for (int i = 0; i < ctx.Units.Count; i++)
            {
                var u = ctx.Units[i];
                if (!u.Alive || u.Side != side || u.TroopId != "cavalry") continue;
                Fixed64 spd = Percent(12), range = Percent(10);
                if (spd.Raw > u.MechanicSpeedBonus.Raw) u.MechanicSpeedBonus = spd;
                if (range.Raw > u.MechanicRangeBonus.Raw) u.MechanicRangeBonus = range;
            }
        }

        public override void OnAfterDamage(BattleContext ctx, BattleSide side, UnitState attacker, UnitState target, Fixed64 dealt, bool isSkill)
        {
            if (attacker.Side != side || isSkill || attacker.TroopId != "cavalry" || !attacker.Alive) return;
            ctx.DealSplash(attacker, target, Percent(8));
            State(ctx, side, MechanicId)[0]++;
        }
    }

    /// <summary>西汉·善将将：刘邦在场时其他西汉武将主属性 +8%，每名异势力额外 +2%（上限 +6%）。</summary>
    public sealed class XiHanShanJiangJiang : FactionMechanicBase
    {
        public override string MechanicId => "善将将";

        public override void OnTick(BattleContext ctx, BattleSide side, int tick)
        {
            var s = State(ctx, side, MechanicId);
            bool liuBangAlive = false;
            int foreign = 0;
            for (int i = 0; i < ctx.Units.Count; i++)
            {
                var u = ctx.Units[i];
                if (!u.Alive || u.Side != side) continue;
                if (ctx.IsGeneral(u, "刘邦")) liuBangAlive = true;
                if (u.Faction != "西汉") foreign++;
            }
            if (!liuBangAlive) { s[0] = 0; return; }
            int extra = System.Math.Min(6, foreign * 2);
            int pct = 8 + extra;
            s[0] = pct;
            Fixed64 bonus = Percent(pct);
            for (int i = 0; i < ctx.Units.Count; i++)
            {
                var u = ctx.Units[i];
                if (!u.Alive || u.Side != side || u.Faction != "西汉" || ctx.IsGeneral(u, "刘邦")) continue;
                ApplyPrimary(u, bonus);
            }
        }

        private static void ApplyPrimary(UnitState u, Fixed64 bonus)
        {
            if (u.Class == "武力" && bonus.Raw > u.MechanicAtkBonus.Raw) u.MechanicAtkBonus = bonus;
            else if (u.Class == "智力" && bonus.Raw > u.MechanicSkillPowerBonus.Raw) u.MechanicSkillPowerBonus = bonus;
            else if (u.Class == "统帅")
            {
                if (bonus.Raw > u.MechanicDefBonus.Raw) u.MechanicDefBonus = bonus;
                if (bonus.Raw > u.MechanicHpFactorBonus.Raw) u.MechanicHpFactorBonus = bonus;
            }
        }
    }

    /// <summary>东汉·云台：上阵 ≥3 东汉武将时全军每秒回复 1.2% 最大生命；≥5 名时额外减伤 10%。</summary>
    public sealed class DongHanYunTai : FactionMechanicBase
    {
        public override string MechanicId => "云台";

        public override void OnTick(BattleContext ctx, BattleSide side, int tick)
        {
            var s = State(ctx, side, MechanicId);
            int han = 0;
            for (int i = 0; i < ctx.Units.Count; i++)
            {
                var u = ctx.Units[i];
                if (u.Alive && u.Side == side && u.Faction == "东汉") han++;
            }
            s[0] = han;
            if (han < 3) return;
            Fixed64 dr = han >= 5 ? Percent(10) : Fixed64.Zero;
            bool heal = tick % BattleConstants.TickRate == 0;
            for (int i = 0; i < ctx.Units.Count; i++)
            {
                var u = ctx.Units[i];
                if (!u.Alive || u.Side != side) continue;
                if (dr.Raw > u.MechanicDrBonus.Raw) u.MechanicDrBonus = dr;
                if (heal) ctx.Heal(u, u.MaxHp * Percent(12) / Fixed64.FromInt(10)); // 1.2% = 12/1000
            }
            if (heal) s[1]++;
        }
    }

    /// <summary>魏·挟天子：击杀后曹操及魏将攻击 +8%，叠 3 层，持续 8 秒。</summary>
    public sealed class WeiXieTianZi : FactionMechanicBase
    {
        public override string MechanicId => "挟天子";

        public override void OnKill(BattleContext ctx, BattleSide side, UnitState killer, UnitState victim)
        {
            if (killer.Side != side || !killer.Alive) return;
            if (killer.Faction != "魏" && !ctx.IsGeneral(killer, "曹操")) return;
            var s = State(ctx, side, MechanicId);
            if (s[0] < 3) s[0]++;
            s[1] = ctx.Tick + 8 * BattleConstants.TickRate;
        }

        public override void OnTick(BattleContext ctx, BattleSide side, int tick)
        {
            var s = State(ctx, side, MechanicId);
            if (tick > s[1]) s[0] = 0;
            if (s[0] <= 0) return;
            Fixed64 bonus = Percent(8 * s[0]);
            for (int i = 0; i < ctx.Units.Count; i++)
            {
                var u = ctx.Units[i];
                if (!u.Alive || u.Side != side) continue;
                if (u.Faction != "魏" && !ctx.IsGeneral(u, "曹操")) continue;
                if (bonus.Raw > u.MechanicAtkBonus.Raw) u.MechanicAtkBonus = bonus;
            }
        }
    }

    /// <summary>蜀汉·桃园：刘关张首次释放技能时全队 +15% 攻击与 +15% 减伤，持续 6 秒（冷却 20 秒）。</summary>
    public sealed class ShuHanTaoYuan : FactionMechanicBase
    {
        public override string MechanicId => "桃园";

        public override void OnSkillCast(BattleContext ctx, BattleSide side, UnitState caster)
        {
            if (caster.Side != side) return;
            bool isTaoYuanMember = ctx.IsGeneral(caster, "刘备") || ctx.IsGeneral(caster, "关羽") || ctx.IsGeneral(caster, "张飞");
            if (!isTaoYuanMember) return;
            var s = State(ctx, side, MechanicId);
            if (ctx.Tick < s[1]) return;
            s[0] = ctx.Tick + 6 * BattleConstants.TickRate;
            s[1] = ctx.Tick + 20 * BattleConstants.TickRate;
        }

        public override void OnTick(BattleContext ctx, BattleSide side, int tick)
        {
            var s = State(ctx, side, MechanicId);
            if (tick >= s[0]) return;
            Fixed64 bonus = Percent(15);
            for (int i = 0; i < ctx.Units.Count; i++)
            {
                var u = ctx.Units[i];
                if (!u.Alive || u.Side != side) continue;
                if (bonus.Raw > u.MechanicAtkBonus.Raw) u.MechanicAtkBonus = bonus;
                if (bonus.Raw > u.MechanicDrBonus.Raw) u.MechanicDrBonus = bonus;
            }
        }
    }

    /// <summary>东吴·火攻：火攻类技能伤害 +20%，对水战地形或藤甲目标再 ×1.5，可引爆藤甲。</summary>
    public sealed class DongWuHuoGong : FactionMechanicBase
    {
        public override string MechanicId => "火攻";

        public override void OnBeforeDamage(BattleContext ctx, BattleSide side, UnitState attacker, UnitState target,
            ref Fixed64 damageScale, ref Fixed64 effectiveDef, bool isSkill)
        {
            if (attacker.Side != side || !isSkill || !attacker.Alive) return;
            if (!ctx.Config.Skills.TryGetValue(attacker.GeneralId, out var skill)) return;
            bool fire = false;
            if (skill.Tags != null)
                for (int i = 0; i < skill.Tags.Length; i++) if (skill.Tags[i] == "fire") fire = true;
            if (!fire && (skill.ActiveName != null && skill.ActiveName.Contains("火"))) fire = true;
            if (!fire && (skill.ActiveEffect != null && skill.ActiveEffect.Contains("火攻"))) fire = true;
            if (!fire) return;

            var s = State(ctx, side, MechanicId);
            s[1]++;
            damageScale *= Percent(120);
            if (target.TroopId == "tengjia" || ctx.Terrain == "water")
                damageScale *= Percent(150);
            if (target.TroopId == "tengjia" && !target.TengjiaIgnited)
            {
                target.TengjiaIgnited = true;
                s[0]++;
            }
        }
    }

    /// <summary>晋·五胡：异族单位获得 8% 伤害吸血（需上阵 ≥2 名异族关联单位；关联武将名单待补表，当前以象兵为准）。</summary>
    public sealed class JinWuHu : FactionMechanicBase
    {
        public override string MechanicId => "五胡";

        public override void OnTick(BattleContext ctx, BattleSide side, int tick)
        {
            var s = State(ctx, side, MechanicId);
            int foreign = 0;
            for (int i = 0; i < ctx.Units.Count; i++)
            {
                var u = ctx.Units[i];
                if (u.Alive && u.Side == side && u.TroopId == "elephant") foreign++;
            }
            s[0] = foreign;
            if (foreign < 2) return;
            Fixed64 steal = Percent(8);
            for (int i = 0; i < ctx.Units.Count; i++)
            {
                var u = ctx.Units[i];
                if (u.Alive && u.Side == side && u.TroopId == "elephant")
                    u.MechanicLifesteal = steal;
            }
        }

        public override void OnAfterDamage(BattleContext ctx, BattleSide side, UnitState attacker, UnitState target, Fixed64 dealt, bool isSkill)
        {
            if (attacker.Side != side || attacker.MechanicLifesteal.Raw <= 0 || dealt.Raw <= 0) return;
            ctx.Heal(attacker, dealt * attacker.MechanicLifesteal);
        }
    }

    /// <summary>唐·天可汗：全兵种属性 +5%，每有 1 个不同势力武将额外 +1%（上限 +5%）。</summary>
    public sealed class TangTianKeHan : FactionMechanicBase
    {
        public override string MechanicId => "天可汗";

        public override void OnTick(BattleContext ctx, BattleSide side, int tick)
        {
            var s = State(ctx, side, MechanicId);
            int foreignFactions = 0;
            for (int i = 0; i < ctx.Units.Count; i++)
            {
                var u = ctx.Units[i];
                if (!u.Alive || u.Side != side || u.Faction == "唐") continue;
                bool seen = false;
                for (int j = 0; j < i; j++)
                {
                    var v = ctx.Units[j];
                    if (v.Alive && v.Side == side && v.Faction == u.Faction) { seen = true; break; }
                }
                if (!seen) foreignFactions++;
            }
            int pct = 5 + System.Math.Min(5, foreignFactions);
            s[0] = pct;
            Fixed64 bonus = Percent(pct);
            for (int i = 0; i < ctx.Units.Count; i++)
            {
                var u = ctx.Units[i];
                if (!u.Alive || u.Side != side) continue;
                if (bonus.Raw > u.MechanicAtkBonus.Raw) u.MechanicAtkBonus = bonus;
                if (bonus.Raw > u.MechanicDefBonus.Raw) u.MechanicDefBonus = bonus;
                if (bonus.Raw > u.MechanicHpFactorBonus.Raw) u.MechanicHpFactorBonus = bonus;
            }
        }
    }

    /// <summary>宋·坚壁：盾兵与火器兵减伤 +15%，弓兵与火器兵射程 +10%。</summary>
    public sealed class SongJianBi : FactionMechanicBase
    {
        public override string MechanicId => "坚壁";

        public override void OnTick(BattleContext ctx, BattleSide side, int tick)
        {
            var s = State(ctx, side, MechanicId);
            int count = 0;
            for (int i = 0; i < ctx.Units.Count; i++)
            {
                var u = ctx.Units[i];
                if (!u.Alive || u.Side != side) continue;
                if (u.TroopId == "shield" || u.TroopId == "firearm")
                {
                    Fixed64 dr = Percent(15);
                    if (dr.Raw > u.MechanicDrBonus.Raw) u.MechanicDrBonus = dr;
                    count++;
                }
                if (u.TroopId == "archer" || u.TroopId == "firearm")
                {
                    Fixed64 range = Percent(10);
                    if (range.Raw > u.MechanicRangeBonus.Raw) u.MechanicRangeBonus = range;
                }
            }
            s[0] = count;
        }
    }

    /// <summary>明·神机：火器兵攻击 +20%、装填 -0.5 秒，连射 3 次后第 4 次附带 30% 破甲。</summary>
    public sealed class MingShenJi : FactionMechanicBase
    {
        public override string MechanicId => "神机";

        public override void OnTick(BattleContext ctx, BattleSide side, int tick)
        {
            var s = State(ctx, side, MechanicId);
            s[1] = 50; // 装填时间 -0.5 秒（百分之一秒），供表现层/装填系统读取
            Fixed64 bonus = Percent(20);
            for (int i = 0; i < ctx.Units.Count; i++)
            {
                var u = ctx.Units[i];
                if (!u.Alive || u.Side != side || u.TroopId != "firearm") continue;
                if (bonus.Raw > u.MechanicAtkBonus.Raw) u.MechanicAtkBonus = bonus;
            }
        }

        public override void OnBeforeDamage(BattleContext ctx, BattleSide side, UnitState attacker, UnitState target,
            ref Fixed64 damageScale, ref Fixed64 effectiveDef, bool isSkill)
        {
            if (attacker.Side != side || isSkill || attacker.TroopId != "firearm") return;
            attacker.ShotCount++;
            if (attacker.ShotCount >= 4)
            {
                effectiveDef = effectiveDef * Percent(70);
                attacker.ShotCount = 0;
                State(ctx, side, MechanicId)[0]++;
            }
        }
    }

    /// <summary>按 factions.json 的 mechanic.id 创建效果器；12 个机制全量覆盖。</summary>
    public static class FactionMechanicRegistry
    {
        public static IFactionMechanic Create(string mechanicId)
        {
            switch (mechanicId)
            {
                case "破釜": return new ChuPoFu();
                case "连坐": return new QinLianZuo();
                case "胡服骑射": return new ZhaoHuFuQiShe();
                case "善将将": return new XiHanShanJiangJiang();
                case "云台": return new DongHanYunTai();
                case "挟天子": return new WeiXieTianZi();
                case "桃园": return new ShuHanTaoYuan();
                case "火攻": return new DongWuHuoGong();
                case "五胡": return new JinWuHu();
                case "天可汗": return new TangTianKeHan();
                case "坚壁": return new SongJianBi();
                case "神机": return new MingShenJi();
                default: return null;
            }
        }

        public static bool IsKnown(string mechanicId) => Create(mechanicId) != null;
    }
}

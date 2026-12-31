using System.Collections.Generic;
using BattleCore.Combat;
using BattleCore.Config;
using BattleCore.Math;
using BattleCore.Mechanics;
using BattleCore.Replay;
using Xunit;

namespace BattleCore.Tests
{
    internal static class MechanicTestHarness
    {
        public static BattleConfig Config()
        {
            var cfg = TestConfigFactory.Create();
            cfg.Factions["秦"] = new FactionConfig { Faction = "秦", MechanicId = "连坐" };
            cfg.Factions["赵"] = new FactionConfig { Faction = "赵", MechanicId = "胡服骑射" };
            cfg.Factions["西汉"] = new FactionConfig { Faction = "西汉", MechanicId = "善将将" };
            cfg.Factions["东汉"] = new FactionConfig { Faction = "东汉", MechanicId = "云台" };
            cfg.Factions["魏"] = new FactionConfig { Faction = "魏", MechanicId = "挟天子" };
            cfg.Factions["蜀汉"] = new FactionConfig { Faction = "蜀汉", MechanicId = "桃园" };
            cfg.Factions["东吴"] = new FactionConfig { Faction = "东吴", MechanicId = "火攻" };
            cfg.Factions["晋"] = new FactionConfig { Faction = "晋", MechanicId = "五胡" };
            cfg.Factions["唐"] = new FactionConfig { Faction = "唐", MechanicId = "天可汗" };
            cfg.Factions["宋"] = new FactionConfig { Faction = "宋", MechanicId = "坚壁" };
            cfg.Factions["明"] = new FactionConfig { Faction = "明", MechanicId = "神机" };
            return cfg;
        }

        public static void AddGeneral(BattleConfig cfg, int id, string faction, string cls, string name, string tag = null)
        {
            cfg.Attrs[id] = new GeneralAttrConfig
            {
                GeneralId = id, Name = name, Faction = faction, Class = cls,
                PrimaryAttr = cls == "武力" ? "str" : (cls == "智力" ? "int" : "com"),
                BaseStr = 60, BaseInt = 60, BaseCom = 60,
                GrowthStr = 3, GrowthInt = 1.5f, GrowthCom = 1.5f
            };
            cfg.Skills[id] = new GeneralSkillConfig
            {
                GeneralId = id, Name = name, Faction = faction, Class = cls,
                ActiveName = tag == "fire" ? "火攻计" : "突击",
                ActiveEffect = tag == "fire" ? "造成火攻伤害" : "造成伤害",
                ActiveCoeff = 2.0f, ActiveCd = 12, ActiveEnergy = 100,
                Tags = tag == null ? new string[0] : new[] { tag }
            };
        }

        public static UnitState Unit(int entityId, int generalId, string faction, string troop,
            BattleSide side = BattleSide.SideA, int row = 0, int col = 0)
        {
            return new UnitState
            {
                EntityId = entityId, GeneralId = generalId, Faction = faction,
                Class = "武力", TroopId = troop, Side = side, Row = row, Col = col,
                BaseMaxHp = Fixed64.FromInt(5000), MaxHp = Fixed64.FromInt(5000),
                Hp = Fixed64.FromInt(5000), BaseAtk = Fixed64.FromInt(1000), Atk = Fixed64.FromInt(1000),
                BaseDef = Fixed64.FromInt(300), Def = Fixed64.FromInt(300),
                BaseSkillPower = Fixed64.OneValue, SkillPower = Fixed64.OneValue,
                AttackSpeed = Fixed64.OneValue, Energy = Fixed64.Zero
            };
        }

        public static BattleContext Context(BattleConfig cfg, params UnitState[] units)
            => new BattleContext(cfg, new List<UnitState>(units), new Xorshift128(1u));

        /// <summary>模拟宿主的「每 tick 清零机制修正」契约。</summary>
        public static void Reset(params UnitState[] units)
        {
            foreach (var u in units)
            {
                u.MechanicAtkBonus = Fixed64.Zero;
                u.MechanicDefBonus = Fixed64.Zero;
                u.MechanicHpFactorBonus = Fixed64.Zero;
                u.MechanicSkillPowerBonus = Fixed64.Zero;
                u.MechanicDrBonus = Fixed64.Zero;
                u.MechanicSpeedBonus = Fixed64.Zero;
                u.MechanicRangeBonus = Fixed64.Zero;
                u.MechanicLifesteal = Fixed64.Zero;
            }
        }
    }

    public class FactionMechanicTests
    {
        private static readonly string[] AllMechanics =
        {
            "破釜", "连坐", "胡服骑射", "善将将", "云台", "挟天子",
            "桃园", "火攻", "五胡", "天可汗", "坚壁", "神机"
        };

        [Fact]
        public void Registry_CoversAll12Mechanics()
        {
            foreach (var id in AllMechanics)
                Assert.True(FactionMechanicRegistry.IsKnown(id), "Missing mechanic: " + id);
        }

        [Fact]
        public void ChuPoFu_BonusAtLowHp_CappedAt30Percent()
        {
            var cfg = MechanicTestHarness.Config();
            var u = MechanicTestHarness.Unit(1, 1001, "楚", "cavalry");
            u.Hp = Fixed64.FromInt(2000); // 40% → 1 档 = +6%
            var ctx = MechanicTestHarness.Context(cfg, u);
            new ChuPoFu().OnTick(ctx, BattleSide.SideA, 1);
            Assert.Equal(Fixed64.FromInt(6) / Fixed64.FromInt(100), u.MechanicAtkBonus);
            Assert.Equal(Fixed64.FromInt(15) / Fixed64.FromInt(100), u.MechanicSpeedBonus);

            MechanicTestHarness.Reset(u);
            u.Hp = Fixed64.Zero;
            new ChuPoFu().OnTick(ctx, BattleSide.SideA, 2);
            Assert.Equal(Fixed64.FromInt(30) / Fixed64.FromInt(100), u.MechanicAtkBonus);
        }

        [Fact]
        public void QinLianZuo_12PercentThenHalvedAfterOneDeath()
        {
            var cfg = MechanicTestHarness.Config();
            var a = MechanicTestHarness.Unit(1, 2001, "秦", "spearman");
            var b = MechanicTestHarness.Unit(2, 2002, "秦", "spearman");
            var c = MechanicTestHarness.Unit(3, 2003, "秦", "spearman");
            var ctx = MechanicTestHarness.Context(cfg, a, b, c);
            var m = new QinLianZuo();
            MechanicTestHarness.Reset(a, b, c);
            m.OnTick(ctx, BattleSide.SideA, 1);
            Assert.Equal(Fixed64.FromInt(12) / Fixed64.FromInt(100), a.MechanicDrBonus);

            b.Alive = false;
            m.OnKill(ctx, BattleSide.SideA, a, b);
            MechanicTestHarness.Reset(a, b, c);
            m.OnTick(ctx, BattleSide.SideA, 2);
            Assert.Equal(Fixed64.FromInt(6) / Fixed64.FromInt(100), a.MechanicDrBonus);

            c.Alive = false;
            m.OnKill(ctx, BattleSide.SideA, a, c);
            MechanicTestHarness.Reset(a, b, c);
            m.OnTick(ctx, BattleSide.SideA, 3);
            Assert.Equal(Fixed64.Zero, a.MechanicDrBonus);
        }

        [Fact]
        public void ZhaoHuFuQiShe_CavalrySpeedRangeAndSplash()
        {
            var cfg = MechanicTestHarness.Config();
            var cav = MechanicTestHarness.Unit(1, 3001, "赵", "cavalry");
            var primary = MechanicTestHarness.Unit(11, 3002, "楚", "archer", BattleSide.SideB, 0, 0);
            var neighbor = MechanicTestHarness.Unit(12, 3003, "楚", "archer", BattleSide.SideB, 0, 1);
            var ctx = MechanicTestHarness.Context(cfg, cav, primary, neighbor);
            var m = new ZhaoHuFuQiShe();
            m.OnTick(ctx, BattleSide.SideA, 1);
            Assert.Equal(Fixed64.FromInt(12) / Fixed64.FromInt(100), cav.MechanicSpeedBonus);
            Assert.Equal(Fixed64.FromInt(10) / Fixed64.FromInt(100), cav.MechanicRangeBonus);
            Fixed64 dealt = Fixed64.FromInt(100);
            m.OnAfterDamage(ctx, BattleSide.SideA, cav, primary, dealt, false);
            Assert.True(neighbor.Hp.Raw < neighbor.MaxHp.Raw);
        }

        [Fact]
        public void XiHanShanJiangJiang_RequiresLiuBangAndScalesWithForeign()
        {
            var cfg = MechanicTestHarness.Config();
            MechanicTestHarness.AddGeneral(cfg, 4001, "西汉", "武力", "刘邦");
            MechanicTestHarness.AddGeneral(cfg, 4002, "西汉", "武力", "韩信");
            var liuBang = MechanicTestHarness.Unit(1, 4001, "西汉", "cavalry");
            var hanXin = MechanicTestHarness.Unit(2, 4002, "西汉", "spearman");
            var foreign = MechanicTestHarness.Unit(11, 1004, "赵", "archer", BattleSide.SideB);
            var ctx = MechanicTestHarness.Context(cfg, liuBang, hanXin, foreign);
            var m = new XiHanShanJiangJiang();
            m.OnTick(ctx, BattleSide.SideA, 1);
            Assert.Equal(Fixed64.FromInt(8) / Fixed64.FromInt(100), hanXin.MechanicAtkBonus);
            Assert.Equal(Fixed64.Zero, liuBang.MechanicAtkBonus);

            foreign.Side = BattleSide.SideA; // 同队异势力 +2%，上限 +6%
            m.OnTick(ctx, BattleSide.SideA, 2);
            Assert.Equal(Fixed64.FromInt(10) / Fixed64.FromInt(100), hanXin.MechanicAtkBonus);
        }

        [Fact]
        public void DongHanYunTai_RegenPerSecondAndReductionAtFive()
        {
            var cfg = MechanicTestHarness.Config();
            var us = new List<UnitState>();
            for (int i = 1; i <= 5; i++) us.Add(MechanicTestHarness.Unit(i, 5000 + i, "东汉", "spearman"));
            us[0].Hp = Fixed64.FromInt(4000);
            var ctx = new BattleContext(cfg, us, new Xorshift128(1u));
            var m = new DongHanYunTai();
            m.OnTick(ctx, BattleSide.SideA, 30);
            Assert.True(us[0].Hp.Raw > Fixed64.FromInt(4000).Raw);
            Assert.Equal(Fixed64.FromInt(10) / Fixed64.FromInt(100), us[0].MechanicDrBonus);
        }

        [Fact]
        public void WeiXieTianZi_StacksOnKillAndExpiresAfter8Seconds()
        {
            var cfg = MechanicTestHarness.Config();
            MechanicTestHarness.AddGeneral(cfg, 6001, "魏", "武力", "曹操");
            var caoCao = MechanicTestHarness.Unit(1, 6001, "魏", "cavalry");
            var wei = MechanicTestHarness.Unit(2, 6002, "魏", "spearman");
            var victim = MechanicTestHarness.Unit(11, 6003, "楚", "archer", BattleSide.SideB);
            var ctx = MechanicTestHarness.Context(cfg, caoCao, wei, victim);
            var m = new WeiXieTianZi();
            m.OnKill(ctx, BattleSide.SideA, caoCao, victim);
            m.OnTick(ctx, BattleSide.SideA, 1);
            Assert.Equal(Fixed64.FromInt(8) / Fixed64.FromInt(100), wei.MechanicAtkBonus);

            MechanicTestHarness.Reset(caoCao, wei);
            m.OnTick(ctx, BattleSide.SideA, 8 * BattleConstants.TickRate + 1);
            Assert.Equal(Fixed64.Zero, wei.MechanicAtkBonus);
        }

        [Fact]
        public void ShuHanTaoYuan_BuffOnSkillCastWith20sCooldown()
        {
            var cfg = MechanicTestHarness.Config();
            MechanicTestHarness.AddGeneral(cfg, 7001, "蜀汉", "武力", "刘备");
            var liuBei = MechanicTestHarness.Unit(1, 7001, "蜀汉", "spearman");
            var ally = MechanicTestHarness.Unit(2, 7002, "蜀汉", "archer");
            var ctx = MechanicTestHarness.Context(cfg, liuBei, ally);
            var m = new ShuHanTaoYuan();
            m.OnSkillCast(ctx, BattleSide.SideA, liuBei);
            m.OnTick(ctx, BattleSide.SideA, 1);
            Assert.Equal(Fixed64.FromInt(15) / Fixed64.FromInt(100), ally.MechanicAtkBonus);
            Assert.Equal(Fixed64.FromInt(15) / Fixed64.FromInt(100), ally.MechanicDrBonus);

            MechanicTestHarness.Reset(liuBei, ally);
            m.OnTick(ctx, BattleSide.SideA, 6 * BattleConstants.TickRate + 1);
            Assert.Equal(Fixed64.Zero, ally.MechanicAtkBonus);
        }

        [Fact]
        public void DongWuHuoGong_IgnitesTengjiaAndAppliesFireMultiplier()
        {
            var cfg = MechanicTestHarness.Config();
            MechanicTestHarness.AddGeneral(cfg, 8001, "东吴", "智力", "周瑜", "fire");
            var zhouYu = MechanicTestHarness.Unit(1, 8001, "东吴", "archer");
            var tengjia = MechanicTestHarness.Unit(11, 8002, "魏", "tengjia", BattleSide.SideB);
            var ctx = MechanicTestHarness.Context(cfg, zhouYu, tengjia);
            Fixed64 scale = Fixed64.OneValue, def = tengjia.Def;
            new DongWuHuoGong().OnBeforeDamage(ctx, BattleSide.SideA, zhouYu, tengjia, ref scale, ref def, true);
            Assert.Equal(Fixed64.FromInt(180) / Fixed64.FromInt(100), scale); // ×1.2 ×1.5
            Assert.True(tengjia.TengjiaIgnited);
        }

        [Fact]
        public void JinWuHu_TwoElephantsGain8PercentLifesteal()
        {
            var cfg = MechanicTestHarness.Config();
            var e1 = MechanicTestHarness.Unit(1, 9001, "晋", "elephant");
            var e2 = MechanicTestHarness.Unit(2, 9002, "晋", "elephant");
            var enemy = MechanicTestHarness.Unit(11, 9003, "魏", "spearman", BattleSide.SideB);
            var ctx = MechanicTestHarness.Context(cfg, e1, e2, enemy);
            var m = new JinWuHu();
            m.OnTick(ctx, BattleSide.SideA, 1);
            Assert.Equal(Fixed64.FromInt(8) / Fixed64.FromInt(100), e1.MechanicLifesteal);
            e1.Hp = Fixed64.FromInt(4000);
            m.OnAfterDamage(ctx, BattleSide.SideA, e1, enemy, Fixed64.FromInt(1000), false);
            Assert.True(System.Math.Abs(e1.Hp.ToFloat() - 4080f) < 0.05f); // Q16.16 精度容差
        }

        [Fact]
        public void TangTianKeHan_BonusScalesWithDistinctForeignFactions()
        {
            var cfg = MechanicTestHarness.Config();
            var tang = MechanicTestHarness.Unit(1, 10001, "唐", "cavalry");
            var f1 = MechanicTestHarness.Unit(2, 10002, "秦", "spearman");
            var f2 = MechanicTestHarness.Unit(3, 10003, "赵", "archer");
            var ctx = MechanicTestHarness.Context(cfg, tang, f1, f2);
            new TangTianKeHan().OnTick(ctx, BattleSide.SideA, 1);
            Assert.Equal(Fixed64.FromInt(7) / Fixed64.FromInt(100), tang.MechanicAtkBonus);
        }

        [Fact]
        public void SongJianBi_And_MingShenJi_ApplyTroopBonuses()
        {
            var cfg = MechanicTestHarness.Config();
            var shield = MechanicTestHarness.Unit(1, 11001, "宋", "shield");
            var archer = MechanicTestHarness.Unit(2, 11002, "宋", "archer");
            var firearm = MechanicTestHarness.Unit(11, 11003, "明", "firearm", BattleSide.SideB);
            var target = MechanicTestHarness.Unit(21, 11004, "楚", "spearman", BattleSide.SideA);
            var ctx = MechanicTestHarness.Context(cfg, shield, archer, firearm, target);
            new SongJianBi().OnTick(ctx, BattleSide.SideA, 1);
            Assert.Equal(Fixed64.FromInt(15) / Fixed64.FromInt(100), shield.MechanicDrBonus);
            Assert.Equal(Fixed64.FromInt(10) / Fixed64.FromInt(100), archer.MechanicRangeBonus);

            var ming = new MingShenJi();
            ming.OnTick(ctx, BattleSide.SideB, 1);
            Assert.Equal(Fixed64.FromInt(20) / Fixed64.FromInt(100), firearm.MechanicAtkBonus);
            Fixed64 scale = Fixed64.OneValue, def = target.Def;
            for (int i = 0; i < 4; i++)
                ming.OnBeforeDamage(ctx, BattleSide.SideB, firearm, target, ref scale, ref def, false);
            Assert.Equal(0, firearm.ShotCount);
            Assert.True(def.Raw < target.BaseDef.Raw); // 第 4 次 30% 破甲
        }

        [Fact]
        public void Determinism_All12FactionsMixed_100Runs()
        {
            var cfg = MechanicTestHarness.Config();
            var setups = new List<UnitSetup>();
            string[] factions = { "楚", "秦", "赵", "西汉", "东汉", "魏", "蜀汉", "东吴", "晋", "唐", "宋", "明" };
            string[] troops = { "cavalry", "archer", "spearman", "shield" };
            for (int i = 0; i < 12; i++)
            {
                int id = 12001 + i;
                string fac = factions[i];
                MechanicTestHarness.AddGeneral(cfg, id, fac, "武力", fac + "将");
                setups.Add(new UnitSetup
                {
                    EntityId = 1 + i, GeneralId = id,
                    Side = i < 6 ? BattleSide.SideA : BattleSide.SideB,
                    Row = i % 3, Col = (i / 3) % 3,
                    TroopId = troops[i % 4], Level = 80
                });
            }
            for (int m = 0; m < 100; m++)
            {
                uint seed = (uint)(70000 + m);
                var r1 = new BattleSimulator(cfg, seed, "test-v1", setups).RunToEnd();
                var r2 = new BattleSimulator(cfg, seed, "test-v1", setups).RunToEnd();
                Assert.Equal(r1.HashHex, r2.HashHex);
                Assert.Equal(r1.Winner, r2.Winner);
            }
        }
    }
}

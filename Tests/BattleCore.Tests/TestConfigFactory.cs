using System.Collections.Generic;
using BattleCore.Config;

namespace BattleCore.Tests
{
    internal static class TestConfigFactory
    {
        public static BattleConfig Create()
        {
            var cfg = new BattleConfig { ConfigVer = "test-v1" };
            cfg.Troops = new TroopConfig
            {
                Order = new[] { "cavalry", "archer", "spearman", "shield" },
                CounterMatrix = new[]
                {
                    new[] { 1.00f, 1.25f, 0.85f, 0.85f },
                    new[] { 0.85f, 1.00f, 1.25f, 0.70f },
                    new[] { 1.25f, 1.00f, 1.00f, 1.15f },
                    new[] { 1.00f, 1.15f, 0.85f, 1.00f }
                },
                Basic = new List<BasicTroopConfig>
                {
                    new BasicTroopConfig { TroopId = "cavalry", Name = "骑兵", HpMod = 1.05f, AtkMod = 1.10f, DefMod = 0.95f, Range = 1, MoveMod = 1.15f, AtkSpdMod = 1.00f },
                    new BasicTroopConfig { TroopId = "archer", Name = "弓兵", HpMod = 0.85f, AtkMod = 1.00f, DefMod = 0.85f, Range = 3, MoveMod = 0.95f, AtkSpdMod = 1.05f },
                    new BasicTroopConfig { TroopId = "spearman", Name = "枪兵", HpMod = 1.00f, AtkMod = 0.95f, DefMod = 1.05f, Range = 1, MoveMod = 0.95f, AtkSpdMod = 0.95f },
                    new BasicTroopConfig { TroopId = "shield", Name = "盾兵", HpMod = 1.25f, AtkMod = 0.80f, DefMod = 1.25f, Range = 1, MoveMod = 0.85f, AtkSpdMod = 0.90f, BaseDamageReduction = 0.10f }
                }
            };
            // 示例三将：1001 项羽（武力）、1002 范增（智力）、1003 项梁（统帅）形态的最小集
            for (int id = 1001; id <= 1006; id++)
            {
                string cls = id % 3 == 1 ? "武力" : (id % 3 == 2 ? "智力" : "统帅");
                cfg.Attrs[id] = new GeneralAttrConfig
                {
                    GeneralId = id, Name = "T" + id, Faction = "楚", Class = cls,
                    PrimaryAttr = cls == "武力" ? "str" : (cls == "智力" ? "int" : "com"),
                    BaseStr = 60, BaseInt = 60, BaseCom = 60,
                    GrowthStr = cls == "武力" ? 3.0f : (cls == "统帅" ? 1.5f : 1.0f),
                    GrowthInt = cls == "智力" ? 3.0f : 1.5f,
                    GrowthCom = cls == "统帅" ? 3.0f : 1.5f
                };
                cfg.Skills[id] = new GeneralSkillConfig
                {
                    GeneralId = id, Name = "T" + id, Faction = "楚", Class = cls,
                    ActiveSkillId = "SK_" + id + "_A", ActiveName = "技" + id,
                    ActiveType = "burst_single", ActiveCoeff = 2.0f,
                    ActiveCd = 12, ActiveEnergy = 100
                };
            }
            cfg.Factions["楚"] = new FactionConfig { Faction = "楚", Era = "秦末", Lord = "项羽", LordClass = "武力", MechanicId = "破釜" };
            return cfg;
        }

        public static List<Combat.UnitSetup> MakeTeams()
        {
            var list = new List<Combat.UnitSetup>();
            string[] troops = { "cavalry", "archer", "spearman", "shield" };
            for (int i = 0; i < 3; i++)
            {
                list.Add(new Combat.UnitSetup { EntityId = 1 + i, GeneralId = 1001 + i, Side = Combat.BattleSide.SideA, Row = i, Col = i, TroopId = troops[i], Level = 80 });
                list.Add(new Combat.UnitSetup { EntityId = 11 + i, GeneralId = 1004 + i, Side = Combat.BattleSide.SideB, Row = i, Col = i, TroopId = troops[(i + 1) % 4], Level = 80 });
            }
            return list;
        }
    }
}

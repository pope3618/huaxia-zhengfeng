using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using BattleCore.Combat;
using BattleCore.Config;
using BattleCore.Math;
using BattleCore.Replay;

namespace Simulator
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            int matches = 1000;
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "--matches") int.TryParse(args[i + 1], out matches);

            string root = FindRepoRoot();
            string tables = Path.Combine(root, "Config", "Tables");
            BattleConfig cfg = LoadConfig(tables);
            Console.WriteLine($"[BattleCore] config loaded: generals={cfg.Attrs.Count}, troops={cfg.Troops.Basic.Count}, factions={cfg.Factions.Count}");

            int winsA = 0, parity = 0;
            long totalTicks = 0;
            var rng = new Xorshift128(0xC0FFEEu);
            var ids = new List<int>(cfg.Attrs.Keys);
            ids.Sort();

            for (int m = 0; m < matches; m++)
            {
                uint seed = (uint)(100000 + m);
                var setups = BuildTeams(ids, cfg.Troops.Order, rng);
                var r1 = new BattleSimulator(cfg, seed, cfg.ConfigVer, setups).RunToEnd();
                var r2 = new BattleSimulator(cfg, seed, cfg.ConfigVer, setups).RunToEnd();
                if (r1.HashHex == r2.HashHex && r1.Winner == r2.Winner && r1.TotalTicks == r2.TotalTicks)
                    parity++;
                if (r1.Winner == 0) winsA++;
                totalTicks += r1.TotalTicks;
            }

            double parityRate = 100.0 * parity / matches;
            double winRateA = 100.0 * winsA / matches;
            double avgSeconds = (totalTicks / (double)matches) / BattleConstants.TickRate;
            Console.WriteLine($"[BattleCore] matches={matches} parity={parityRate:F2}% sideA_win={winRateA:F2}% avg_duration={avgSeconds:F1}s");
            Console.WriteLine($"[BattleCore] determinism gate: {(parity == matches ? "PASS" : "FAIL")}");
            return parity == matches ? 0 : 1;
        }

        private static List<UnitSetup> BuildTeams(List<int> ids, string[] troops, Xorshift128 rng)
        {
            var setups = new List<UnitSetup>();
            for (int side = 0; side < 2; side++)
            {
                for (int slot = 0; slot < 3; slot++)
                {
                    setups.Add(new UnitSetup
                    {
                        EntityId = side * 10 + slot + 1,
                        GeneralId = ids[rng.Range(0, ids.Count)],
                        Side = side == 0 ? BattleSide.SideA : BattleSide.SideB,
                        Row = slot,
                        Col = slot,
                        TroopId = troops[rng.Range(0, troops.Length)],
                        Level = 80
                    });
                }
            }
            return setups;
        }

        private static string FindRepoRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "Config", "Tables", "troops.json"))) return dir.FullName;
                dir = dir.Parent;
            }
            throw new FileNotFoundException("Cannot locate Config/Tables/troops.json from " + AppContext.BaseDirectory);
        }

        private static BattleConfig LoadConfig(string tables)
        {
            var cfg = new BattleConfig { ConfigVer = "v1.0" };

            using (var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(tables, "generals_skills_108.json"))))
            {
                foreach (var g in doc.RootElement.GetProperty("generals").EnumerateArray())
                {
                    int id = g.GetProperty("general_id").GetInt32();
                    var tags = new List<string>();
                    if (g.TryGetProperty("tags", out var t))
                        foreach (var tag in t.EnumerateArray()) tags.Add(tag.GetString());
                    cfg.Skills[id] = new GeneralSkillConfig
                    {
                        GeneralId = id,
                        Name = g.GetProperty("name").GetString(),
                        Faction = g.GetProperty("faction").GetString(),
                        Class = g.GetProperty("class").GetString(),
                        IsLord = g.GetProperty("is_lord").GetBoolean(),
                        IsRomance = g.GetProperty("is_romance").GetBoolean(),
                        ActiveSkillId = g.GetProperty("active_skill_id").GetString(),
                        ActiveName = g.GetProperty("active_name").GetString(),
                        ActiveType = g.GetProperty("active_type").GetString(),
                        ActiveCoeff = (float)g.GetProperty("active_coeff").GetDouble(),
                        ActiveCd = g.GetProperty("active_cd").GetInt32(),
                        ActiveEnergy = g.GetProperty("active_energy").GetInt32(),
                        ActiveEffect = g.GetProperty("active_effect").GetString(),
                        PassiveSkillId = g.GetProperty("passive_skill_id").GetString(),
                        PassiveName = g.GetProperty("passive_name").GetString(),
                        PassiveEffect = g.GetProperty("passive_effect").GetString(),
                        Tags = tags.ToArray()
                    };
                }
            }

            using (var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(tables, "generals_attrs_108.json"))))
            {
                foreach (var g in doc.RootElement.GetProperty("generals").EnumerateArray())
                {
                    int id = g.GetProperty("general_id").GetInt32();
                    var b = g.GetProperty("base_attrs");
                    var gr = g.GetProperty("growth_per_level");
                    cfg.Attrs[id] = new GeneralAttrConfig
                    {
                        GeneralId = id,
                        Name = g.GetProperty("name").GetString(),
                        Faction = g.GetProperty("faction").GetString(),
                        Class = g.GetProperty("class").GetString(),
                        PrimaryAttr = g.GetProperty("primary_attr").GetString(),
                        IsLord = g.GetProperty("is_lord").GetBoolean(),
                        IsRomance = g.GetProperty("is_romance").GetBoolean(),
                        BaseStr = b.GetProperty("str").GetInt32(),
                        BaseInt = b.GetProperty("int").GetInt32(),
                        BaseCom = b.GetProperty("com").GetInt32(),
                        GrowthStr = (float)gr.GetProperty("str").GetDouble(),
                        GrowthInt = (float)gr.GetProperty("int").GetDouble(),
                        GrowthCom = (float)gr.GetProperty("com").GetDouble()
                    };
                }
            }

            using (var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(tables, "troops.json"))))
            {
                var root = doc.RootElement;
                var order = new List<string>();
                foreach (var o in root.GetProperty("order").EnumerateArray()) order.Add(o.GetString());
                var matrix = new List<float[]>();
                foreach (var row in root.GetProperty("counter_matrix").EnumerateArray())
                {
                    var r = new List<float>();
                    foreach (var v in row.EnumerateArray()) r.Add((float)v.GetDouble());
                    matrix.Add(r.ToArray());
                }
                cfg.Troops = new TroopConfig { Order = order.ToArray(), CounterMatrix = matrix.ToArray() };
                foreach (var b in root.GetProperty("basic").EnumerateArray())
                {
                    var mods = b.GetProperty("mods");
                    cfg.Troops.Basic.Add(new BasicTroopConfig
                    {
                        TroopId = b.GetProperty("troop_id").GetString(),
                        Name = b.GetProperty("name").GetString(),
                        HpMod = (float)mods.GetProperty("hp").GetDouble(),
                        AtkMod = (float)mods.GetProperty("atk").GetDouble(),
                        DefMod = (float)mods.GetProperty("def").GetDouble(),
                        Range = mods.GetProperty("range").GetInt32(),
                        MoveMod = (float)mods.GetProperty("move").GetDouble(),
                        AtkSpdMod = (float)mods.GetProperty("atk_spd").GetDouble(),
                        BaseDamageReduction = b.TryGetProperty("base_damage_reduction", out var dr) ? (float)dr.GetDouble() : 0f
                    });
                }
            }

            using (var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(tables, "factions.json"))))
            {
                foreach (var f in doc.RootElement.GetProperty("factions").EnumerateArray())
                {
                    string name = f.GetProperty("faction").GetString();
                    var mech = f.GetProperty("mechanic");
                    cfg.Factions[name] = new FactionConfig
                    {
                        Faction = name,
                        Era = f.GetProperty("era").GetString(),
                        Lord = f.GetProperty("lord").GetString(),
                        LordClass = f.GetProperty("lord_class").GetString(),
                        MechanicId = mech.GetProperty("id").GetString(),
                        MechanicDescription = mech.GetProperty("description").GetString()
                    };
                }
            }
            return cfg;
        }
    }
}

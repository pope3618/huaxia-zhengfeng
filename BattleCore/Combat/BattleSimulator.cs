using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using BattleCore.Config;
using BattleCore.Math;
using BattleCore.Replay;

namespace BattleCore.Combat
{
    /// <summary>
    /// 确定性 30Hz 战斗核心：Q16.16 定点数 + Xorshift128 + 稳定实体序结算。
    /// 禁止使用 DateTime、浮点战斗运算及依赖哈希表遍历顺序的逻辑。
    /// </summary>
    public sealed class BattleSimulator
    {
        private readonly BattleConfig _config;
        private readonly Xorshift128 _rng;
        private readonly BattleReplay _replay;
        private readonly IncrementalHash _hash;
        private readonly List<UnitState> _units = new List<UnitState>();
        private readonly List<BattleInput> _pendingInputs = new List<BattleInput>();
        private int _tick;
        private bool _finished;

        public int CurrentTick => _tick;
        public bool Finished => _finished;
        public IReadOnlyList<UnitState> Units => _units;
        public BattleReplay Replay => _replay;

        public BattleSimulator(BattleConfig config, uint seed, string configVer, IReadOnlyList<UnitSetup> setups)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            if (config.Troops == null || config.Troops.CounterMatrix == null || config.Troops.Basic == null)
                throw new ArgumentException("Troop config is incomplete.", nameof(config));

            _rng = new Xorshift128(seed);
            _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            _replay = new BattleReplay
            {
                Seed = seed,
                ConfigVer = configVer,
                TickRate = BattleConstants.TickRate
            };

            foreach (var setup in setups)
            {
                _units.Add(CreateUnit(setup));
            }
            _units.Sort((a, b) => a.EntityId.CompareTo(b.EntityId));
            WriteStateToHash();
        }

        public void ApplyInput(BattleInput input)
        {
            _pendingInputs.Add(input);
        }

        /// <summary>推进一个固定步长（1/30 秒）。</summary>
        public void Step()
        {
            if (_finished) return;
            int tick = _tick;

            // 1. 处理本 tick 输入，按 (Tick, EntityId) 稳定排序
            var inputs = new List<BattleInput>();
            for (int i = 0; i < _pendingInputs.Count; i++)
                if (_pendingInputs[i].Tick == tick) inputs.Add(_pendingInputs[i]);
            _pendingInputs.RemoveAll(x => x.Tick <= tick);
            inputs.Sort((a, b) =>
            {
                int c = a.Tick.CompareTo(b.Tick);
                return c != 0 ? c : a.EntityId.CompareTo(b.EntityId);
            });

            for (int i = 0; i < inputs.Count; i++)
            {
                if (TryExecuteSkill(inputs[i]))
                    _replay.Inputs.Add(inputs[i]);
                else
                    _replay.RejectedInputs.Add(inputs[i].ToCanonicalString());
            }

            // 2. 稳定实体序行动
            for (int i = 0; i < _units.Count; i++)
            {
                var u = _units[i];
                if (!u.Alive) continue;
                TickBuffs(u);
                if (u.AttackCooldownTicks > 0) u.AttackCooldownTicks--;
                if (u.CooldownTicks > 0) u.CooldownTicks--;
                if (u.AttackCooldownTicks == 0)
                {
                    var target = PickTarget(u);
                    if (target != null)
                    {
                        PerformAutoAttack(u, target);
                        u.AttackCooldownTicks = AttackIntervalTicks(u.AttackSpeed);
                    }
                }
            }

            _tick++;
            WriteStateToHash();

            // 3. 胜负判定
            bool aAlive = false, bAlive = false;
            for (int i = 0; i < _units.Count; i++)
            {
                if (!_units[i].Alive) continue;
                if (_units[i].Side == BattleSide.SideA) aAlive = true;
                else bAlive = true;
            }
            if (!aAlive || !bAlive || _tick >= BattleConstants.MaxBattleSeconds * BattleConstants.TickRate)
                Finish();
        }

        public BattleReplay RunToEnd()
        {
            int maxTicks = BattleConstants.MaxBattleSeconds * BattleConstants.TickRate + 1;
            while (!_finished && _tick < maxTicks) Step();
            if (!_finished) Finish();
            return _replay;
        }

        private void Finish()
        {
            _finished = true;
            Fixed64 hpA = Fixed64.Zero, hpB = Fixed64.Zero;
            for (int i = 0; i < _units.Count; i++)
            {
                if (!_units[i].Alive) continue;
                if (_units[i].Side == BattleSide.SideA) hpA += _units[i].Hp;
                else hpB += _units[i].Hp;
            }
            // 完全相等时判 SideA 胜，保证确定性
            _replay.Winner = (byte)(hpB.Raw > hpA.Raw ? BattleSide.SideB : BattleSide.SideA);
            _replay.TotalTicks = _tick;
            _replay.HashHex = ToHex(_hash.GetHashAndReset());
        }

        private UnitState CreateUnit(UnitSetup setup)
        {
            if (!_config.Attrs.TryGetValue(setup.GeneralId, out var a))
                throw new KeyNotFoundException("Missing general attr config: " + setup.GeneralId);
            if (!_config.Skills.TryGetValue(setup.GeneralId, out var s))
                throw new KeyNotFoundException("Missing general skill config: " + setup.GeneralId);

            int level = setup.Level < 1 ? 1 : (setup.Level > 80 ? 80 : setup.Level);
            float str = a.BaseStr + a.GrowthStr * (level - 1);
            float intel = a.BaseInt + a.GrowthInt * (level - 1);
            float com = a.BaseCom + a.GrowthCom * (level - 1);

            // 策划案 §3.3 派生属性公式
            float hp = 800f + com * 18f + level * 40f;
            float atk = 60f + str * 3.2f + level * 6f;
            float def = 20f + com * 1.2f + level * 3f;
            float skillPower = 1f + intel * 0.0035f;
            float critRate = System.Math.Min(0.45f, 0.05f + str * 0.0006f);
            float attackSpeed = System.Math.Min(1.3f, 0.9f + level * 0.003f);

            // 兵种基础乘数（配置加载阶段允许 FromFloat，战斗 tick 内禁止浮点）
            float hpMod = 1f, atkMod = 1f, defMod = 1f, spdMod = 1f, baseDr = 0f;
            for (int i = 0; i < _config.Troops.Basic.Count; i++)
            {
                var t = _config.Troops.Basic[i];
                if (t.TroopId == setup.TroopId)
                {
                    hpMod = t.HpMod; atkMod = t.AtkMod; defMod = t.DefMod;
                    spdMod = t.AtkSpdMod; baseDr = t.BaseDamageReduction;
                    break;
                }
            }

            return new UnitState
            {
                EntityId = setup.EntityId,
                GeneralId = setup.GeneralId,
                Faction = a.Faction,
                Class = a.Class,
                TroopId = setup.TroopId,
                Side = setup.Side,
                Row = setup.Row,
                Col = setup.Col,
                Level = level,
                MaxHp = Fixed64.FromFloat(hp * hpMod),
                Atk = Fixed64.FromFloat(atk * atkMod),
                Def = Fixed64.FromFloat(def * defMod),
                CritRate = Fixed64.FromFloat(critRate),
                SkillPower = Fixed64.FromFloat(skillPower),
                AttackSpeed = Fixed64.FromFloat(attackSpeed * spdMod),
                BaseDamageReduction = Fixed64.FromFloat(baseDr),
                Energy = Fixed64.Zero,
                Hp = Fixed64.FromFloat(hp * hpMod)
            };
        }

        private bool TryExecuteSkill(BattleInput input)
        {
            var caster = FindUnit(input.EntityId);
            if (caster == null || !caster.Alive) return false;
            if (caster.CooldownTicks > 0 || !caster.EnergyFull) return false;
            if (!_config.Skills.TryGetValue(caster.GeneralId, out var skill)) return false;

            var target = FindUnit(input.TargetId) ?? PickEnemy(caster);
            if (target == null || !target.Alive) return false;

            Fixed64 coeff = Fixed64.FromFloat(skill.ActiveCoeff > 0f ? skill.ActiveCoeff : 1f);
            DealDamage(caster, target, coeff, true);
            caster.Energy = Fixed64.Zero;
            caster.CooldownTicks = skill.ActiveCd * BattleConstants.TickRate;
            return true;
        }

        private void PerformAutoAttack(UnitState attacker, UnitState target)
        {
            DealDamage(attacker, target, Fixed64.OneValue, false);
            AddEnergy(attacker, BattleConstants.EnergyGainAuto);
        }

        private void DealDamage(UnitState attacker, UnitState target, Fixed64 coeff, bool isSkill)
        {
            Fixed64 counter = GetCounterMultiplier(attacker.TroopId, target.TroopId);
            // 策划案 §3.3：受伤系数 100/(100+DEF)，DEF 越高递减
            Fixed64 takenRatio = Fixed64.FromInt(100) / (Fixed64.FromInt(100) + target.Def);
            Fixed64 skillPower = isSkill ? attacker.SkillPower : Fixed64.OneValue;
            Fixed64 shieldReduction = Fixed64.OneValue - target.BaseDamageReduction;

            Fixed64 dmg = attacker.Atk * coeff * counter * skillPower * takenRatio * shieldReduction;
            if (_rng.NextFixed01() < attacker.CritRate)
                dmg *= Fixed64.FromFloat(BattleConstants.CritDamage);

            int minRaw = Fixed64.One;
            if (dmg.Raw < minRaw) dmg = Fixed64.FromRaw(minRaw);
            if (dmg.Raw > target.Hp.Raw) dmg = target.Hp;

            target.Hp -= dmg;
            AddEnergy(target, BattleConstants.EnergyGainHurt);
            if (target.Hp.Raw == 0)
            {
                target.Alive = false;
                AddEnergy(attacker, BattleConstants.EnergyGainKill);
            }
        }

        private void AddEnergy(UnitState unit, int amount)
        {
            if (!unit.Alive) return;
            int cap = BattleConstants.EnergyMax * Fixed64.One;
            int next = unit.Energy.Raw + amount * Fixed64.One;
            unit.Energy = Fixed64.FromRaw(next > cap ? cap : next);
        }

        private void TickBuffs(UnitState unit)
        {
            for (int i = unit.Buffs.Count - 1; i >= 0; i--)
            {
                unit.Buffs[i].RemainingTicks--;
                if (unit.Buffs[i].RemainingTicks <= 0) unit.Buffs.RemoveAt(i);
            }
        }

        private Fixed64 GetCounterMultiplier(string attackerTroop, string defenderTroop)
        {
            var order = _config.Troops.Order;
            int ai = IndexOf(order, attackerTroop);
            int di = IndexOf(order, defenderTroop);
            if (ai < 0 || di < 0 || ai >= _config.Troops.CounterMatrix.Length ||
                di >= _config.Troops.CounterMatrix[ai].Length)
                return Fixed64.OneValue;
            return Fixed64.FromFloat(_config.Troops.CounterMatrix[ai][di]);
        }

        private UnitState FindUnit(int entityId)
        {
            for (int i = 0; i < _units.Count; i++)
                if (_units[i].EntityId == entityId) return _units[i];
            return null;
        }

        /// <summary>稳定选敌：同侧最近行优先，其次列序，最后 EntityId。</summary>
        private UnitState PickTarget(UnitState attacker)
        {
            UnitState best = null;
            int bestRow = int.MaxValue, bestCol = int.MaxValue, bestId = int.MaxValue;
            for (int i = 0; i < _units.Count; i++)
            {
                var u = _units[i];
                if (!u.Alive || u.Side == attacker.Side) continue;
                if (u.Row < bestRow || (u.Row == bestRow && u.Col < bestCol) ||
                    (u.Row == bestRow && u.Col == bestCol && u.EntityId < bestId))
                {
                    best = u; bestRow = u.Row; bestCol = u.Col; bestId = u.EntityId;
                }
            }
            return best;
        }

        private UnitState PickEnemy(UnitState attacker) => PickTarget(attacker);

        private static int AttackIntervalTicks(Fixed64 attackSpeed)
        {
            if (attackSpeed.Raw <= 0) return BattleConstants.TickRate;
            int ticks = (int)(((long)BattleConstants.TickRate * Fixed64.One) / attackSpeed.Raw);
            return ticks < 1 ? 1 : ticks;
        }

        private static int IndexOf(string[] arr, string value)
        {
            if (arr == null) return -1;
            for (int i = 0; i < arr.Length; i++)
                if (arr[i] == value) return i;
            return -1;
        }

        private void WriteStateToHash()
        {
            WriteInt32LE(_hash, _tick);
            var state = _rng.GetState();
            WriteUInt32LE(_hash, state.X);
            WriteUInt32LE(_hash, state.Y);
            WriteUInt32LE(_hash, state.Z);
            WriteUInt32LE(_hash, state.W);
            for (int i = 0; i < _units.Count; i++)
            {
                var u = _units[i];
                WriteInt32LE(_hash, u.EntityId);
                WriteInt32LE(_hash, u.Hp.Raw);
                WriteInt32LE(_hash, u.Energy.Raw);
                WriteInt32LE(_hash, u.AttackCooldownTicks);
                WriteInt32LE(_hash, u.CooldownTicks);
                WriteByte(_hash, u.Alive ? (byte)1 : (byte)0);
            }
        }

        private static void WriteInt32LE(IncrementalHash hash, int value)
        {
            uint v = unchecked((uint)value);
            WriteUInt32LE(hash, v);
        }

        private static void WriteUInt32LE(IncrementalHash hash, uint v)
        {
            hash.AppendData(new[] { (byte)(v & 0xFF), (byte)((v >> 8) & 0xFF), (byte)((v >> 16) & 0xFF), (byte)((v >> 24) & 0xFF) });
        }

        private static void WriteByte(IncrementalHash hash, byte b) => hash.AppendData(new[] { b });

        private static string ToHex(byte[] bytes)
        {
            var sb = new StringBuilder(bytes.Length * 2);
            for (int i = 0; i < bytes.Length; i++) sb.Append(bytes[i].ToString("x2"));
            return sb.ToString();
        }
    }
}

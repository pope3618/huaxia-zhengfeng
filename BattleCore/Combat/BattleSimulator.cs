using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using BattleCore.Config;
using BattleCore.Math;
using BattleCore.Mechanics;
using BattleCore.Replay;

namespace BattleCore.Combat
{
    /// <summary>
    /// 确定性 30Hz 战斗核心：Q16.16 定点数 + Xorshift128 + 稳定实体序结算 + 12 势力机制效果器。
    /// 禁止使用 DateTime、浮点战斗运算及依赖哈希表遍历顺序的逻辑。
    /// </summary>
    public sealed class BattleSimulator
    {
        private struct MechanicBinding
        {
            public IFactionMechanic Handler;
            public BattleSide Side;
        }

        private readonly BattleConfig _config;
        private readonly Xorshift128 _rng;
        private readonly BattleReplay _replay;
        private readonly IncrementalHash _hash;
        private readonly List<UnitState> _units = new List<UnitState>();
        private readonly List<BattleInput> _pendingInputs = new List<BattleInput>();
        private readonly List<MechanicBinding> _bindings = new List<MechanicBinding>();
        private readonly BattleContext _ctx;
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

            foreach (var setup in setups) _units.Add(CreateUnit(setup));
            _units.Sort((a, b) => a.EntityId.CompareTo(b.EntityId));
            _ctx = new BattleContext(config, _units, _rng);
            RegisterMechanics();
            RefreshMechanicBonuses(0);
            WriteStateToHash();
        }

        public void ApplyInput(BattleInput input) => _pendingInputs.Add(input);

        /// <summary>推进一个固定步长（1/30 秒）。</summary>
        public void Step()
        {
            if (_finished) return;
            int tick = _tick;
            _ctx.Tick = tick;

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

            // 2. 重算势力机制修正（每 tick 清零避免复利）
            RefreshMechanicBonuses(tick);

            // 3. 稳定实体序行动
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
                        u.AttackCooldownTicks = AttackIntervalTicks(u);
                    }
                }
            }

            _tick++;
            WriteStateToHash();

            // 4. 胜负判定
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

        private void RegisterMechanics()
        {
            var keys = new List<string>();
            for (int i = 0; i < _units.Count; i++)
            {
                var u = _units[i];
                string key = ((byte)u.Side).ToString() + "|" + (u.Faction ?? "");
                if (!keys.Contains(key)) keys.Add(key);
            }
            keys.Sort(StringComparer.Ordinal);
            for (int i = 0; i < keys.Count; i++)
            {
                var parts = keys[i].Split('|');
                var side = (BattleSide)byte.Parse(parts[0]);
                string faction = parts[1];
                if (!_config.Factions.TryGetValue(faction, out var fc)) continue;
                var handler = FactionMechanicRegistry.Create(fc.MechanicId);
                if (handler == null)
                    throw new NotSupportedException("Unknown faction mechanic: " + fc.MechanicId);
                _bindings.Add(new MechanicBinding { Handler = handler, Side = side });
                handler.OnBattleStart(_ctx, side);
            }
        }

        /// <summary>清零机制修正 → 按稳定绑定序执行效果器 → 重算有效属性。</summary>
        private void RefreshMechanicBonuses(int tick)
        {
            for (int i = 0; i < _units.Count; i++)
            {
                var u = _units[i];
                u.MechanicAtkBonus = Fixed64.Zero;
                u.MechanicDefBonus = Fixed64.Zero;
                u.MechanicHpFactorBonus = Fixed64.Zero;
                u.MechanicSkillPowerBonus = Fixed64.Zero;
                u.MechanicDrBonus = Fixed64.Zero;
                u.MechanicSpeedBonus = Fixed64.Zero;
                u.MechanicRangeBonus = Fixed64.Zero;
                u.MechanicLifesteal = Fixed64.Zero;
            }
            for (int i = 0; i < _bindings.Count; i++)
                _bindings[i].Handler.OnTick(_ctx, _bindings[i].Side, tick);
            for (int i = 0; i < _units.Count; i++)
                RefreshEffectiveStats(_units[i]);
        }

        private static void RefreshEffectiveStats(UnitState u)
        {
            Fixed64 cap = Fixed64.FromFloat(BattleConstants.AtkBuffCap);
            u.Atk = u.BaseAtk * (Fixed64.OneValue + Fixed64.Clamp(u.MechanicAtkBonus, Fixed64.Zero, cap));
            u.Def = u.BaseDef * (Fixed64.OneValue + Fixed64.Clamp(u.MechanicDefBonus, Fixed64.Zero, cap));
            u.MaxHp = u.BaseMaxHp * (Fixed64.OneValue + Fixed64.Clamp(u.MechanicHpFactorBonus, Fixed64.Zero, cap));
            if (u.Hp.Raw > u.MaxHp.Raw) u.Hp = u.MaxHp;
            u.SkillPower = u.BaseSkillPower * (Fixed64.OneValue + Fixed64.Clamp(u.MechanicSkillPowerBonus, Fixed64.Zero, cap));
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

            var maxHp = Fixed64.FromFloat(hp * hpMod);
            var baseAtk = Fixed64.FromFloat(atk * atkMod);
            var baseDef = Fixed64.FromFloat(def * defMod);
            var baseSkillPower = Fixed64.FromFloat(skillPower);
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
                BaseMaxHp = maxHp,
                BaseAtk = baseAtk,
                BaseDef = baseDef,
                BaseSkillPower = baseSkillPower,
                MaxHp = maxHp,
                Hp = maxHp,
                Atk = baseAtk,
                Def = baseDef,
                CritRate = Fixed64.FromFloat(critRate),
                SkillPower = baseSkillPower,
                AttackSpeed = Fixed64.FromFloat(attackSpeed * spdMod),
                BaseDamageReduction = Fixed64.FromFloat(baseDr),
                Energy = Fixed64.Zero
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
            for (int i = 0; i < _bindings.Count; i++)
                if (_bindings[i].Side == caster.Side) _bindings[i].Handler.OnSkillCast(_ctx, caster.Side, caster);
            RefreshMechanicBonuses(_tick);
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
            Fixed64 skillPower = isSkill ? attacker.SkillPower : Fixed64.OneValue;
            Fixed64 scale = coeff * counter * skillPower;
            Fixed64 effectiveDef = target.Def;

            for (int i = 0; i < _bindings.Count; i++)
                if (_bindings[i].Side == attacker.Side)
                    _bindings[i].Handler.OnBeforeDamage(_ctx, attacker.Side, attacker, target, ref scale, ref effectiveDef, isSkill);
            for (int i = 0; i < _bindings.Count; i++)
                if (_bindings[i].Side == target.Side)
                    _bindings[i].Handler.OnBeforeDamage(_ctx, target.Side, attacker, target, ref scale, ref effectiveDef, isSkill);

            // 策划案 §3.3：受伤系数 100/(100+DEF)，DEF 越高递减
            Fixed64 takenRatio = Fixed64.FromInt(100) / (Fixed64.FromInt(100) + effectiveDef);
            int drCap = Fixed64.FromFloat(BattleConstants.DmgReductionCap).Raw;
            int drRaw = target.TengjiaIgnited ? 0 : target.BaseDamageReduction.Raw + target.MechanicDrBonus.Raw;
            if (drRaw > drCap) drRaw = drCap;
            if (drRaw < 0) drRaw = 0;
            Fixed64 shieldReduction = Fixed64.FromRaw(Fixed64.One - drRaw);

            Fixed64 dmg = attacker.Atk * scale * takenRatio * shieldReduction;
            if (_rng.NextFixed01() < attacker.CritRate)
                dmg *= Fixed64.FromFloat(BattleConstants.CritDamage);

            if (dmg.Raw < Fixed64.One) dmg = Fixed64.FromRaw(Fixed64.One);
            if (dmg.Raw > target.Hp.Raw) dmg = target.Hp;

            target.Hp -= dmg;
            AddEnergy(target, BattleConstants.EnergyGainHurt);
            for (int i = 0; i < _bindings.Count; i++)
            {
                if (_bindings[i].Side == attacker.Side)
                    _bindings[i].Handler.OnAfterDamage(_ctx, attacker.Side, attacker, target, dmg, isSkill);
                if (_bindings[i].Side == target.Side)
                    _bindings[i].Handler.OnAfterDamage(_ctx, target.Side, attacker, target, dmg, isSkill);
            }

            if (target.Hp.Raw == 0)
            {
                target.Alive = false;
                AddEnergy(attacker, BattleConstants.EnergyGainKill);
                for (int i = 0; i < _bindings.Count; i++)
                {
                    if (_bindings[i].Side == attacker.Side)
                        _bindings[i].Handler.OnKill(_ctx, attacker.Side, attacker, target);
                    if (_bindings[i].Side == target.Side)
                        _bindings[i].Handler.OnKill(_ctx, target.Side, attacker, target);
                }
                RefreshMechanicBonuses(_tick);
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

        private static int AttackIntervalTicks(UnitState u)
        {
            Fixed64 speed = u.AttackSpeed * (Fixed64.OneValue + Fixed64.Clamp(u.MechanicSpeedBonus, Fixed64.Zero, Fixed64.FromFloat(BattleConstants.SpdBuffCap)));
            if (speed.Raw <= 0) return BattleConstants.TickRate;
            int ticks = (int)(((long)BattleConstants.TickRate * Fixed64.One) / speed.Raw);
            return ticks < 1 ? 1 : ticks;
        }

        private static Fixed64 Percent(int p) => Fixed64.FromInt(p) / Fixed64.FromInt(100);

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
                WriteInt32LE(_hash, u.MaxHp.Raw);
                WriteInt32LE(_hash, u.Atk.Raw);
                WriteInt32LE(_hash, u.Def.Raw);
                WriteInt32LE(_hash, u.Energy.Raw);
                WriteInt32LE(_hash, u.AttackCooldownTicks);
                WriteInt32LE(_hash, u.CooldownTicks);
                WriteInt32LE(_hash, u.MechanicAtkBonus.Raw);
                WriteInt32LE(_hash, u.MechanicDrBonus.Raw);
                WriteInt32LE(_hash, u.ShotCount);
                WriteByte(_hash, u.Alive ? (byte)1 : (byte)0);
                WriteByte(_hash, u.TengjiaIgnited ? (byte)1 : (byte)0);
            }
            _ctx.AppendStateHash(_hash);
        }

        private static void WriteInt32LE(IncrementalHash hash, int value) => WriteUInt32LE(hash, unchecked((uint)value));

        private static void WriteUInt32LE(IncrementalHash hash, uint v)
            => hash.AppendData(new[] { (byte)(v & 0xFF), (byte)((v >> 8) & 0xFF), (byte)((v >> 16) & 0xFF), (byte)((v >> 24) & 0xFF) });

        private static void WriteByte(IncrementalHash hash, byte b) => hash.AppendData(new[] { b });

        private static string ToHex(byte[] bytes)
        {
            var sb = new StringBuilder(bytes.Length * 2);
            for (int i = 0; i < bytes.Length; i++) sb.Append(bytes[i].ToString("x2"));
            return sb.ToString();
        }
    }
}

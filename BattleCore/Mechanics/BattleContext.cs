using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BattleCore.Combat;
using BattleCore.Config;
using BattleCore.Math;

namespace BattleCore.Mechanics
{
    /// <summary>机制运行时上下文：提供稳定的单位枚举、状态槽与确定性哈希输出。</summary>
    public sealed class BattleContext
    {
        private readonly List<UnitState> _units;
        private readonly Dictionary<string, int[]> _state = new Dictionary<string, int[]>(StringComparer.Ordinal);
        private readonly BattleConfig _config;

        public BattleConfig Config => _config;
        public int Tick { get; set; }
        public string Terrain { get; set; } = "normal";
        public Xorshift128 Rng { get; }

        public BattleContext(BattleConfig config, List<UnitState> units, Xorshift128 rng)
        {
            _config = config;
            _units = units;
            Rng = rng;
        }

        public IReadOnlyList<UnitState> Units => _units;

        public UnitState FindUnit(int entityId)
        {
            for (int i = 0; i < _units.Count; i++)
                if (_units[i].EntityId == entityId) return _units[i];
            return null;
        }

        public bool IsGeneral(UnitState unit, string generalName)
        {
            return unit != null && _config.Attrs.TryGetValue(unit.GeneralId, out var a) && a.Name == generalName;
        }

        public int[] GetState(BattleSide side, string mechanicId)
        {
            string key = ((byte)side).ToString(CultureInfo.InvariantCulture) + ":" + mechanicId;
            if (!_state.TryGetValue(key, out var arr))
            {
                arr = new int[4];
                _state[key] = arr;
            }
            return arr;
        }

        /// <summary>按稳定键序将全部机制状态写入增量哈希。</summary>
        public void AppendStateHash(IncrementalHash hash)
        {
            var keys = new List<string>(_state.Keys);
            keys.Sort(StringComparer.Ordinal);
            for (int i = 0; i < keys.Count; i++)
            {
                var arr = _state[keys[i]];
                var bytes = Encoding.UTF8.GetBytes(keys[i]);
                hash.AppendData(bytes);
                for (int j = 0; j < arr.Length; j++)
                {
                    uint v = unchecked((uint)arr[j]);
                    hash.AppendData(new[] { (byte)(v & 0xFF), (byte)((v >> 8) & 0xFF), (byte)((v >> 16) & 0xFF), (byte)((v >> 24) & 0xFF) });
                }
            }
        }

        /// <summary>稳定顺序回复生命，上限为最大生命。</summary>
        public void Heal(UnitState unit, Fixed64 amount)
        {
            if (unit == null || !unit.Alive || amount.Raw <= 0) return;
            int next = unit.Hp.Raw + amount.Raw;
            unit.Hp = Fixed64.FromRaw(next > unit.MaxHp.Raw ? unit.MaxHp.Raw : next);
        }

        /// <summary>赵·胡服骑射溅射：按 (Row, Col, EntityId) 稳定顺序对相邻单位造成比例伤害，不递归触发机制。</summary>
        public void DealSplash(UnitState attacker, UnitState primary, Fixed64 ratio)
        {
            for (int i = 0; i < _units.Count; i++)
            {
                var u = _units[i];
                if (!u.Alive || u.Side == attacker.Side || u.EntityId == primary.EntityId) continue;
                int dr = System.Math.Abs(u.Row - primary.Row);
                int dc = System.Math.Abs(u.Col - primary.Col);
                if (dr + dc > 1) continue;
                Fixed64 dmg = attacker.Atk * ratio;
                Fixed64 taken = Fixed64.FromInt(100) / (Fixed64.FromInt(100) + u.Def);
                dmg *= taken;
                int drCap = (int)(BattleConstants.DmgReductionCap * Fixed64.One);
                int shield = u.BaseDamageReduction.Raw + u.MechanicDrBonus.Raw;
                if (shield > drCap) shield = drCap;
                dmg = dmg * (Fixed64.FromRaw(Fixed64.One - shield));
                if (dmg.Raw > u.Hp.Raw) dmg = u.Hp;
                if (dmg.Raw <= 0) continue;
                u.Hp -= dmg;
                if (u.Hp.Raw == 0) u.Alive = false;
            }
        }
    }
}

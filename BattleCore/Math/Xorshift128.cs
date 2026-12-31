using System;

namespace BattleCore.Math
{
    /// <summary>
    /// 确定性伪随机数生成器 Xorshift128+（整数位运算，跨平台一致）。
    /// seed 相同的对局必须在客户端与服务端产生完全相同的随机序列。
    /// </summary>
    public sealed class Xorshift128
    {
        private uint _x, _y, _z, _w;

        public Xorshift128(uint seed)
        {
            // SplitMix32 扩散，避免全零或小 seed 导致退化
            uint s = seed == 0 ? 0x9E3779B9u : seed;
            _x = Mix(s += 0x9E3779B9u);
            _y = Mix(s += 0x9E3779B9u);
            _z = Mix(s += 0x9E3779B9u);
            _w = Mix(s += 0x9E3779B9u);
            if ((_x | _y | _z | _w) == 0) _x = 0x9E3779B9u;
        }

        private static uint Mix(uint x)
        {
            x ^= x >> 16;
            x *= 0x7FEB352Du;
            x ^= x >> 15;
            x *= 0x846CA68Bu;
            x ^= x >> 16;
            return x;
        }

        public uint NextUInt32()
        {
            uint t = _x ^ (_x << 11);
            _x = _y; _y = _z; _z = _w;
            _w = _w ^ (_w >> 19) ^ t ^ (t >> 8);
            return _w;
        }

        /// <summary>非负 31 位整数，避免有符号溢出。</summary>
        public int NextInt() => (int)(NextUInt32() >> 1);

        /// <summary>返回 [0, 1) 区间的定点数，分辨率 1/65536。</summary>
        public Fixed64 NextFixed01() => Fixed64.FromRaw((int)(NextUInt32() & 0xFFFFu));

        /// <summary>返回 [minInclusive, maxExclusive) 的整数。</summary>
        public int Range(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive) throw new ArgumentException("Invalid range.");
            return minInclusive + (int)((ulong)NextUInt32() % (ulong)(maxExclusive - minInclusive));
        }

        public (uint X, uint Y, uint Z, uint W) GetState() => (_x, _y, _z, _w);

        public void SetState(uint x, uint y, uint z, uint w)
        {
            if ((x | y | z | w) == 0) throw new ArgumentException("Xorshift128 state cannot be all zero.");
            _x = x; _y = y; _z = z; _w = w;
        }
    }
}

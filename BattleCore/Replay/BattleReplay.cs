using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace BattleCore.Replay
{
    public enum BattleInputAction : byte
    {
        Skill = 1,
        Move = 2
    }

    public struct BattleInput
    {
        public int Tick;
        public int EntityId;
        public BattleInputAction Action;
        public int TargetId;

        public string ToCanonicalString()
            => string.Format(CultureInfo.InvariantCulture, "{0}:{1}:{2}:{3}", Tick, EntityId, (byte)Action, TargetId);
    }

    /// <summary>
    /// 权威战报：客户端只上报 tick 操作，服务端按相同 seed 与配置复算并比对 HashHex。
    /// </summary>
    public sealed class BattleReplay
    {
        public uint Seed;
        public string ConfigVer;
        public int TickRate;
        public int TotalTicks;
        public byte Winner; // 0 = SideA, 1 = SideB
        public string HashHex;
        public readonly List<BattleInput> Inputs = new List<BattleInput>();
        public readonly List<string> RejectedInputs = new List<string>();

        public string ToCanonicalString()
        {
            var sb = new StringBuilder();
            sb.Append("seed=").Append(Seed.ToString(CultureInfo.InvariantCulture)).Append(';');
            sb.Append("cfg=").Append(ConfigVer).Append(';');
            sb.Append("ticks=").Append(TotalTicks.ToString(CultureInfo.InvariantCulture)).Append(';');
            sb.Append("winner=").Append(Winner.ToString(CultureInfo.InvariantCulture)).Append(';');
            sb.Append("hash=").Append(HashHex).Append(';');
            sb.Append("inputs=");
            for (int i = 0; i < Inputs.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(Inputs[i].ToCanonicalString());
            }
            return sb.ToString();
        }
    }
}

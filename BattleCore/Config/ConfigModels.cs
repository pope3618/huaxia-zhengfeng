using System.Collections.Generic;

namespace BattleCore.Config
{
    /// <summary>与 Config/Tables/generals_skills_108.json 字段一一对应。</summary>
    public sealed class GeneralSkillConfig
    {
        public int GeneralId;
        public string Name;
        public string Faction;
        public string Class;
        public bool IsLord;
        public bool IsRomance;
        public string ActiveSkillId;
        public string ActiveName;
        public string ActiveType;
        public float ActiveCoeff;
        public int ActiveCd;
        public int ActiveEnergy;
        public string ActiveEffect;
        public string PassiveSkillId;
        public string PassiveName;
        public string PassiveEffect;
        public string[] Tags;
    }

    /// <summary>与 Config/Tables/generals_attrs_108.json 字段一一对应。</summary>
    public sealed class GeneralAttrConfig
    {
        public int GeneralId;
        public string Name;
        public string Faction;
        public string Class;
        public string PrimaryAttr;
        public bool IsLord;
        public bool IsRomance;
        public int BaseStr;
        public int BaseInt;
        public int BaseCom;
        public float GrowthStr;
        public float GrowthInt;
        public float GrowthCom;
    }

    public sealed class BasicTroopConfig
    {
        public string TroopId;
        public string Name;
        public float HpMod;
        public float AtkMod;
        public float DefMod;
        public int Range;
        public float MoveMod;
        public float AtkSpdMod;
        public float BaseDamageReduction;
    }

    public sealed class TroopConfig
    {
        public string[] Order;
        public float[][] CounterMatrix;
        public List<BasicTroopConfig> Basic = new List<BasicTroopConfig>();
    }

    public sealed class FactionConfig
    {
        public string Faction;
        public string Era;
        public string Lord;
        public string LordClass;
        public string MechanicId;
        public string MechanicDescription;
    }

    /// <summary>战斗核心运行参数，来源见策划案 §3.3 / §7 / §8.2 与技术设计 §5.2。</summary>
    public sealed class BattleConstants
    {
        public const int TickRate = 30;
        public const int MaxBattleSeconds = 150;
        public const int EnergyGainAuto = 12;
        public const int EnergyGainHurt = 8;
        public const int EnergyGainKill = 20;
        public const int EnergyMax = 100;
        public const float CounterBonus = 1.25f;
        public const float CounteredPenalty = 0.85f;
        public const float CritDamage = 1.5f;
        public const float AtkBuffCap = 0.40f;
        public const float DmgReductionCap = 0.45f;
        public const float SpdBuffCap = 0.40f;
        public const float ArmorBreakCap = 0.60f;
    }

    /// <summary>由宿主（Unity / .NET 8 校验服务）反序列化 JSON 后注入，BattleCore 零外部依赖。</summary>
    public sealed class BattleConfig
    {
        public string ConfigVer;
        public Dictionary<int, GeneralSkillConfig> Skills = new Dictionary<int, GeneralSkillConfig>();
        public Dictionary<int, GeneralAttrConfig> Attrs = new Dictionary<int, GeneralAttrConfig>();
        public TroopConfig Troops;
        public Dictionary<string, FactionConfig> Factions = new Dictionary<string, FactionConfig>();
    }
}

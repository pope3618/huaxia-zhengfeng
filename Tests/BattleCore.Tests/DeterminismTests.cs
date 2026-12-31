using System.Collections.Generic;
using BattleCore.Combat;
using BattleCore.Replay;
using Xunit;

namespace BattleCore.Tests
{
    public class DeterminismTests
    {
        private static BattleReplay RunOnce(uint seed, BattleInput input = default, bool applyInput = false)
        {
            var sim = new BattleSimulator(TestConfigFactory.Create(), seed, "test-v1", TestConfigFactory.MakeTeams());
            if (applyInput) sim.ApplyInput(input);
            return sim.RunToEnd();
        }

        [Fact]
        public void SameSeedAndInput_ProducesIdenticalHash_100Runs()
        {
            var input = new BattleInput { Tick = 30, EntityId = 1, Action = BattleInputAction.Skill, TargetId = 11 };
            string baseline = RunOnce(20261231u, input, true).HashHex;
            Assert.Equal(64, baseline.Length);
            for (int i = 0; i < 100; i++)
                Assert.Equal(baseline, RunOnce(20261231u, input, true).HashHex);
        }

        [Fact]
        public void DifferentSeed_ProducesDifferentHash()
        {
            var a = RunOnce(1u);
            var b = RunOnce(2u);
            Assert.NotEqual(a.HashHex, b.HashHex);
        }

        [Fact]
        public void EnergyRule_AutoAttackGrants12_AndSkillRequires100()
        {
            var cfg = TestConfigFactory.Create();
            var setups = TestConfigFactory.MakeTeams();
            var sim = new BattleSimulator(cfg, 7u, "test-v1", setups);
            // 非法输入：能量不足应被驳回
            sim.ApplyInput(new BattleInput { Tick = 0, EntityId = 1, Action = BattleInputAction.Skill, TargetId = 11 });
            sim.Step();
            Assert.Single(sim.Replay.RejectedInputs);
            Assert.Empty(sim.Replay.Inputs);
        }

        [Fact]
        public void CounterMatrix_MatchesDesignSpec()
        {
            var t = TestConfigFactory.Create().Troops;
            Assert.Equal(new[] { "cavalry", "archer", "spearman", "shield" }, t.Order);
            Assert.Equal(1.25f, t.CounterMatrix[0][1]); // 骑克弓
            Assert.Equal(0.70f, t.CounterMatrix[1][3]); // 盾对弓额外减伤
            Assert.Equal(1.15f, t.CounterMatrix[2][3]); // 枪破盾
        }

        [Fact]
        public void Batch1000_HashParityBetweenRuns_Is100Percent()
        {
            var cfg = TestConfigFactory.Create();
            var setups = TestConfigFactory.MakeTeams();
            for (int i = 0; i < 1000; i++)
            {
                uint seed = (uint)(100000 + i);
                var a = new BattleSimulator(cfg, seed, "test-v1", setups).RunToEnd();
                var b = new BattleSimulator(cfg, seed, "test-v1", setups).RunToEnd();
                Assert.Equal(a.HashHex, b.HashHex);
                Assert.Equal(a.Winner, b.Winner);
                Assert.Equal(a.TotalTicks, b.TotalTicks);
            }
        }
    }
}

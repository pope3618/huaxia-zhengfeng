using System;
using BattleCore.Math;
using Xunit;

namespace BattleCore.Tests
{
    public class Fixed64Tests
    {
        [Fact]
        public void AddAndSubtract_AreExact()
        {
            var a = Fixed64.FromFloat(1.25f);
            var b = Fixed64.FromFloat(0.5f);
            Assert.Equal(Fixed64.FromFloat(1.75f), a + b);
            Assert.Equal(Fixed64.FromFloat(0.75f), a - b);
            Assert.Equal(114688, (a + b).Raw);
        }

        [Fact]
        public void Multiply_Divide_UseQ16Precision()
        {
            var a = Fixed64.FromInt(3);
            var b = Fixed64.FromFloat(0.25f);
            Assert.Equal(Fixed64.FromFloat(0.75f), a * b);
            Assert.Equal(Fixed64.FromInt(12), a / b);
            Assert.Equal(49152, (a * b).Raw);
        }

        [Fact]
        public void DivisionByZero_Throws()
        {
            Assert.Throws<DivideByZeroException>(() => Fixed64.FromInt(10) / Fixed64.Zero);
        }

        [Fact]
        public void NegativeMulAndFloor_AreDeterministic()
        {
            var a = Fixed64.FromRaw(-32768); // -0.5
            var b = Fixed64.FromRaw(32768);  // 0.5
            Assert.Equal(Fixed64.FromRaw(-16384), a * b);
            Assert.Equal(-1, (Fixed64.FromRaw(-1)).FloorToInt());
            Assert.Equal(0, (Fixed64.FromRaw(-1)).ToInt());
        }

        [Fact]
        public void ClampAndComparisons_Work()
        {
            var lo = Fixed64.FromInt(1);
            var hi = Fixed64.FromInt(10);
            Assert.Equal(hi, Fixed64.Clamp(Fixed64.FromInt(99), lo, hi));
            Assert.Equal(lo, Fixed64.Clamp(Fixed64.FromInt(-5), lo, hi));
            Assert.True(lo < hi && hi > lo && lo <= lo && hi >= hi);
        }

        [Fact]
        public void Xorshift128_SameSeed_SameSequence_AndStateRestore()
        {
            var r1 = new Xorshift128(20261231u);
            var r2 = new Xorshift128(20261231u);
            for (int i = 0; i < 1000; i++)
                Assert.Equal(r1.NextUInt32(), r2.NextUInt32());

            var r3 = new Xorshift128(20261231u);
            var state = r3.GetState();
            for (int i = 0; i < 50; i++) r3.NextUInt32();
            var expected = r3.NextUInt32();
            r3.SetState(state.X, state.Y, state.Z, state.W);
            for (int i = 0; i < 50; i++) r3.NextUInt32();
            Assert.Equal(expected, r3.NextUInt32());
        }

        [Fact]
        public void Xorshift128_Fixed01_StaysInUnitRange()
        {
            var rng = new Xorshift128(42u);
            for (int i = 0; i < 10000; i++)
            {
                var v = rng.NextFixed01();
                Assert.True(v >= Fixed64.Zero && v < Fixed64.OneValue);
            }
        }
    }
}

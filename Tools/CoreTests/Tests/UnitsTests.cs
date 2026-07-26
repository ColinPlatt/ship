using System;
using Ship.CoreTests.Framework;
using Ship.Domain;

namespace Ship.CoreTests.Tests
{
    public sealed class UnitsTests
    {
        [Fact]
        public void Money_Arithmetic_IsExact()
        {
            var a = Money.FromMinorUnits(1_050);
            var b = Money.FromMinorUnits(275);
            Assert.Equal(1_325L, (a + b).MinorUnits);
            Assert.Equal(775L, (a - b).MinorUnits);
            Assert.Equal(2_100L, (a * 2).MinorUnits);
        }

        [Fact]
        public void Money_Comparisons_UseMinorUnits()
        {
            Assert.True(Money.FromMinorUnits(100) < Money.FromMinorUnits(200));
            Assert.True(Money.FromMinorUnits(200) > Money.FromMinorUnits(100));
            Assert.True(Money.FromMinorUnits(100) <= Money.FromMinorUnits(100));
            Assert.True(Money.FromMinorUnits(100) >= Money.FromMinorUnits(100));
        }

        [Fact]
        public void Money_Addition_Overflow_Throws()
        {
            Assert.Throws<OverflowException>(() =>
            {
                var _ = Money.MaxValue + Money.FromMinorUnits(1);
            });
        }

        [Fact]
        public void Money_Subtraction_Underflow_Throws()
        {
            Assert.Throws<OverflowException>(() =>
            {
                var _ = Money.MinValue - Money.FromMinorUnits(1);
            });
        }

        [Fact]
        public void Money_Multiplication_Overflow_Throws()
        {
            Assert.Throws<OverflowException>(() =>
            {
                var _ = Money.FromMinorUnits(long.MaxValue / 2 + 1) * 3;
            });
        }

        [Fact]
        public void Mass_Addition_Overflow_Throws()
        {
            Assert.Throws<OverflowException>(() =>
            {
                var _ = new Mass(long.MaxValue) + new Mass(1);
            });
        }

        [Fact]
        public void Volume_Addition_Overflow_Throws()
        {
            Assert.Throws<OverflowException>(() =>
            {
                var _ = new Volume(long.MaxValue) + new Volume(1);
            });
        }

        [Fact]
        public void ElevationCm_Addition_Overflow_Throws()
        {
            Assert.Throws<OverflowException>(() =>
            {
                var _ = new ElevationCm(int.MaxValue) + new ElevationCm(1);
            });
        }

        [Fact]
        public void ElevationCm_Addition_IsExact()
        {
            var sum = new ElevationCm(-1200) + new ElevationCm(350);
            Assert.Equal(-850, sum.Centimetres);
        }

        [Fact]
        public void SimTick_Addition_Overflow_Throws()
        {
            Assert.Throws<OverflowException>(() =>
            {
                var _ = new SimTick(long.MaxValue) + 1;
            });
        }

        [Fact]
        public void SimTick_Ordering_IsConsistent()
        {
            Assert.True(new SimTick(5) < new SimTick(10));
            Assert.True(new SimTick(10) > new SimTick(5));
        }
    }
}

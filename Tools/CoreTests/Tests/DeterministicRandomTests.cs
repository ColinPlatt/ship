using Ship.CoreTests.Framework;
using Ship.Domain;

namespace Ship.CoreTests.Tests
{
    public sealed class DeterministicRandomTests
    {
        [Fact]
        public void SameSeed_ProducesSameSequence()
        {
            var a = new DeterministicRandom(12345);
            var b = new DeterministicRandom(12345);
            for (int i = 0; i < 100; i++)
            {
                Assert.Equal(a.NextUInt64(), b.NextUInt64());
            }
        }

        [Fact]
        public void DifferentSeeds_ProduceDifferentSequences()
        {
            var a = new DeterministicRandom(1);
            var b = new DeterministicRandom(2);
            Assert.NotEqual(a.NextUInt64(), b.NextUInt64());
        }

        [Fact]
        public void NextInt_StaysWithinBounds()
        {
            var rng = new DeterministicRandom(999);
            for (int i = 0; i < 10_000; i++)
            {
                int v = rng.NextInt(-5, 5);
                Assert.True(v >= -5 && v < 5, $"value {v} out of range");
            }
        }

        [Fact]
        public void NamedStreams_AreIndependent()
        {
            var weather = RandomStreams.Create(campaignSeed: 42, "weather");
            var sediment = RandomStreams.Create(campaignSeed: 42, "sediment");
            Assert.NotEqual(weather.NextUInt64(), sediment.NextUInt64());
        }

        [Fact]
        public void NamedStreams_AreReproducibleForSameCampaignSeed()
        {
            var a = RandomStreams.Create(campaignSeed: 7, "contract-generation");
            var b = RandomStreams.Create(campaignSeed: 7, "contract-generation");
            Assert.Equal(a.NextUInt64(), b.NextUInt64());
            Assert.Equal(a.NextUInt64(), b.NextUInt64());
        }
    }
}

using NeonCity;
using NUnit.Framework;

namespace NeonCity.Tests
{
    public sealed class WorldGenerationTests
    {
        [Test]
        public void RngNeverRoundsUpperBoundaryToOne()
        {
            // This seed produces a 32-bit sample of 4294967275. Converting
            // sample / 2^32 directly to float rounds it up to exactly 1.0.
            Rng rng = new Rng(52078625);

            float sample = rng.Next();
            Assert.That(sample, Is.GreaterThanOrEqualTo(0f));
            Assert.That(sample, Is.LessThan(1f));
        }

        [Test]
        public void NoiseHashNeverRoundsUpperBoundaryToOne()
        {
            int previousSeed = NoiseUtil.Seed;
            try
            {
                NoiseUtil.Seed = 52078625;
                Assert.That(NoiseUtil.H2(6519290, 77), Is.LessThan(1f));
            }
            finally
            {
                NoiseUtil.Seed = previousSeed;
            }
        }
    }
}

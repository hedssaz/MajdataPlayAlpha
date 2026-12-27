using MajdataPlay.Scenes.Game;
using NUnit.Framework;

#nullable enable
namespace MajdataPlay.Tests.Game.GamePlay.Base
{
    public sealed class MusicWatchTests
    {
        const float Frame = 1 / 60f;

        MusicWatch _watch;

        [SetUp]
        public void SetUp() => _watch = new MusicWatch();

        int CountRestarts(int frames, System.Func<int, double?> position, float frameSec = Frame)
        {
            var count = 0;
            for (var i = 0; i < frames; i++)
            {
                count += _watch.IsStuck(position(i), frameSec) ? 1 : 0;
            }
            return count;
        }

        [Test]
        public void MovingMusic_IsNeverStuck() => Assert.That(CountRestarts(600, i => -1.5 + i * Frame), Is.Zero);

        [Test]
        public void MusicThatShouldNotPlay_IsNeverStuck() => Assert.That(CountRestarts(600, _ => null), Is.Zero);

        [Test]
        public void MusicWithCoarsePositions_IsNeverStuck() => Assert.That(CountRestarts(600, i => i / 30), Is.Zero);

        [Test]
        public void StandingMusic_IsStuckOncePerSecond() => Assert.That(CountRestarts(150, _ => -1.5), Is.EqualTo(2));

        [Test]
        public void ALongFrame_DoesNotCount()
        {
            Assert.That(CountRestarts(2, _ => 3), Is.Zero);
            Assert.That(_watch.IsStuck(3, 5), Is.False);
        }

        [Test]
        public void APause_StartsTheTimeAgain()
        {
            Assert.That(CountRestarts(50, _ => 3), Is.Zero);
            Assert.That(_watch.IsStuck(null, Frame), Is.False);
            Assert.That(CountRestarts(50, _ => 3), Is.Zero);
        }
    }
}

using MajdataPlay.Scenes.Game;
using NUnit.Framework;

#nullable enable
namespace MajdataPlay.Tests.Game.GamePlay.Base
{
    public sealed class LoadingWatchTests
    {
        const float FRAME_SEC = 1f / 60;

        static float GetSecondsUntilStuck(LoadingWatch watch, float maxSec = 100)
        {
            var frames = 0;
            while (!watch.IsStuck(FRAME_SEC))
            {
                if (++frames * FRAME_SEC > maxSec)
                {
                    return float.PositiveInfinity;
                }
            }
            return frames * FRAME_SEC;
        }

        [Test]
        public void IsStuck_StepStandsStill_AfterItsLimit()
        {
            var watch = new LoadingWatch();
            watch.Begin("notes");
            Assert.That(GetSecondsUntilStuck(watch), Is.EqualTo(LoadingWatch.LIMIT_SEC).Within(0.1f));
            watch.Begin("recorder", LoadingWatch.LONG_LIMIT_SEC);
            Assert.That(GetSecondsUntilStuck(watch), Is.EqualTo(LoadingWatch.LONG_LIMIT_SEC).Within(0.1f));
        }

        [Test]
        public void IsStuck_NoStepOrNoLimit_Never()
        {
            var watch = new LoadingWatch();
            Assert.That(GetSecondsUntilStuck(watch), Is.EqualTo(float.PositiveInfinity));
            watch.Begin("4th button", float.PositiveInfinity);
            Assert.That(GetSecondsUntilStuck(watch), Is.EqualTo(float.PositiveInfinity));
            watch.Begin(null);
            Assert.That(GetSecondsUntilStuck(watch), Is.EqualTo(float.PositiveInfinity));
        }

        [Test]
        public void IsStuck_ProgressOrNewStep_StartsAgain()
        {
            var watch = new LoadingWatch();
            watch.Begin("notes");
            for (var i = 1; i <= 100; i++)
            {
                Assert.That(GetSecondsUntilStuck(watch, 1), Is.EqualTo(float.PositiveInfinity));
                watch.Report(i / 100f);
            }
            watch.Begin("answer track");
            Assert.That(GetSecondsUntilStuck(watch), Is.EqualTo(LoadingWatch.LIMIT_SEC).Within(0.1f));
        }

        [Test]
        public void IsStuck_OneLongFrame_CountsLittle()
        {
            var watch = new LoadingWatch();
            watch.Begin("chart");
            Assert.That(watch.IsStuck(60), Is.False);
        }
    }
}

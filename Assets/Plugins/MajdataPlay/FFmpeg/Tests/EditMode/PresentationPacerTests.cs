using System;
using MajdataPlay.FFmpeg.Internal;
using NUnit.Framework;

#nullable enable
namespace MajdataPlay.Tests.Plugins.FFmpeg
{
    /// <summary>Verifies which video frames are shown for a display rate and a playback speed.</summary>
    public class PresentationPacerTests
    {
        /// <summary>Plays ten seconds and counts the presented and the skipped frames.</summary>
        /// <param name="videoRate">The frame rate of the video.</param>
        /// <param name="displayRate">The refresh rate of the display.</param>
        /// <param name="speed">The playback speed.</param>
        /// <param name="expected">The expected number of presented frames per second.</param>
        [Test]
        [TestCase(24, 60, 1, 24)]
        [TestCase(24, 120, 1, 24)]
        [TestCase(23.976, 59.94, 1, 23.976)]
        [TestCase(25, 60, 1, 25)]
        [TestCase(30, 60, 1, 30)]
        [TestCase(50, 60, 1, 50)]
        [TestCase(60, 60, 1, 60)]
        [TestCase(60, 120, 1, 60)]
        [TestCase(24, 60, 2, 24)]
        [TestCase(60, 120, 2, 60)]
        [TestCase(24, 120, 4, 24)]
        public void PresentsTheNominalRate(double videoRate, double displayRate, double speed, double expected)
        {
            var pacer = new PresentationPacer();
            var random = new Random(1);
            var shown = -1L;
            var count = 0;
            for (var refresh = 0; refresh < displayRate * 10; refresh++)
            {
                // The game never runs at exactly the same moment of a refresh.
                var now = 100 + ((refresh + (random.NextDouble() * 0.1)) / displayRate);
                var due = (long)Math.Floor(((now - 100) * speed * videoRate) + 0.35);
                if (due > shown && pacer.CanPresent(now))
                {
                    pacer.Present(now, 1 / videoRate);
                    shown = due;
                    count++;
                }
            }

            Assert.That(count / 10d, Is.EqualTo(expected).Within(expected * 0.02));
        }
    }
}

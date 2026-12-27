using MajdataPlay.Diagnostics;
using NUnit.Framework;

#nullable enable
namespace MajdataPlay.Tests.Game.Misc.Diagnostics
{
    /// <summary>Verifies the frame times that are logged after a play.</summary>
    public class PlayFrameSummaryTests
    {
        /// <summary>Checks the average, the percentile, the slow frames and that the next play starts again.</summary>
        [Test]
        public void Complete_DescribesTheFramesAndStartsAgain()
        {
            var summary = new PlayFrameSummary();
            for (var i = 0; i < 197; i++)
            {
                summary.Add(10.05, i);
            }
            summary.Add(30, 200);
            summary.Add(500, 201);
            summary.Add(40, 202);

            Assert.That(summary.GetPercentile(0.5), Is.EqualTo(10.1).Within(0.001));
            Assert.That(summary.GetPercentile(0.99), Is.EqualTo(30.1).Within(0.11));
            Assert.That(summary.Complete("none"), Does.StartWith(
                "200 frames, average 12.75 ms, 99% within 30.1 ms, 3 over 25 ms (3 from 200 s), longest 500.0 ms at 201.0 s, 40.0 ms at 202.0 s, 30.0 ms at 200.0 s;").And.EndsWith("video: none"));
            Assert.That(summary.Count, Is.EqualTo(0));

            summary.Add(8, 1);
            summary.AddTiming(4, 10);
            summary.AddTiming(2, 20);
            Assert.That(summary.Complete("none"), Does.StartWith("1 frames, average 8.00 ms, 99% within 8.1 ms, 0 over 25 ms, longest 8.0 ms at 1.0 s, 0.0 ms")
                .And.Contain("main thread 3.0 ms, longest 4.0 ms; GPU 15.0 ms, longest 20.0 ms, 1 over 16.7 ms; video: none"));
        }
    }
}

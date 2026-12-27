using MajdataPlay.Alpha;
using NUnit.Framework;

#nullable enable
namespace MajdataPlay.Tests.Game.Alpha
{
    /// <summary>Checks when a chart with TRAIL needs the last pictures of the screen.</summary>
    public class TrailHistoryTests
    {
        /// <summary>Checks that the pictures are collected shortly before a trail and not during the whole song.</summary>
        /// <param name="time">The time in seconds; the trail is from 10 to 11 seconds.</param>
        /// <param name="needsHistory">Whether pictures are collected.</param>
        /// <param name="hasTrailAhead">Whether the textures are still needed.</param>
        [TestCase(0f, false, true)]
        [TestCase(8.9f, false, true)]
        [TestCase(9.1f, true, true)]
        [TestCase(10.5f, true, true)]
        [TestCase(11.5f, false, false)]
        public void NeedsTrailHistory_OnlyAroundTheTrail(float time, bool needsHistory, bool hasTrailAhead)
        {
            var chart = AlphaSimaiParser.ParseChart("", "", "(120){4}1,,,,,,,,,,,,,,,,,,,,<TRAIL*(True,0.5)>2,,<TRAIL*(False)>3,,,,E");
            var timeline = AlphaSimaiParser.GetTimeline(chart);

            Assert.That(timeline.NeedsTrailHistory(time), Is.EqualTo(needsHistory));
            Assert.That(timeline.HasTrailAhead(time), Is.EqualTo(hasTrailAhead));
        }
    }
}

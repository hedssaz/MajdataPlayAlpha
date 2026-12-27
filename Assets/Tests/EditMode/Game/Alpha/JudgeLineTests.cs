using System.Linq;
using MajdataPlay.Alpha;
using NUnit.Framework;

#nullable enable
namespace MajdataPlay.Tests.Game.Alpha
{
    /// <summary>Checks which styles of JUDGELINE show the judge line.</summary>
    public class JudgeLineTests
    {
        /// <summary>Checks that every style other than 0 brings the line back after it was hidden, with its transition.</summary>
        /// <param name="arguments">The arguments of the second command, at one second.</param>
        /// <param name="halfway">The opacity 0.15 seconds later.</param>
        /// <param name="end">The opacity 0.5 seconds later.</param>
        [TestCase("2,0.3", 0.5f, 1f)]
        [TestCase("1,0.3", 0.5f, 1f)]
        [TestCase("3", 1f, 1f)]
        [TestCase("7,0.3", 0.5f, 1f)]
        [TestCase("65535", 1f, 1f)]
        [TestCase("True,0.3", 0.5f, 1f)]
        [TestCase("0,0.3", 0f, 0f)]
        [TestCase("False", 0f, 0f)]
        public void Style_ShowsTheLine(string arguments, float halfway, float end)
        {
            var chart = AlphaSimaiParser.ParseChart("", "", $"(120){{4}}<JUDGELINE*(0)>1,2,<JUDGELINE*({arguments})>3,4,E");
            var timeline = AlphaSimaiParser.GetTimeline(chart);

            Assert.That(AlphaSimaiParser.GetWarnings(chart).Select(warning => warning.Reason), Is.Empty);
            Assert.That(timeline.DisplayValue("JUDGELINE", 0.99), Is.EqualTo(0f));
            Assert.That(timeline.DisplayValue("JUDGELINE", 1.15), Is.EqualTo(halfway).Within(0.01f));
            Assert.That(timeline.DisplayValue("JUDGELINE", 1.5), Is.EqualTo(end));
        }
    }
}

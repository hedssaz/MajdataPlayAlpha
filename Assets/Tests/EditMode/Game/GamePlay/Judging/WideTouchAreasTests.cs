using MajdataPlay.IO;
using MajdataPlay.Scenes.Game.Judging;
using NUnit.Framework;
using UnityEngine;

#nullable enable
namespace MajdataPlay.Tests.Game.GamePlay.Judging
{
    public sealed class WideTouchAreasTests
    {
        // Centers from the table of the analysis, in ring radii.
        [TestCase(SensorArea.A1, .3829483f, .9245189f, .38293f)]
        [TestCase(SensorArea.A6, -.9245188f, -.3829482f, .38293f)]
        [TestCase(SensorArea.B3, .4262420f, -.1765552f, .322953f)]
        [TestCase(SensorArea.C, 0f, 0f, .415225f)]
        [TestCase(SensorArea.D1, 0f, .8765859f, .415225f)]
        [TestCase(SensorArea.D4, .6198399f, -.6198399f, .415225f)]
        [TestCase(SensorArea.E2, .4596540f, .4596540f, .322953f)]
        [TestCase(SensorArea.E7, -.6485352f, 0f, .322953f)]
        public void Sensors_AreCircles(SensorArea area, float x, float y, float radius)
        {
            var center = new Vector2(x, y);
            for (var i = 0; i < 8; i++)
            {
                var direction = new Vector2(Mathf.Cos(i), Mathf.Sin(i));
                Assert.That(IsOn(center + direction * (radius - .001f), 1), Is.True);
                Assert.That(IsOn(center + direction * (radius + .001f), 1), Is.False);
                Assert.That(IsOn(center + direction * (radius * 2 - .001f), 2), Is.True);
            }

            bool IsOn(Vector2 position, float scale) => (WideTouchAreas.Sensors(position, scale) & (1UL << (int)area)) != 0;
        }

        [Test]
        public void Keys_CoverEveryDirectionOutsideOfTheInnerLimit()
        {
            for (var degrees = 0f; degrees < 360f; degrees += .1f)
            {
                var direction = new Vector2(Mathf.Sin(degrees * Mathf.Deg2Rad), Mathf.Cos(degrees * Mathf.Deg2Rad));
                Assert.That(WideTouchAreas.Keys(direction * .63f), Is.Zero);
                Assert.That(WideTouchAreas.Keys(direction * 3f) & (1u << (int)(degrees / 45f)), Is.Not.Zero, $"{degrees}");
            }
            Assert.That(WideTouchAreas.Keys(new Vector2(.3829f, .9245f)), Is.EqualTo(1u));
        }

        [Test]
        public void Zones_FollowMovedAreas()
        {
            var map = new AreaMap();
            map.Sensors[(int)SensorArea.B1] = ((int)SensorArea.B5, (int)SensorArea.B6);
            var zones = NoteZone.FromAreas(0, 1UL << (int)SensorArea.B6, map);
            Assert.That(zones & NoteZone.Bit(NoteZone.FromTouch(SensorArea.B1)), Is.Not.Zero);
            Assert.That(NoteZone.FromAreas(1u << 7, 0, new AreaMap()),
                Is.EqualTo(NoteZone.Bit(7) | NoteZone.Bit(NoteZone.FromKeyIndex(16)) | NoteZone.Bit(NoteZone.FromKeyIndex(9))),
                "a button belongs to its key and to the heads on both sides");
        }
    }
}

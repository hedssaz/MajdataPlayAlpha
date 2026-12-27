using MajdataPlay.Scenes.Game;
using MajdataPlay.Settings;
using NUnit.Framework;
using UnityEngine;

#nullable enable
namespace MajdataPlay.Tests.Game.Scenes.GameScene
{
    /// <summary>Checks where the pause button is and how it is used.</summary>
    public class PauseUITests
    {
        /// <summary>Checks that a wide screen has the button in the top left corner of the safe area.</summary>
        [Test]
        public void GetButtonArea_WideScreen_IsInTheCorner()
        {
            var area = PauseUI.GetButtonArea(2360, 1640, new Rect(40, 0, 2280, 1600), new Rect(1700, 0, 600, 1640), 0);

            Assert.That(area.xMin, Is.InRange(41f, 90f));
            Assert.That(area.yMax, Is.InRange(1550f, 1599f));
            // The ring has the radius 4.8 of 5.4 and stands in the center or at the left edge.
            Assert.That(DistanceToCircle(area, new Vector2(820, 820)), Is.GreaterThan(820f));
        }

        /// <summary>Checks that a tall screen has the button on the sub display, away from the ring.</summary>
        [Test]
        public void GetButtonArea_TallScreen_IsOnTheSubDisplay()
        {
            var subDisplay = new Rect(0, 1677, 1640, 683);

            var area = PauseUI.GetButtonArea(1640, 2360, new Rect(0, 0, 1640, 2360), subDisplay, 0);

            Assert.That(subDisplay.Contains(area.min) && subDisplay.Contains(area.max), Is.True);
            Assert.That(DistanceToCircle(area, new Vector2(820, 820)), Is.GreaterThan(820f + 400f));
        }

        /// <summary>Checks that the corner is used where the sub display is missing or outside the screen.</summary>
        [Test]
        public void GetButtonArea_TallScreenWithoutSubDisplay_IsInTheCorner()
        {
            var safeArea = new Rect(0, 0, 1080, 1920);
            var corner = PauseUI.GetButtonArea(1080, 1920, safeArea, default, 0);

            Assert.That(corner.xMin, Is.InRange(1f, 50f));
            Assert.That(corner.yMax, Is.InRange(1870f, 1919f));
            Assert.That(PauseUI.GetButtonArea(1080, 1920, safeArea, new Rect(0, 1900, 1080, 450), 0), Is.EqualTo(corner));
        }

        /// <summary>Checks that the notice in the corner of the frame is only hidden where the button is in the same place.</summary>
        /// <param name="ringLeft">The left edge of the ring.</param>
        /// <param name="expected">Whether the button is on the notice.</param>
        [TestCase(0f, true)]
        [TestCase(360f, false)]
        public void IsOnNotice_WideScreen_DependsOnTheRing(float ringLeft, bool expected)
        {
            var button = PauseUI.GetButtonArea(2360, 1640, new Rect(0, 0, 2360, 1640), default, 0);

            Assert.That(PauseUI.IsOnNotice(button, new Rect(ringLeft, 0, 1640, 1640)), Is.EqualTo(expected));
        }

        /// <summary>Checks how the button is used on wide and tall screens.</summary>
        /// <param name="option">The setting.</param>
        /// <param name="width">The screen width.</param>
        /// <param name="height">The screen height.</param>
        /// <param name="expected">The expected use.</param>
        [TestCase(PauseTriggerOption.Auto, 2360, 1640, PauseTriggerOption.Tap)]
        [TestCase(PauseTriggerOption.Auto, 1640, 2360, PauseTriggerOption.Hold)]
        [TestCase(PauseTriggerOption.Auto, 1000, 1000, PauseTriggerOption.Hold)]
        [TestCase(PauseTriggerOption.Hold, 2360, 1640, PauseTriggerOption.Hold)]
        [TestCase(PauseTriggerOption.Tap, 1640, 2360, PauseTriggerOption.Tap)]
        [TestCase(PauseTriggerOption.DoubleTap, 1640, 2360, PauseTriggerOption.DoubleTap)]
        public void SelectTrigger_FollowsTheScreen(PauseTriggerOption option, int width, int height, PauseTriggerOption expected)
        {
            Assert.That(PauseUI.SelectTrigger(option, width, height), Is.EqualTo(expected));
        }

        /// <summary>Checks that the frame rate is beside the ring, or hidden when the ring is too large for that.</summary>
        /// <param name="width">The screen width; the height is 1640.</param>
        /// <param name="scale">The size of the ring relative to the screen height.</param>
        /// <param name="expected">Whether the text would be on the ring.</param>
        [TestCase(2360, 1f, false)]
        [TestCase(2187, 1f, false)]
        [TestCase(1968, 1f, false)]
        [TestCase(2360, 1.5f, true)]
        public void FrameRate_IsNotOnTheRing(int width, float scale, bool expected)
        {
            const int height = 1640;
            var size = Vector2.one * (height * scale);
            var ring = new Rect((new Vector2(width, height) - size) / 2, size);
            Assert.That(FrameRateLabel.CoversRing(new Rect(0, 0, width, height), ring, height / 1080f), Is.EqualTo(expected));
        }

        /// <summary>Gets how far the nearest point of an area is from the center of a circle.</summary>
        private static float DistanceToCircle(Rect area, Vector2 center)
        {
            var nearest = new Vector2(Mathf.Clamp(center.x, area.xMin, area.xMax), Mathf.Clamp(center.y, area.yMin, area.yMax));
            return Vector2.Distance(nearest, center);
        }
    }
}

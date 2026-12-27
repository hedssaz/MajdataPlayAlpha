using System.Collections;
using MajdataPlay.Alpha;
using MajdataPlay.IO;
using MajdataPlay.Numerics;
using MajdataPlay.Scenes.Game.Buffers;
using MajdataPlay.Scenes.Game.Notes.Controllers;
using MajdataPlay.Tests.Game.Notes.PlayMode.Support;
using NUnit.Framework;
using UnityEngine.TestTools;

#nullable enable
namespace MajdataPlay.Tests.Game.Notes.PlayMode
{
    /// <summary>
    /// Covers the input that only Alpha charts have: heads in a D area, which two buttons can press, and noise zones, which
    /// switch areas off. Both have to use the time at which a press happened, not the time of the frame.
    /// </summary>
    public class AlphaPressTimeTests
    {
        /// <summary>The length of a frame of the test in seconds.</summary>
        private const float FrameSec = 0.1f;

        /// <summary>The gameplay objects of the current test.</summary>
        private GameplayRig _rig = null!;

        /// <summary>Gets the note manager under test.</summary>
        private NoteManager Manager => _rig.NoteManager;

        /// <summary>Builds the gameplay objects and lets Unity run their Start messages.</summary>
        /// <returns>The setup coroutine.</returns>
        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _rig = new GameplayRig();
            yield return null;
        }

        /// <summary>Destroys the gameplay objects and restores the global state.</summary>
        [TearDown]
        public void TearDown()
        {
            AlphaSimaiParser.Clear();
            _rig.Dispose();
        }

        /// <summary>Checks that both buttons beside a D area press its head, each with the time of its press.</summary>
        /// <param name="button">The pressed button.</param>
        /// <param name="isAccepted">Whether the head of D1 accepts it.</param>
        [TestCase(ButtonZone.A1, true)]
        [TestCase(ButtonZone.A8, true)]
        [TestCase(ButtonZone.A2, false)]
        public void DHead_UsesThePressTimeOfBothButtons(ButtonZone button, bool isAccepted)
        {
            StepTo(1f, () => _rig.SetButton(button, SwitchStatus.Off, SwitchStatus.On, TicksAt(0.94f)));

            using var scope = Manager.AlphaInput(1, false);
            Assert.That(Manager.IsButtonClickedInThisFrame(ButtonZone.A1), Is.EqualTo(isAccepted));
            Assert.That(Manager.TryUseButtonClickEvent(ButtonZone.A1, 1f, out var seconds), Is.EqualTo(isAccepted));
            Assert.That(seconds, Is.EqualTo(isAccepted ? 0.94f : 1f).Within(1e-4f));
            Assert.That(Manager.TryUseButtonClickEvent(ButtonZone.A1, 1f, out _), Is.False);
        }

        /// <summary>Checks that a press outside the window of a D head is left for the note of the button.</summary>
        [Test]
        public void DHead_LeavesAPressItCanNotUse()
        {
            StepTo(1f, () => _rig.SetButton(ButtonZone.A1, SwitchStatus.Off, SwitchStatus.On, TicksAt(0.94f)));

            using (Manager.AlphaInput(1, false))
            {
                Assert.That(Manager.TryUseButtonClickEvent(ButtonZone.A1, 1f, out _, new Range<float>(0.95f, 2f)), Is.False);
            }
            Assert.That(Manager.TryUseButtonClickEvent(ButtonZone.A1, 1f, out var seconds), Is.True);
            Assert.That(seconds, Is.EqualTo(0.94f).Within(1e-4f));
        }

        /// <summary>Checks a press shortly before and after the end of a noise zone, both read in the frame after it.</summary>
        /// <param name="pressSec">The chart time of the press. The zone covers B1 and A1 until 1 s.</param>
        /// <param name="isAccepted">Whether the press counts.</param>
        [TestCase(0.97f, false)]
        [TestCase(1.02f, true)]
        public void NoiseZone_IsComparedWithThePressTime(float pressSec, bool isAccepted)
        {
            AlphaSimaiParser.Activate(AlphaSimaiParser.ParseChart("", "", "(120){4}XB1[#1]/XA1[#1],,,,1,E"));
            StepTo(1.05f, () =>
            {
                _rig.SetSensor(SensorArea.B1, SwitchStatus.Off, SwitchStatus.On, TicksAt(pressSec));
                _rig.SetButton(ButtonZone.A1, SwitchStatus.Off, SwitchStatus.On, TicksAt(pressSec));
            });

            Assert.That(Manager.IsSensorClickedInThisFrame(SensorArea.B1), Is.EqualTo(isAccepted));
            Assert.That(Manager.TryUseSensorClickEvent(SensorArea.B1, 1.05f, out _), Is.EqualTo(isAccepted));
            Assert.That(Manager.TryUseButtonClickEvent(ButtonZone.A1, 1.05f, out _), Is.EqualTo(isAccepted));
        }

        /// <summary>Checks that a tap with a D head gets the difference to the press and not to the frame.</summary>
        [Test]
        public void DHeadTap_IsJudgedAtThePressTime()
        {
            var info = GameplayRig.TapInfo(timing: 1f);
            var tap = _rig.SpawnTap(new TapPoolingInfo
            {
                StartPos = 1,
                Timing = 1f,
                AppearTiming = 0f,
                Speed = info.Speed,
                NoteSortOrder = info.NoteSortOrder,
                AlphaExpression = "1d",
                AlphaTimeline = AlphaSimaiParser.Current,
                QueueInfo = new TapQueueInfo { Index = 0, KeyIndex = 9 },
            });
            StepTo(1.03f, () => _rig.SetButton(ButtonZone.A8, SwitchStatus.Off, SwitchStatus.On, TicksAt(1.001f)));

            Assert.That(PrivateMember.GetField<bool>(tap, "IsJudged"), Is.True);
            Assert.That(PrivateMember.GetField<float>(tap, "JudgeDiff"), Is.EqualTo(1f).Within(0.2f), "milliseconds");
        }

        /// <summary>Runs two frames before the given time, so that presses can be mapped, and then that frame.</summary>
        /// <param name="seconds">The chart time of the last frame.</param>
        /// <param name="setInput">Sets the input of the last frame.</param>
        private void StepTo(float seconds, System.Action setInput)
        {
            _rig.Step(seconds - (2 * FrameSec), TicksAt(seconds - (2 * FrameSec)));
            _rig.Step(seconds - FrameSec, TicksAt(seconds - FrameSec));
            setInput();
            _rig.Step(seconds, TicksAt(seconds));
        }

        /// <summary>Converts a chart time to the input clock of the test, which starts at 10 s.</summary>
        /// <param name="seconds">The chart time.</param>
        /// <returns>The ticks.</returns>
        private static long TicksAt(float seconds)
        {
            return (long)((10 + (double)seconds) * InputClock.Frequency);
        }
    }
}

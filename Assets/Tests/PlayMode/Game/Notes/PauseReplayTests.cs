using System.Collections;
using System.Collections.Generic;
using System.Text;
using MajdataPlay.IO;
using MajdataPlay.Scenes.Game;
using MajdataPlay.Scenes.Game.Notes;
using MajdataPlay.Scenes.Game.Notes.Behaviours;
using MajdataPlay.Tests.Game.Notes.PlayMode.Support;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

#nullable enable
namespace MajdataPlay.Tests.Game.Notes.PlayMode
{
    /// <summary>
    /// Checks that notes look the same when the song is set back after a pause as they did the first time, and that they
    /// are judged afterwards as if there had been no pause.
    /// </summary>
    public class PauseReplayTests
    {
        /// <summary>The time between two compared frames.</summary>
        private const float FrameSec = 0.05f;

        /// <summary>The gameplay objects of the current test.</summary>
        private GameplayRig _rig = null!;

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
            GamePause.IsReplaying = false;
            _rig.Dispose();
        }

        /// <summary>Checks a tap, a star head and an EX tap.</summary>
        /// <param name="isStar">Whether the note is a star head.</param>
        /// <param name="isEx">Whether the note is an EX note.</param>
        /// <returns>The test coroutine.</returns>
        [UnityTest]
        public IEnumerator Tap_LooksTheSameAndIsJudged([Values] bool isStar, [Values] bool isEx)
        {
            _rig.UserSettings.Game.StarRotation = false;
            var tap = _rig.SpawnTap(GameplayRig.TapInfo(timing: 1f, isStar: isStar, isEx: isEx));
            yield return null;

            ReplayAndCompare(0.95f);
            Assert.That(tap.State, Is.EqualTo(NoteStatus.Running));
            _rig.SetButton(ButtonZone.A1, SwitchStatus.Off, SwitchStatus.On);
            _rig.Step(1f);

            Assert.That(tap.State, Is.EqualTo(NoteStatus.End));
            Assert.That(_rig.Counter.JudgeStats.TapCriticalCount, Is.EqualTo(1));
        }

        /// <summary>Checks a hold before its head is judged.</summary>
        /// <returns>The test coroutine.</returns>
        [UnityTest]
        public IEnumerator Hold_LooksTheSame()
        {
            _rig.SpawnHold(GameplayRig.HoldInfo(timing: 1f, length: 0.5f, isEx: true));
            yield return null;

            ReplayAndCompare(0.95f);
        }

        /// <summary>Checks that a pause in the middle of a hold does not count as a release.</summary>
        /// <returns>The test coroutine.</returns>
        [UnityTest]
        public IEnumerator Hold_KeepsItsStateInTheMiddle()
        {
            var hold = _rig.SpawnHold(GameplayRig.HoldInfo(timing: 1f, length: 1f));
            yield return null;
            Play(0f, 0.95f);
            _rig.SetButton(ButtonZone.A1, SwitchStatus.Off, SwitchStatus.On);
            _rig.Step(1f);
            for (var i = 1; i < 10; i++)
            {
                _rig.Step(1f + (i * FrameSec));
            }

            Replay(0.2f, 1.45f);
            Assert.That(hold.State, Is.Not.EqualTo(NoteStatus.End));
            for (var i = 10; i < 26; i++)
            {
                _rig.Step(1f + (i * FrameSec));
            }

            Assert.That(hold.State, Is.EqualTo(NoteStatus.End));
            Assert.That(_rig.Counter.JudgeStats.HoldCriticalCount, Is.EqualTo(1));
        }

        /// <summary>Checks a touch.</summary>
        /// <returns>The test coroutine.</returns>
        [UnityTest]
        public IEnumerator Touch_LooksTheSame()
        {
            _rig.SpawnTouch(GameplayRig.TouchInfo(SensorArea.C, timing: 1f));
            yield return null;

            ReplayAndCompare(0.95f);
        }

        /// <summary>Checks a touch hold before its head is judged.</summary>
        /// <returns>The test coroutine.</returns>
        [UnityTest]
        public IEnumerator TouchHold_LooksTheSame()
        {
            _rig.SpawnTouchHold(GameplayRig.TouchHoldInfo(SensorArea.C, timing: 1f, length: 0.5f));
            yield return null;

            ReplayAndCompare(0.95f);
        }

        /// <summary>Checks a slide whose star has moved half of the way.</summary>
        /// <returns>The test coroutine.</returns>
        [UnityTest]
        public IEnumerator Slide_LooksTheSame()
        {
            var slide = _rig.SpawnSlide<SlideDrop>(_rig.CreateSlideTemplate("line3"));
            Init(slide);
            yield return null;
            _rig.RegisterSlides((slide, -0.5f));

            ReplayAndCompare(1.45f);
        }

        /// <summary>Checks a wifi slide whose stars have moved half of the way.</summary>
        /// <returns>The test coroutine.</returns>
        [UnityTest]
        public IEnumerator Wifi_LooksTheSame()
        {
            var wifi = _rig.SpawnSlide<WifiDrop>(NoteTemplates.Wifi(_rig.Templates, _rig.StarTemplate));
            Init(wifi);
            yield return null;
            _rig.RegisterSlides((wifi, -0.5f));

            ReplayAndCompare(1.45f);
        }

        /// <summary>Sets a slide that appears before 0.5 s and is slid from 1 s to 2 s.</summary>
        /// <param name="slide">The slide.</param>
        private static void Init(SlideBase slide)
        {
            slide.StartPos = 1;
            slide.Timing = 0.5f;
            slide.StartTiming = 1f;
            slide.Length = 1f;
            slide.Speed = 7.5f;
            slide.SortOrder = 50;
            slide.Init();
        }

        /// <summary>Plays to a time, sets the song back to the start and compares every frame up to that time.</summary>
        /// <param name="pausedAt">The time of the pause.</param>
        private void ReplayAndCompare(float pausedAt)
        {
            var first = Play(0f, pausedAt);
            var second = Replay(0f, pausedAt);
            Assert.That(first[^1], Is.Not.Empty);
            for (var i = 0; i < first.Count; i++)
            {
                Assert.That(second[i], Is.EqualTo(first[i]), $"at {i * FrameSec:F2} s");
            }
        }

        /// <summary>Runs normal frames.</summary>
        /// <param name="from">The first time.</param>
        /// <param name="to">The last time.</param>
        /// <returns>What was visible in each frame.</returns>
        private List<string> Play(float from, float to)
        {
            var frames = new List<string>();
            for (var i = 0; from + (i * FrameSec) <= to + 0.001f; i++)
            {
                _rig.Step(from + (i * FrameSec));
                frames.Add(Describe());
            }
            return frames;
        }

        /// <summary>Runs the frames of a replay, in which the manager updates only the notes.</summary>
        /// <param name="from">The first time.</param>
        /// <param name="to">The time of the pause.</param>
        /// <returns>What was visible in each frame.</returns>
        private List<string> Replay(float from, float to)
        {
            var frames = new List<string>();
            GamePause.IsReplaying = true;
            for (var i = 0; from + (i * FrameSec) <= to + 0.001f; i++)
            {
                _rig.Controller.ThisFrameSec = from + (i * FrameSec);
                _rig.NoteManager.OnUpdate();
                _rig.NoteManager.OnLateUpdate();
                frames.Add(Describe());
            }
            GamePause.IsReplaying = false;
            return frames;
        }

        /// <summary>Describes the visible sprites.</summary>
        /// <returns>The name, place and size of each visible sprite.</returns>
        private string Describe()
        {
            var text = new StringBuilder();
            var renderers = Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.InstanceID);
            foreach (var renderer in renderers)
            {
                var place = renderer.transform;
                if (!renderer.enabled || renderer.forceRenderingOff || renderer.color.a < 0.001f ||
                    renderer.gameObject.layer == MajEnv.HIDDEN_LAYER || Mathf.Abs(place.lossyScale.x) < 0.001f)
                {
                    continue;
                }
                text.AppendLine($"{renderer.name} {Round(place.position)} {Round(place.lossyScale)} {Round(renderer.size)} " +
                                $"{place.eulerAngles.z:F1} {renderer.color.a:F2}");
            }
            return text.ToString();
        }

        /// <summary>Formats the visible part of a vector without a negative zero.</summary>
        /// <param name="value">The vector.</param>
        /// <returns>The text.</returns>
        private static string Round(Vector2 value)
        {
            return $"({Mathf.Round(value.x * 1000f) + 0f:F0},{Mathf.Round(value.y * 1000f) + 0f:F0})";
        }
    }
}

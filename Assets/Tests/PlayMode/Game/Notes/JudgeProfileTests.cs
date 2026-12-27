using System;
using System.Collections;
using System.Text;
using MajdataPlay.IO;
using MajdataPlay.Scenes.Game.Judging;
using MajdataPlay.Scenes.Game.Notes;
using MajdataPlay.Scenes.Game.Notes.Behaviours;
using MajdataPlay.Settings;
using MajdataPlay.Tests;
using MajdataPlay.Tests.Game.Notes.PlayMode.Support;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

#nullable enable
namespace MajdataPlay.Tests.Game.Notes.PlayMode
{
    /// <summary>Plays real notes in the arcade and the mobile judge profile.</summary>
    public sealed class JudgeProfileTests
    {
        const float Frame = 1 / 60f;

        GameplayRig _rig = null!;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _rig = new GameplayRig();
            NoteTestEnvironment.SetDeltaTime(Frame);
            yield return null;
        }

        [TearDown]
        public void TearDown() => _rig.Dispose();

        static JudgeGrade ResultOf(NoteDrop note) => PrivateMember.GetField<JudgeGrade>(note, "JudgeResult");

        static int Rank(JudgeGrade grade) => Math.Abs(grade - JudgeGrade.Perfect);

        /// <summary>A finger inside the ring that points to a key but does not reach its arcade area.</summary>
        static PointerContact BesideKey(int key, bool hasBegun, int id = 1)
        {
            var angle = (45f * key - 22.5f) * Mathf.Deg2Rad;
            return new PointerContact
            {
                Id = id,
                IsOnField = true,
                HasBegun = hasBegun,
                Position = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * (.7f * JudgeProfiles.Ring)
            };
        }

        [UnityTest]
        public IEnumerator Tap_BesideItsArcadeArea([Values] JudgeProfileOption profile, [Values] bool isMine)
        {
            _rig.SetJudgeProfile(profile);
            var tap = _rig.SpawnTap(GameplayRig.TapInfo(startPos: 3, isMine: isMine));
            yield return null;
            Play(.8f, 1.3f, seconds =>
            {
                if (seconds >= .999f && seconds < 1.1f)
                {
                    _rig.AddContact(BesideKey(3, seconds < 1.001f + Frame / 2));
                }
            });
            Assert.That(tap.State, Is.EqualTo(NoteStatus.End));
            var isHit = profile != JudgeProfileOption.Arcade && !isMine;
            Assert.That(ResultOf(tap), Is.EqualTo(isHit || isMine ? JudgeGrade.Perfect : JudgeGrade.Miss));
        }

        [UnityTest]
        public IEnumerator Touch_BesideItsArcadeArea([Values(JudgeProfileOption.Arcade, JudgeProfileOption.Mobile)] JudgeProfileOption profile)
        {
            _rig.SetJudgeProfile(profile);
            var touch = _rig.SpawnTouch(GameplayRig.TouchInfo(SensorArea.B3));
            yield return null;
            var center = WideTouchAreas.Center(SensorArea.B3) + new Vector2(0, .3f);
            Play(.8f, 1.5f, seconds =>
            {
                if (seconds >= .999f && seconds < 1.1f)
                {
                    _rig.AddContact(new PointerContact { Id = 4, IsOnField = true, HasBegun = seconds < 1.001f + Frame / 2, Position = center * JudgeProfiles.Ring });
                }
            });
            Assert.That(ResultOf(touch), Is.EqualTo(profile == JudgeProfileOption.Mobile ? JudgeGrade.Perfect : JudgeGrade.Miss));
        }

        [UnityTest]
        public IEnumerator Hold_IsHeldFromBesideItsArcadeArea()
        {
            _rig.SetJudgeProfile(JudgeProfileOption.Mobile);
            var hold = _rig.SpawnHold(GameplayRig.HoldInfo(startPos: 2));
            yield return null;
            Play(.8f, 2.2f, seconds =>
            {
                if (seconds >= .999f && seconds < 2f)
                {
                    _rig.AddContact(BesideKey(2, seconds < 1.001f + Frame / 2));
                }
            });
            Assert.That(hold.State, Is.EqualTo(NoteStatus.End));
            Assert.That(ResultOf(hold), Is.EqualTo(JudgeGrade.Perfect));
        }

        /// <summary>Releases a hold of one second in its middle and never presses it again when the release is too long.</summary>
        [UnityTest]
        public IEnumerator Hold_Releases([Values(JudgeModeOption.Modern, JudgeModeOption.Classic)] JudgeModeOption mode)
        {
            _rig.UserSettings.Judge.Mode = mode;
            var table = new StringBuilder($"{mode} hold of 1 s, one release in the middle: length, arcade, mobile\n");
            var time = 1f;
            foreach (var release in new[] { 0f, .1f, .2f, .3f, .4f, .5f })
            {
                var grades = new JudgeGrade[2];
                for (var i = 0; i < 2; i++)
                {
                    _rig.SetJudgeProfile(i == 0 ? JudgeProfileOption.Arcade : JudgeProfileOption.Mobile);
                    var head = time;
                    // A new note object, since those in use read the profile when they were made.
                    var hold = _rig.SpawnHold(GameplayRig.HoldInfo(startPos: 2, timing: head, index: Index(ref _holdIndex)));
                    yield return null;
                    var wasOn = false;
                    Play(head - .3f, head + 1.6f, seconds =>
                    {
                        var position = seconds - head;
                        var isOn = position > -.001f && position < 1.001f && !(position > .4f && position < .4f + release);
                        SetSensor(SensorArea.A2, wasOn, isOn);
                        wasOn = isOn;
                    });
                    Assert.That(hold.State, Is.EqualTo(NoteStatus.End));
                    grades[i] = ResultOf(hold);
                    time += 2f;
                }
                table.AppendLine($"{release * 1000:f0} ms | {grades[0]} | {grades[1]}");
                Assert.That(Rank(grades[1]), Is.LessThanOrEqualTo(Rank(grades[0])), $"{release}");
                if (release < .299f)
                {
                    Assert.That(grades[1], Is.EqualTo(JudgeGrade.Perfect), $"{release}");
                }
            }
            TestContext.WriteLine(table);
        }

        /// <summary>Finishes a slide of one second at different times.</summary>
        [UnityTest]
        public IEnumerator Slide_FinishTimes([Values(JudgeModeOption.Modern, JudgeModeOption.Classic)] JudgeModeOption mode)
        {
            _rig.UserSettings.Judge.Mode = mode;
            var table = new StringBuilder();
            for (var offset = -900; offset <= 800; offset += 50)
            {
                var grades = new JudgeGrade[2];
                var length = 0f;
                for (var i = 0; i < 2; i++)
                {
                    _rig.SetJudgeProfile(i == 0 ? JudgeProfileOption.Arcade : JudgeProfileOption.Mobile);
                    var slide = CreateSlide();
                    length = PrivateMember.GetProperty<float>(slide, "PathLength");
                    yield return null;
                    var end = 2f + offset / 1000f;
                    var previous = -1;
                    Play(.4f, 3f, seconds =>
                    {
                        var area = seconds < end - .2f ? 0 : seconds < end - .1f ? 1 : seconds < end - .001f ? 2 : 3;
                        // The first area starts with the slide, the last one is reached at the end time.
                        for (var x = 0; x < 3; x++)
                        {
                            SetSensor(SensorArea.A1 + x, previous == x + 1, area == x + 1);
                        }
                        previous = area;
                    });
                    Assert.That(slide.IsEnded, Is.True);
                    grades[i] = ResultOf(slide);
                    UnityEngine.Object.Destroy(slide.gameObject);
                }
                if (table.Length == 0)
                {
                    table.AppendLine($"{mode} slide of 1 s and {length:f2} R: finished at end + ms, arcade, mobile");
                }
                table.AppendLine($"{offset} | {grades[0]} | {grades[1]}");
                Assert.That(Rank(grades[1]), Is.LessThanOrEqualTo(Rank(grades[0])), $"{offset}");
                if (Math.Abs(offset) < 380)
                {
                    Assert.That(grades[1], Is.EqualTo(JudgeGrade.Perfect), $"{offset}");
                }
            }
            TestContext.WriteLine(table);
        }

        [UnityTest]
        public IEnumerator Slide_LargerAreasNeverTakeLonger()
        {
            _rig.SetJudgeProfile(JudgeProfileOption.Mobile);
            var slide = CreateSlide();
            yield return null;
            var previous = -1;
            // The finger stays inside the round area of A1 after it left the arcade area.
            var position = WideTouchAreas.Center(SensorArea.A1);
            Play(.4f, 1.9f, seconds =>
            {
                var area = seconds < 1f ? 0 : seconds < 1.3f ? 1 : seconds < 1.6f ? 2 : 3;
                for (var x = 0; x < 3; x++)
                {
                    SetSensor(SensorArea.A1 + x, previous == x + 1, area == x + 1);
                }
                previous = area;
                _rig.AddContact(new PointerContact { Id = 1, IsOnField = true, HasBegun = seconds < .41f, Position = position * JudgeProfiles.Ring });
            });
            Assert.That(slide.IsFinished, Is.True);
        }

        long _holdIndex;

        static long Index(ref long value) => value++;

        SlideDrop CreateSlide()
        {
            var slide = _rig.SpawnSlide<SlideDrop>(_rig.CreateSlideTemplate("line3"));
            slide.StartPos = 1;
            slide.Timing = .5f;
            slide.StartTiming = 1f;
            slide.Length = 1f;
            slide.Speed = 7.5f;
            slide.Init();
            _rig.RegisterSlides((slide, .3f));
            return slide;
        }

        void SetSensor(SensorArea area, bool wasOn, bool isOn) =>
            _rig.SetSensor(area, wasOn ? SwitchStatus.On : SwitchStatus.Off, isOn ? SwitchStatus.On : SwitchStatus.Off);

        void Play(float from, float to, Action<float> setInput)
        {
            for (var frame = 0; from + frame * Frame < to; frame++)
            {
                setInput(from + frame * Frame);
                _rig.Step(from + frame * Frame);
            }
            _rig.ClearInput();
        }
    }
}

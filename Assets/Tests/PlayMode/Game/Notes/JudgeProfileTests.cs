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

        /// <summary>Starts over, since the updaters only take the notes of one song.</summary>
        IEnumerator Restart(JudgeProfileOption profile, JudgeModeOption mode)
        {
            _rig.Dispose();
            yield return SetUp();
            _rig.UserSettings.Judge.Mode = mode;
            _rig.SetJudgeProfile(profile);
        }

        [TearDown]
        public void TearDown() => _rig.Dispose();

        static JudgeGrade ResultOf(NoteDrop note) => PrivateMember.GetField<JudgeGrade>(note, "JudgeResult");

        /// <summary>Gets the bit of an area from A1 to C in <see cref="PointerContact.Areas"/>.</summary>
        static ulong AreaBit(SensorArea area) => 1UL << (12 + (int)area);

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
            var table = new StringBuilder($"{mode} hold of 1 s, one release in the middle: length, arcade, mobile\n");
            foreach (var release in new[] { 0f, .1f, .2f, .3f, .4f, .5f })
            {
                var grades = new JudgeGrade[2];
                for (var i = 0; i < 2; i++)
                {
                    yield return Restart(i == 0 ? JudgeProfileOption.Arcade : JudgeProfileOption.Mobile, mode);
                    const float head = 1f;
                    var hold = _rig.SpawnHold(GameplayRig.HoldInfo(startPos: 2));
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
                }
                table.AppendLine($"{release * 1000:f0} ms | {grades[0]} | {grades[1]}");
                Assert.That(Rank(grades[1]), Is.LessThanOrEqualTo(Rank(grades[0])), $"{release}: {grades[0]}, {grades[1]}");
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
            var table = new StringBuilder();
            for (var offset = -900; offset <= 800; offset += 50)
            {
                var grades = new JudgeGrade[2];
                var length = 0f;
                for (var i = 0; i < 2; i++)
                {
                    yield return Restart(i == 0 ? JudgeProfileOption.Arcade : JudgeProfileOption.Mobile, mode);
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
                    Assert.That(slide.IsEnded, Is.True, $"{offset}");
                    grades[i] = ResultOf(slide);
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

        /// <summary>Leaves a straight slide or a wifi slide to the opposite key, which are 2 R long, before its end.</summary>
        /// <param name="isWifi">Whether it is a wifi slide.</param>
        /// <param name="areas">The number of areas that the finger reaches.</param>
        [UnityTest]
        public IEnumerator Slide_Unfinished([Values] bool isWifi, [Values(2, 3)] int areas)
        {
            // Good needs less than 1.04 R to be left. The straight slide has 5 areas, so 3 of them leave half of the way. The wifi has 4, so 2 do.
            var expected = areas == 3 || isWifi ? JudgeGrade.LateGood : JudgeGrade.Miss;
            for (var i = 0; i < 2; i++)
            {
                yield return Restart(i == 0 ? JudgeProfileOption.Arcade : JudgeProfileOption.Mobile, JudgeModeOption.Modern);
                SlideBase slide = isWifi
                    ? _rig.SpawnSlide<WifiDrop>(NoteTemplates.Wifi(_rig.Templates, _rig.StarTemplate))
                    : _rig.SpawnSlide<SlideDrop>(_rig.CreateSlideTemplate("line5", endPos: 5));
                slide.StartPos = 1;
                slide.EndPos = 5;
                InitSlide(slide);
                Assert.That(PrivateMember.GetProperty<float>(slide, "PathLength"), Is.EqualTo(2f).Within(.01f));
                yield return null;
                var steps = isWifi
                    ? new[] { new[] { SensorArea.A1 }, new[] { SensorArea.B8, SensorArea.B1, SensorArea.B2 }, new[] { SensorArea.B7, SensorArea.C, SensorArea.B3 } }
                    : new[] { new[] { SensorArea.A1 }, new[] { SensorArea.B1 }, new[] { SensorArea.C } };
                var previous = -1;
                Play(.4f, 3f, seconds =>
                {
                    var step = seconds < 1f ? -1 : (int)((seconds - 1f) / .1f);
                    for (var x = 0; x < areas; x++)
                    {
                        foreach (var area in steps[x])
                        {
                            SetSensor(area, previous == x, step == x);
                        }
                    }
                    previous = step;
                });
                Assert.That(slide.IsEnded, Is.True);
                var isLastAreaLeft = slide.QueueRemaining == 1;
                Assert.That(ResultOf(slide), Is.EqualTo(i == 1 ? expected : isLastAreaLeft ? JudgeGrade.LateGood : JudgeGrade.Miss));
            }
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

        /// <summary>
        /// In the touchscreen profile a finger that rests between the arcade areas of A1 and A2 does nothing. One that moves there
        /// traces the slide.
        /// </summary>
        [UnityTest]
        public IEnumerator Slide_FingersThatUseLargerAreas([Values(JudgeProfileOption.TouchScreen, JudgeProfileOption.Mobile)] JudgeProfileOption profile,
            [Values] bool isTracing)
        {
            _rig.SetJudgeProfile(profile);
            var slide = CreateSlide();
            yield return null;
            var start = WideTouchAreas.Center(SensorArea.A1);
            var center = WideTouchAreas.Center(SensorArea.A2);
            // Inside the circle of A2, but the test does not press its arcade area.
            var beside = center + (start - center).normalized * (JudgeProfiles.CircleRadiusA * .9f);
            Play(.4f, 1.9f, seconds =>
            {
                var isMoved = !isTracing || seconds >= 1.2f;
                SetSensor(SensorArea.A1, seconds > .41f && !(isTracing && seconds >= 1.22f), !isMoved || !isTracing);
                _rig.AddContact(new PointerContact
                {
                    Id = 1, IsOnField = true, HasBegun = seconds < .41f, Position = (isMoved ? beside : start) * JudgeProfiles.Ring,
                    Areas = isMoved && isTracing ? 0 : AreaBit(SensorArea.A1)
                });
            });
            Assert.That(slide.QueueRemaining, Is.EqualTo(isTracing || profile == JudgeProfileOption.Mobile ? 2 : 3));
        }

        /// <summary>One finger on B1 hits all touches of one time around it, but not a later one.</summary>
        [UnityTest]
        public IEnumerator TouchGroup_IsHitWithOneFinger([Values(JudgeProfileOption.Arcade, JudgeProfileOption.Mobile)] JudgeProfileOption profile)
        {
            _rig.SetJudgeProfile(profile);
            var areas = new[] { SensorArea.B1, SensorArea.B2, SensorArea.B8, SensorArea.E1, SensorArea.C };
            var touches = Array.ConvertAll(areas, x => _rig.SpawnTouch(GameplayRig.TouchInfo(x)));
            var later = _rig.SpawnTouch(GameplayRig.TouchInfo(SensorArea.E2, timing: 1.1f));
            yield return null;
            Play(.8f, 1.06f, seconds =>
            {
                var isOn = seconds > .999f;
                if (isOn)
                {
                    var hasBegun = seconds < 1.001f + Frame / 2;
                    SetSensor(SensorArea.B1, !hasBegun, true);
                    _rig.AddContact(new PointerContact
                    {
                        Id = 4, IsOnField = true, HasBegun = hasBegun, Position = WideTouchAreas.Center(SensorArea.B1) * JudgeProfiles.Ring,
                        Areas = AreaBit(SensorArea.B1),
                        ClickedAreas = hasBegun ? AreaBit(SensorArea.B1) : 0
                    });
                }
            });
            Assert.That(touches[0].State, Is.EqualTo(NoteStatus.End));
            for (var i = 1; i < touches.Length; i++)
            {
                Assert.That(touches[i].State == NoteStatus.End, Is.EqualTo(profile == JudgeProfileOption.Mobile), $"{areas[i]}");
            }
            Assert.That(later.State, Is.Not.EqualTo(NoteStatus.End));
        }

        /// <summary>Presses in the arcade areas get the same results in the touchscreen profile as in the arcade.</summary>
        [UnityTest]
        public IEnumerator TouchScreen_HasTheTimesOfTheArcade([Values(JudgeModeOption.Modern, JudgeModeOption.Classic)] JudgeModeOption mode)
        {
            for (var offset = -900; offset <= 750; offset += 75)
            {
                var grades = new JudgeGrade[2, 3];
                for (var i = 0; i < 2; i++)
                {
                    yield return Restart(i == 0 ? JudgeProfileOption.Arcade : JudgeProfileOption.TouchScreen, mode);
                    var slide = CreateSlide();
                    var tap = _rig.SpawnTap(GameplayRig.TapInfo(startPos: 6));
                    var hold = _rig.SpawnHold(GameplayRig.HoldInfo(startPos: 7));
                    yield return null;
                    var end = 2f + offset / 1000f;
                    var before = new bool[3];
                    var (wasTap, wasHold) = (false, false);
                    Play(.4f, 3.2f, seconds =>
                    {
                        var area = seconds < end - .2f ? 0 : seconds < end - .1f ? 1 : seconds < end - .001f ? 2 : seconds < end + .1f ? 3 : 0;
                        for (var x = 0; x < 3; x++)
                        {
                            SetSensor(SensorArea.A1 + x, before[x], area == x + 1);
                            before[x] = area == x + 1;
                        }
                        if (area > 0)
                        {
                            _rig.AddContact(On(SensorArea.A1 + area - 1, 1, seconds - Frame < end - .2f));
                        }
                        var tapSeconds = 1 + offset / 6000f;
                        var isTap = seconds >= tapSeconds && seconds < tapSeconds + .08f;
                        SetSensor(SensorArea.A6, wasTap, isTap);
                        if (isTap)
                        {
                            _rig.AddContact(On(SensorArea.A6, 2, !wasTap));
                        }
                        wasTap = isTap;
                        // Released at the same offset from the end of the hold.
                        var isHold = seconds >= .999f && seconds < end;
                        SetSensor(SensorArea.A7, wasHold, isHold);
                        if (isHold)
                        {
                            _rig.AddContact(On(SensorArea.A7, 3, !wasHold));
                        }
                        wasHold = isHold;
                    });
                    (grades[i, 0], grades[i, 1], grades[i, 2]) = (ResultOf(slide), ResultOf(tap), ResultOf(hold));
                }
                for (var note = 0; note < 3; note++)
                {
                    Assert.That(grades[1, note], Is.EqualTo(grades[0, note]), $"{new[] { "slide", "tap", "hold" }[note]} at {offset} ms");
                }
            }

            static PointerContact On(SensorArea area, int id, bool hasBegun) => new()
            {
                Id = id, IsOnField = true, HasBegun = hasBegun, Position = WideTouchAreas.Center(area) * JudgeProfiles.Ring,
                Areas = AreaBit(area), ClickedAreas = hasBegun ? AreaBit(area) : 0
            };
        }

        /// <summary>
        /// A finger that comes to the end of a slide early and beside the arcade area. When it then arrives in the arcade
        /// area in time, that counts.
        /// </summary>
        [UnityTest]
        public IEnumerator TouchScreen_EarlyEndBesideTheArea_WaitsForTheArrival([Values] bool arrives)
        {
            _rig.SetJudgeProfile(JudgeProfileOption.TouchScreen);
            var slide = CreateSlide();
            yield return null;
            var (a, b, c) = (WideTouchAreas.Center(SensorArea.A1), WideTouchAreas.Center(SensorArea.A2), WideTouchAreas.Center(SensorArea.A3));
            var beside = c + (b - c).normalized * (JudgeProfiles.CircleRadiusA * .9f);
            var previous = 0;
            Play(.4f, 2.8f, seconds =>
            {
                var step = seconds < 1f ? 0 : seconds < 1.1f ? 1 : seconds < 1.2f ? 2 : seconds < 1.85f ? 3 : seconds < 2f ? 4 : 5;
                var area = step switch { 1 => 1, 2 => 2, 4 when arrives => 3, _ => 0 };
                for (var x = 1; x <= 3; x++)
                {
                    SetSensor(SensorArea.A1 + x - 1, previous == x, area == x);
                }
                previous = area;
                if (step is > 0 and < 4 || (step == 4 && arrives))
                {
                    _rig.AddContact(new PointerContact
                    {
                        Id = 1, IsOnField = true, HasBegun = seconds < 1f + Frame / 2,
                        Position = (step == 1 ? a : step == 2 ? b : step == 3 ? beside : c) * JudgeProfiles.Ring,
                        Areas = area == 0 ? 0 : AreaBit(SensorArea.A1 + area - 1)
                    });
                }
            });
            Assert.That(slide.IsEnded, Is.True);
            Assert.That(ResultOf(slide), arrives ? Is.EqualTo(JudgeGrade.Perfect) : Is.EqualTo(JudgeGrade.FastGood));
        }

        SlideDrop CreateSlide()
        {
            var slide = _rig.SpawnSlide<SlideDrop>(_rig.CreateSlideTemplate("line3"));
            slide.StartPos = 1;
            InitSlide(slide);
            return slide;
        }

        void InitSlide(SlideBase slide)
        {
            slide.Timing = .5f;
            slide.StartTiming = 1f;
            slide.Length = 1f;
            slide.Speed = 7.5f;
            slide.Init();
            _rig.RegisterSlides((slide, .3f));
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

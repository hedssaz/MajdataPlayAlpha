using System.Collections;
using System.Collections.Generic;
using MajdataPlay.Alpha;
using MajdataPlay.Scenes.Game;
using MajdataPlay.Scenes.Game.Notes;
using MajdataPlay.Scenes.Game.Notes.Behaviours;
using MajdataPlay.Settings;
using MajdataPlay.Tests.Game.Notes.PlayMode.Support;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

#nullable enable
namespace MajdataPlay.Tests.Game.Notes.PlayMode
{
    /// <summary>Checks the arrows that shrink after they were traced. The same slide with the setting off is the reference.</summary>
    public sealed class SlideShrinkTests
    {
        const float Frame = 1 / 60f;
        const float ShrinkSec = 0.15f;
        const float EndSec = 2.6f;

        struct Arrow
        {
            public bool IsVisible { get; set; }
            public Vector2 Size { get; set; }
            public float Alpha { get; set; }
        }

        GameplayRig _rig = null!;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _rig = new GameplayRig();
            NoteTestEnvironment.SetDeltaTime(Frame);
            yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            GamePause.IsReplaying = false;
            GamePause.HoldGraceEndSec = float.NegativeInfinity;
            AlphaSimaiParser.Clear();
            _rig.Dispose();
        }

        SlideBase Create(bool isWifi, bool isShrinking, bool isBreak = false, bool isMine = false)
        {
            _rig.UserSettings.Display.SlideShrinkAnimation = isShrinking;
            SlideBase slide = isWifi
                ? _rig.SpawnSlide<WifiDrop>(NoteTemplates.Wifi(_rig.Templates, _rig.StarTemplate))
                : _rig.SpawnSlide<SlideDrop>(_rig.CreateSlideTemplate("line3"));
            slide.StartPos = 1;
            slide.Timing = 0.5f;
            slide.StartTiming = 1f;
            slide.Length = 1f;
            slide.Speed = 7.5f;
            slide.SortOrder = 50;
            slide.IsBreak = isBreak;
            slide.IsMine = isMine;
            slide.AlphaTimeline = AlphaSimaiParser.Current;
            slide.Init();
            return slide;
        }

        static IReadOnlyList<SpriteRenderer> GetArrows(SlideBase slide) =>
            PrivateMember.GetField<MajdataPlay.Buffers.PooledList<SpriteRenderer>>(slide, "SlideBarRenderers").ToArray();

        static Arrow[] Describe(IReadOnlyList<SpriteRenderer> arrows)
        {
            var result = new Arrow[arrows.Count];
            for (var i = 0; i < result.Length; i++)
            {
                var arrow = arrows[i];
                result[i] = new Arrow
                {
                    IsVisible = arrow.enabled && arrow.gameObject.layer != MajEnv.HIDDEN_LAYER,
                    Size = arrow.transform.localScale,
                    Alpha = arrow.color.a,
                };
            }
            return result;
        }

        /// <summary>Plays the slide with and without shrinking in the same frames.</summary>
        List<(float Sec, Arrow[] Reference, Arrow[] Shrinking)> Play(SlideBase reference, SlideBase shrinking, float to = EndSec)
        {
            var frames = new List<(float, Arrow[], Arrow[])>();
            var arrows = GetArrows(reference);
            var shrinkingArrows = GetArrows(shrinking);
            Assert.That(shrinkingArrows.Count, Is.EqualTo(arrows.Count));
            for (var i = 0; i * Frame <= to; i++)
            {
                _rig.Step(i * Frame);
                frames.Add((i * Frame, Describe(arrows), Describe(shrinkingArrows)));
            }
            return frames;
        }

        static void AssertShrinks(List<(float Sec, Arrow[] Reference, Arrow[] Shrinking)> frames, bool isWifi)
        {
            var count = frames[0].Reference.Length;
            var goneSec = new float?[count];
            var wasVisible = new bool[count];
            var shrinkingFrames = 0;
            foreach (var (sec, reference, shrinking) in frames)
            {
                for (var i = 0; i < count; i++)
                {
                    if (wasVisible[i] && !reference[i].IsVisible)
                    {
                        goneSec[i] ??= sec;
                    }
                    wasVisible[i] |= reference[i].IsVisible;
                    var left = goneSec[i] is { } gone ? 1 - (sec - gone) / ShrinkSec : 1;
                    var name = $"arrow {i} at {sec:F3} s, {left:F2} left";
                    if (Mathf.Abs(left) < 0.01f)
                    {
                        // Exactly the last frame; either is right.
                        continue;
                    }
                    if (left < 0)
                    {
                        Assert.That(shrinking[i].IsVisible, Is.False, name);
                        continue;
                    }
                    Assert.That(shrinking[i].IsVisible, Is.EqualTo(wasVisible[i]), name);
                    if (!wasVisible[i])
                    {
                        continue;
                    }
                    shrinkingFrames += left < 1 ? 1 : 0;
                    Assert.That(shrinking[i].Size.y, Is.EqualTo(reference[i].Size.y * left).Within(0.002f), name);
                    Assert.That(shrinking[i].Size.x, Is.EqualTo(reference[i].Size.x * (isWifi ? left : 1)).Within(0.002f), name);
                    Assert.That(shrinking[i].Alpha, Is.EqualTo(reference[i].Alpha * Mathf.Sqrt(left)).Within(0.01f), name);
                }
            }
            Assert.That(goneSec, Has.All.Not.Null);
            Assert.That(shrinkingFrames, Is.GreaterThan(count * 7));
        }

        /// <summary>Checks every arrow of a slide that is done, up to 150 ms after its end, and that both are judged the same.</summary>
        [UnityTest]
        public IEnumerator DoneSlide_ArrowsShrinkInTurn([Values] bool isWifi, [Values] bool isBreak, [Values(1f, 0.6f)] float scale)
        {
            _rig.UserSettings.Display.SlideScale = scale;
            _rig.Controller.SetMods(AutoplayModeOption.Enable);
            var reference = Create(isWifi, false, isBreak);
            var shrinking = Create(isWifi, true, isBreak);
            yield return null;
            _rig.RegisterSlides((reference, 0f), (shrinking, 0f));

            AssertShrinks(Play(reference, shrinking), isWifi);
            Assert.That(shrinking.State, Is.EqualTo(NoteStatus.End));
            Assert.That(shrinking.IsShrinking, Is.False);
            Assert.That(PrivateMember.GetField<JudgeGrade>(shrinking, "JudgeResult"), Is.EqualTo(PrivateMember.GetField<JudgeGrade>(reference, "JudgeResult")));
        }

        /// <summary>Checks that sizes and opacities of the chart are multiplied, also after the end of the slide.</summary>
        [UnityTest]
        public IEnumerator DoneSlide_KeepsTheSizeOfTheChart([Values] bool isWifi)
        {
            AlphaSimaiParser.Activate(AlphaSimaiParser.ParseChart("", "", "(120){4}<SIZE*slide=(1.5,0.5)><ALPHA*slide=0.5>1-3[4:2],,,,,,E"));
            _rig.Controller.SetMods(AutoplayModeOption.Enable);
            var reference = Create(isWifi, false);
            var shrinking = Create(isWifi, true);
            yield return null;
            _rig.RegisterSlides((reference, 0f), (shrinking, 0f));
            var arrows = GetArrows(reference);
            var shrinkingArrows = GetArrows(shrinking);
            var full = (Vector2)arrows[^1].transform.localScale;
            _rig.Step(0.9f);
            Assert.That((Vector2)arrows[^1].transform.localScale, Is.EqualTo(Vector2.Scale(full, new Vector2(1.5f, 0.5f))).Using(Vector2EqualityComparer), "size of the chart");
            for (var i = 0; i < 90; i++)
            {
                _rig.Step(1 + (i * Frame));
                if (reference.IsEnded)
                {
                    break;
                }
            }
            Assert.That(shrinking.IsEnded, Is.True);
            Assert.That(shrinking.IsShrinking, Is.True);
            var before = shrinkingArrows[^1].transform.localScale;
            _rig.Step(_rig.Controller.ThisFrameSec + Frame);
            var after = shrinkingArrows[^1].transform.localScale;
            Assert.That(shrinkingArrows[^1].enabled, Is.True);
            Assert.That(before.y - after.y, Is.EqualTo(full.y * 0.5f * Frame / ShrinkSec).Within(0.002f));
            Assert.That(after.x, isWifi ? Is.LessThan(before.x) : Is.EqualTo(full.x * 1.5f).Within(0.001f));
            for (var i = 0; i < 10; i++)
            {
                _rig.Step(_rig.Controller.ThisFrameSec + Frame);
            }
            Assert.That(shrinkingArrows, Has.All.Matches<SpriteRenderer>(arrow => !arrow.enabled));
        }

        static readonly System.Comparison<Vector2> Vector2EqualityComparer = (a, b) => (a - b).magnitude < 0.002f ? 0 : 1;

        /// <summary>Checks that the arrows of a slide that nobody traced vanish at once.</summary>
        [UnityTest]
        public IEnumerator LostSlide_VanishesAtOnce([Values] bool isWifi, [Values] bool isMine)
        {
            var reference = Create(isWifi, false, isMine: isMine);
            var shrinking = Create(isWifi, true, isMine: isMine);
            yield return null;
            _rig.RegisterSlides((reference, 0f), (shrinking, 0f));
            var frames = Play(reference, shrinking, 3.5f);
            if (isMine)
            {
                // Nobody touching a mine is its good end: its arrows are done and shrink.
                AssertShrinks(frames, isWifi);
                yield break;
            }
            foreach (var (sec, expected, actual) in frames)
            {
                for (var i = 0; i < expected.Length; i++)
                {
                    Assert.That(actual[i], Is.EqualTo(expected[i]), $"arrow {i} at {sec:F3} s");
                }
            }
        }

        /// <summary>Checks that the arrows that shrank at a pause are gone in the replay and afterwards.</summary>
        [UnityTest]
        public IEnumerator Pause_TracedArrowsStayGone([Values] bool isWifi)
        {
            _rig.Controller.SetMods(AutoplayModeOption.Enable);
            var shrinking = Create(isWifi, true);
            yield return null;
            _rig.RegisterSlides((shrinking, 0f));
            var arrows = GetArrows(shrinking);
            var sec = 0f;
            for (var i = 0; sec < 1.5f || !shrinking.IsShrinking; i++)
            {
                sec = i * Frame;
                _rig.Step(sec);
                Assert.That(sec, Is.LessThan(2));
            }
            var traced = PrivateMember.GetField<int>(shrinking, "LastHiddenSlideBarIndex");
            Assert.That(traced, Is.InRange(1, arrows.Count - 1));

            GamePause.IsReplaying = true;
            for (var at = 0f; at < sec; at += Frame)
            {
                _rig.Controller.ThisFrameSec = at;
                _rig.NoteManager.OnUpdate();
                _rig.NoteManager.OnLateUpdate();
                Check(at);
            }
            GamePause.IsReplaying = false;
            _rig.Step(sec + Frame);
            Check(sec + Frame);

            void Check(float at)
            {
                for (var i = 0; i < traced; i++)
                {
                    Assert.That(arrows[i].enabled, Is.False, $"arrow {i} at {at:F2} s");
                }
                for (var i = traced; i < arrows.Count; i++)
                {
                    Assert.That(arrows[i].transform.localScale.y, Is.EqualTo(arrows[^1].transform.localScale.y).Within(0.001f), $"arrow {i} at {at:F2} s");
                }
            }
        }

        /// <summary>Checks that the setting is off unless the player turns it on.</summary>
        [Test]
        public void Setting_IsOffByDefault() => Assert.That(new DisplayOptions().SlideShrinkAnimation, Is.False);
    }
}

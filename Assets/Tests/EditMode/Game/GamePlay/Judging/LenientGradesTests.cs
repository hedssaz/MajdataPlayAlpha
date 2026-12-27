using System;
using MajdataPlay.Scenes.Game.Judging;
using MajdataPlay.Scenes.Game.Notes;
using MajdataPlay.Settings;
using MajdataPlay.Settings.OptionEnumerators;
using NUnit.Framework;

#nullable enable
namespace MajdataPlay.Tests.Game.GamePlay.Judging
{
    /// <summary>Checks the lenient grades against limits written down from the analysis, not against the implementation.</summary>
    public sealed class LenientGradesTests
    {
        // Milliseconds after the end of the slide, far from the distance rule, which only applies before the end.
        [TestCase(0, JudgeGrade.Perfect)]
        [TestCase(382, JudgeGrade.Perfect)]
        [TestCase(386, JudgeGrade.LateGreat2nd)]
        [TestCase(390, JudgeGrade.LateGreat3rd)]
        [TestCase(582, JudgeGrade.LateGreat3rd)]
        [TestCase(584, JudgeGrade.LateGood)]
        [TestCase(699, JudgeGrade.LateGood)]
        [TestCase(701, JudgeGrade.Miss)]
        public void Slide_AfterTheEnd(int milliseconds, JudgeGrade expected) =>
            Assert.That(LenientGrades.ToGrade(LenientGrades.Slide(milliseconds / 1000d, 0, JudgeProfiles.Mobile), false), Is.EqualTo(expected));

        // Distances in the units of the source, where the ring has a radius of 4.335.
        [TestCase(-2000, 5.99f, JudgeGrade.Perfect)]
        [TestCase(-2000, 6.01f, JudgeGrade.FastGreat)]
        [TestCase(-2000, 10.99f, JudgeGrade.FastGreat)]
        [TestCase(-2000, 11.01f, JudgeGrade.FastGood)]
        [TestCase(-300, 20f, JudgeGrade.Perfect)]
        [TestCase(-500, 20f, JudgeGrade.FastGreat3rd)]
        public void Slide_BeforeTheEnd(int milliseconds, float distance, JudgeGrade expected) =>
            Assert.That(LenientGrades.ToGrade(LenientGrades.Slide(milliseconds / 1000d, distance / 4.335f, JudgeProfiles.Mobile), true), Is.EqualTo(expected));

        // One release at the end of a hold of 1 s with a perfect head: 300 ms are free, then 35, 55 and 75 % of the length.
        [TestCase(false, 649, JudgeGrade.Perfect)]
        [TestCase(false, 660, JudgeGrade.LateGreat2nd)]
        [TestCase(false, 849, JudgeGrade.LateGreat3rd)]
        [TestCase(false, 851, JudgeGrade.LateGood)]
        [TestCase(true, 549, JudgeGrade.Perfect)]
        [TestCase(true, 801, JudgeGrade.LateGood)]
        public void Hold_OneRelease(bool isTouch, int milliseconds, JudgeGrade expected)
        {
            var meter = new HoldReleaseMeter();
            meter.Add(false, milliseconds / 1000f, isTouch);
            var value = LenientGrades.Hold(0, meter.Finish(isTouch), 1, isTouch);
            // Great and worse only come from the body here, so the tier follows from b / 4 * 4 = b.
            Assert.That(LenientGrades.ToGrade(value, false), Is.EqualTo(expected));
        }

        [Test]
        public void Hold_ShortReleasesAreFree()
        {
            var meter = new HoldReleaseMeter();
            for (var i = 0; i < 10; i++)
            {
                meter.Add(false, .14f, false);
                meter.Add(true, .1f, false);
            }
            Assert.That(meter.Finish(false), Is.Zero);
        }

        [Test]
        public void Better_KeepsTheFirstOfEqualGrades()
        {
            Assert.That(LenientGrades.Better(JudgeGrade.LateGreat, JudgeGrade.FastGreat), Is.EqualTo(JudgeGrade.LateGreat));
            Assert.That(LenientGrades.Better(JudgeGrade.Miss, JudgeGrade.LateGood), Is.EqualTo(JudgeGrade.LateGood));
            Assert.That(LenientGrades.Better(JudgeGrade.FastGood, JudgeGrade.Perfect), Is.EqualTo(JudgeGrade.Perfect));
        }

        [Test]
        public void Profiles_TouchScreenHasTheAreasOfMobileAndTheTimesOfTheArcade()
        {
            var (touch, mobile, arcade) = (JudgeProfiles.TouchScreen, JudgeProfiles.Mobile, JudgeProfiles.Arcade);
            Assert.That((touch.TouchCircles, touch.SlideCircles, touch.KeysByDirection), Is.EqualTo((mobile.TouchCircles, mobile.SlideCircles, mobile.KeysByDirection)));
            Assert.That((touch.SlideWindow, touch.SlideDistance, touch.SlideIntoKeys, touch.HoldReleases, touch.SlideAreasAhead),
                Is.EqualTo((arcade.SlideWindow, arcade.SlideDistance, arcade.SlideIntoKeys, arcade.HoldReleases, arcade.SlideAreasAhead)));
        }

        [TestCase(JudgeProfileOption.Arcade)]
        [TestCase(JudgeProfileOption.TouchScreen)]
        [TestCase(JudgeProfileOption.Mobile)]
        public void Profiles_ValuesCanBeCopied(JudgeProfileOption profile)
        {
            var options = new JudgeOptions { JudgeProfile = JudgeProfileOption.Custom, SlideAreasAhead = 4, JudgeValues = profile };
            Assert.That(options.JudgeValues, Is.EqualTo(profile));
        }

        [Test]
        public void Profiles_AreListedFromStrictToEasy()
        {
            var options = new JudgeOptions { JudgeProfile = JudgeProfileOption.Arcade };
            var enumerator = new JudgeProfileEnumerator();
            enumerator.Init(typeof(JudgeOptions).GetProperty(nameof(JudgeOptions.JudgeProfile))!, options);
            var order = new System.Collections.Generic.List<JudgeProfileOption>();
            for (var i = 0; i < 4; i++)
            {
                order.Add(options.JudgeProfile);
                enumerator.MoveNext();
            }
            Assert.That(order, Is.EqualTo(new[]
            {
                JudgeProfileOption.Arcade, JudgeProfileOption.TouchScreen, JudgeProfileOption.Mobile, JudgeProfileOption.Custom
            }));
        }

        // The larger areas are done 300 ms before the best time 1.3.
        [TestCase(1.1f, false, true, null)]
        [TestCase(1.1f, false, false, 1f, Description = "the finger left")]
        [TestCase(1.35f, true, true, 1.35f, Description = "the arcade areas are done at a better time")]
        [TestCase(1.59f, false, true, null)]
        [TestCase(1.61f, false, true, 1f, Description = "nothing better can come")]
        public void SlideEnd_UsesTheBetterTime(float now, bool isArcadeDone, bool isTraced, float? expected) =>
            Assert.That(SlideEnd.Decide(1, now, isArcadeDone, isTraced, 1.3f, .08f, .48f), Is.EqualTo(expected));

        [Test]
        public void SlideEnd_InTime_CountsAtOnce() =>
            Assert.That(SlideEnd.Decide(1.25f, 1.25f, false, true, 1.3f, .08f, .48f), Is.EqualTo(1.25f));

        [Test]
        public void Profiles_CustomCopiesAndComparesValues()
        {
            var options = new JudgeOptions { JudgeProfile = JudgeProfileOption.Custom };
            Assert.That(options.JudgeValues, Is.EqualTo(JudgeProfileOption.Mobile), "custom starts like mobile");
            Assert.That(JudgeRules.ProfileOf(options), Is.EqualTo(JudgeProfileOption.Custom));

            options.JudgeValues = JudgeProfileOption.Arcade;
            Assert.That(JudgeRules.From(options).IsArcade, Is.True);
            Assert.That(JudgeRules.ProfileOf(options), Is.EqualTo(JudgeProfileOption.Arcade), "values of the arcade count as arcade");
            Assert.That(JudgeRules.GetAssist(options), Is.EqualTo(PlayAssists.None));

            options.JudgeValues = JudgeProfileOption.TouchScreen;
            Assert.That(JudgeRules.GetAssist(options).IsNormalScore(), Is.True, "only the areas differ");
            Assert.That(JudgeRules.GetAssist(options), Is.Not.EqualTo(PlayAssists.None), "not uploaded");
            foreach (var change in new Action<JudgeOptions>[] { x => x.SlideWindow = true, x => x.SlideDistance = true, x => x.SlideIntoKeys = true, x => x.HoldReleases = true })
            {
                options.JudgeValues = JudgeProfileOption.TouchScreen;
                change(options);
                Assert.That(JudgeRules.GetAssist(options), Is.EqualTo(PlayAssists.CustomJudge));
            }

            options.SlideAreasAhead = 3;
            Assert.That(options.JudgeValues, Is.EqualTo(JudgeProfileOption.Custom));
            options.JudgeProfile = JudgeProfileOption.Mobile;
            Assert.That(JudgeRules.From(options), Is.SameAs(JudgeProfiles.Mobile));
            Assert.That(options.SlideAreasAhead, Is.EqualTo(3), "switching keeps the custom values");
        }
    }
}

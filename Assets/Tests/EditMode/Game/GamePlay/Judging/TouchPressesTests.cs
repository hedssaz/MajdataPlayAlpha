using System;
using System.Collections.Generic;
using System.Linq;
using MajdataPlay.IO;
using MajdataPlay.Scenes.Game.Judging;
using NUnit.Framework;
using UnityEngine;
using Random = System.Random;
using static MajdataPlay.Tests.Game.GamePlay.Judging.FingerSimulation;

#nullable enable
namespace MajdataPlay.Tests.Game.GamePlay.Judging
{
    /// <summary>Plays patterns with simulated fingers and compares the errors with those of the arcade judgement.</summary>
    /// <remarks>
    /// The arcade areas here are small circles, which is stricter than the real ones. <see cref="JudgeProfileComparisonTests"/>
    /// uses the real areas.
    /// </remarks>
    public sealed class TouchPressesTests
    {
        static Vector2 Key(int key, float radius = 1f, float offsetDegrees = 0)
        {
            var angle = (22.5f + 45f * key + offsetDegrees) * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * radius;
        }


        static IEnumerable<TestCaseData> PatternCases() =>
            Patterns().Select(x => new TestCaseData(x.Notes).SetName("{m}(" + x.Name + ")"));

        [TestCaseSource(nameof(PatternCases))]
        public void AccuratePlay_IsNeverWorseThanArcade((int Zone, float Seconds)[] chart)
        {
            for (var seed = 0; seed < 40; seed++)
            {
                var random = new Random(seed);
                float Spread(float size) => (float)(random.NextDouble() * 2 - 1) * size;
                // Every press is inside the arcade area and inside the Perfect window.
                var fingers = chart.Select(x =>
                {
                    var angle = Spread(180f) * Mathf.Deg2Rad;
                    var position = Center(x.Zone) + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (ArcadeRadius * .95f * (float)random.NextDouble());
                    return Tap(x.Seconds + Spread(.05f), position, .03f + (float)random.NextDouble() * .1f);
                }).ToList();
                var arcade = PlayedSong.Play(chart, fingers, JudgeProfiles.Arcade);
                var mobile = PlayedSong.Play(chart, fingers, JudgeProfiles.Mobile);
                for (var i = 0; i < arcade.Count; i++)
                {
                    Assert.That(Badness(mobile[i]), Is.LessThanOrEqualTo(Badness(arcade[i]) + 1e-5f), $"seed {seed}, note {i}");
                }
            }
        }

        [TestCaseSource(nameof(PatternCases))]
        public void AccuratePlayWithATracingFinger_IsNeverWorseThanArcade((int Zone, float Seconds)[] chart)
        {
            for (var seed = 0; seed < 40; seed++)
            {
                var random = new Random(seed);
                float Spread(float size) => (float)(random.NextDouble() * 2 - 1) * size;
                var fingers = chart.Select(x => Tap(x.Seconds + Spread(.05f), Center(x.Zone))).ToList();
                // A finger that follows slides beside the keys. It passes the wide areas of many notes.
                var speed = Spread(6f);
                var radius = .55f + Spread(.1f);
                fingers.Add(new Finger(.5f, 9f, t => new Vector2(Mathf.Sin(t * speed), Mathf.Cos(t * speed)) * radius));
                var arcade = PlayedSong.Play(chart, fingers, JudgeProfiles.Arcade);
                var mobile = PlayedSong.Play(chart, fingers, JudgeProfiles.Mobile);
                for (var i = 0; i < arcade.Count; i++)
                {
                    // Everything within the limit of Critical is worth the same.
                    Assert.That(Badness(mobile[i]), Is.LessThanOrEqualTo(Math.Max(Badness(arcade[i]), .0167f) + 1e-5f), $"seed {seed}, note {i}");
                }
            }
        }

        [TestCaseSource(nameof(PatternCases))]
        public void ImpreciseAim_HitsMoreNotesThanArcade((int Zone, float Seconds)[] chart)
        {
            var arcadeMisses = 0;
            var mobileMisses = 0;
            for (var seed = 0; seed < 20; seed++)
            {
                var random = new Random(seed);
                float Spread(float size) => (float)(random.NextDouble() * 2 - 1) * size;
                var fingers = chart.Select(x => Tap(x.Seconds + Spread(.03f), Center(x.Zone) + new Vector2(Spread(.32f), Spread(.32f)))).ToList();
                arcadeMisses += PlayedSong.Play(chart, fingers, JudgeProfiles.Arcade).Count(x => x.Error is null);
                mobileMisses += PlayedSong.Play(chart, fingers, JudgeProfiles.Mobile).Count(x => x.Error is null);
            }
            Assert.That(mobileMisses, Is.LessThan(arcadeMisses * 2 / 3));
        }

        [Test]
        public void OnePress_TakesOnlyTheNoteThatFitsBest()
        {
            // The finger is between both keys and outside of both arcade areas, slightly closer to the second one.
            var position = Key(0, 1f, 22.6f);
            var later = PlayedSong.Play(new[] { (0, 1f), (1, 1.1f) }, new List<Finger> { Tap(1f, position) }, JudgeProfiles.Mobile);
            Assert.That(later[0].Error, Is.EqualTo(0).Within(.001f));
            Assert.That(later[1].Error, Is.Null, "the press is not used for the next key too");

            var both = PlayedSong.Play(new[] { (0, 1f), (1, 1f) }, new List<Finger> { Tap(1f, position) }, JudgeProfiles.Mobile);
            Assert.That(both.Single(x => x.Error is not null).Zone, Is.EqualTo(1), "the closer one of two simultaneous notes");
        }

        [Test]
        public void PressThatJudgedANote_DoesNotTakeOneBesideItToo()
        {
            var chart = new[] { (NoteZone.FromTouch(SensorArea.B1), 1f), (NoteZone.FromTouch(SensorArea.E2), 1.1f) };
            var notes = PlayedSong.Play(chart, new List<Finger> { Tap(1.1f, WideTouchAreas.Center(SensorArea.B1)) }, JudgeProfiles.Mobile);
            Assert.That(notes[0].Error, Is.EqualTo(.1f).Within(.001f));
            Assert.That(notes[1].Error, Is.Null);
        }

        [Test]
        public void PressOnATouch_DoesNotSpoilTheTapBesideIt()
        {
            // The finger is in the arcade areas of both, 100 ms before the tap.
            var position = (WideTouchAreas.Center(SensorArea.E1) + WideTouchAreas.Center(SensorArea.A1)) / 2;
            var chart = new[] { (NoteZone.FromTouch(SensorArea.E1), 1f), (0, 1.1f) };
            var one = new List<Finger> { Tap(1f, position) };
            var both = new List<Finger> { Tap(1f, position), Tap(1.105f, Key(0)) };
            Assert.That(PlayedSong.Play(chart, one, JudgeProfiles.Arcade)[1].Error, Is.EqualTo(-.1f).Within(.001f));
            Assert.That(PlayedSong.Play(chart, one, JudgeProfiles.Mobile)[1].Error, Is.EqualTo(-.1f).Within(.001f), "nothing better comes");
            Assert.That(PlayedSong.Play(chart, both, JudgeProfiles.Mobile)[1].Error, Is.EqualTo(.005f).Within(.001f));
        }

        [Test]
        public void EarlyPressBesideAKey_WaitsForTheRealOne()
        {
            var beside = Key(0, .7f);
            var stray = Tap(.88f, beside, .3f);
            var alone = PlayedSong.Play(new[] { (0, 1f) }, new List<Finger> { stray }, JudgeProfiles.Mobile);
            Assert.That(alone[0].Error, Is.EqualTo(-.12f).Within(.001f));
            var replaced = PlayedSong.Play(new[] { (0, 1f) }, new List<Finger> { stray, Tap(1.01f, Key(0)) }, JudgeProfiles.Mobile);
            Assert.That(replaced[0].Error, Is.EqualTo(.01f).Within(.001f));
        }

        [Test]
        public void DirectPressAfterAWidePress_DoesNotHitTheNextNote()
        {
            var fingers = new List<Finger> { Tap(.99f, Key(0, .7f), .3f), Tap(1.02f, Key(0)), Tap(1.12f, Key(0)) };
            var notes = PlayedSong.Play(new[] { (0, 1f), (0, 1.1f) }, fingers, JudgeProfiles.Mobile);
            Assert.That(notes[0].Error, Is.EqualTo(-.01f).Within(.001f));
            Assert.That(notes[1].Error, Is.EqualTo(.02f).Within(.001f));
        }

        [Test]
        public void SecondFingerBesideAJudgedNote_LeavesTheNextNote()
        {
            var fingers = new List<Finger> { Tap(1f, Key(0)), Tap(1.01f, Key(0, .7f)), Tap(1.045f, Key(0)) };
            var notes = PlayedSong.Play(new[] { (0, 1f), (0, 1.04f) }, fingers, JudgeProfiles.Mobile);
            Assert.That(notes[0].Error, Is.EqualTo(0).Within(.001f));
            Assert.That(notes[1].Error, Is.EqualTo(.005f).Within(.001f));
        }

        [Test]
        public void SlidingIntoAKey_CountsThreeQuartersOfTheError()
        {
            // The finger comes from the center and enters the arcade area at 1.04 s; the wide area comes too early to be used.
            var finger = new Finger(.2f, 1.5f, t => Key(0, t < 1.02f ? .5f : 1f));
            var notes = PlayedSong.Play(new[] { (0, 1f) }, new List<Finger> { finger }, JudgeProfiles.Mobile);
            var arcade = PlayedSong.Play(new[] { (0, 1f) }, new List<Finger> { finger }, JudgeProfiles.Arcade);
            Assert.That(arcade[0].Error, Is.GreaterThan(0));
            Assert.That(notes[0].Error, Is.EqualTo(arcade[0].Error * .75f).Within(.001f));
        }

        [Test]
        public void FingerOnAHoldOrSlide_DoesNotPressNotesBesideIt()
        {
            foreach (var isClaimed in new[] { false, true })
            {
                var presses = new TouchPresses(JudgeProfiles.Mobile, Neighbors);
                var note = new Note { Zone = 0, Seconds = 1, Song = new PlayedSong { Presses = presses } };
                var position = Key(0, .7f);
                presses.BeginFrame(true);
                presses.AddContact(new TouchContact
                {
                    Id = 1, Position = position, HasBegun = true, Seconds = 1, Ticks = 1,
                    Direct = NoteZone.Bit(NoteZone.FromTouch(SensorArea.E1))
                }, true);
                presses.AddHead(0, note, 1, false);
                if (isClaimed)
                {
                    presses.Claim(NoteZone.Bit(NoteZone.FromTouch(SensorArea.E1)));
                }
                presses.Assign(1);
                Assert.That(note.Error is null, Is.EqualTo(isClaimed));
            }
        }

        [Test]
        public void Mine_OnlyReactsToItsArcadeArea()
        {
            var presses = new TouchPresses(JudgeProfiles.Mobile, Neighbors);
            var mine = new Note { Zone = 0, Seconds = 1, Song = new PlayedSong { Presses = presses } };
            presses.BeginFrame(true);
            presses.AddContact(new TouchContact { Id = 1, Position = Key(0, .7f), HasBegun = true, Seconds = 1, Ticks = 1 }, true);
            presses.AddHead(0, mine, 1, true);
            presses.Assign(1);
            Assert.That(mine.IsDone, Is.False);
        }

        [Test]
        public void SecondScreen_PressesNothing()
        {
            var presses = new TouchPresses(JudgeProfiles.Mobile, Neighbors);
            presses.BeginFrame(true);
            presses.AddContact(new TouchContact { Id = 1, Position = Key(0), HasBegun = true, Seconds = 1, Ticks = 1 }, false);
            Assert.That(presses.Pressed, Is.Zero);
        }
    }
}

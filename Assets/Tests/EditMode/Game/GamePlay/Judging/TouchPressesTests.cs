using System;
using System.Collections.Generic;
using System.Linq;
using MajdataPlay.IO;
using MajdataPlay.Scenes.Game.Judging;
using NUnit.Framework;
using UnityEngine;
using Random = System.Random;

#nullable enable
namespace MajdataPlay.Tests.Game.GamePlay.Judging
{
    /// <summary>Plays patterns with simulated fingers and compares the errors with those of the arcade judgement.</summary>
    /// <remarks>
    /// The arcade areas of the simulation are small circles around the keys, which is stricter than the real ones. The
    /// real areas are covered by the tests in play mode.
    /// </remarks>
    public sealed class TouchPressesTests
    {
        const float Frame = 1 / 60f;
        const float ArcadeRadius = .25f;
        const float Early = .15f;

        static float Late(int zone) => NoteZone.IsTouch(zone) ? .3f : .15f;

        sealed class Note : ITouchTarget
        {
            public int Zone;
            public float Seconds;
            public float? Error;
            public bool IsDone;
            public Game Game = null!;

            public void AcceptTouch(float seconds)
            {
                Error = seconds - Seconds;
                Finish();
            }

            public void Finish()
            {
                IsDone = true;
                Game.Presses?.OnJudged(Zone);
            }
        }

        /// <summary>A finger that is on the screen from one time to another.</summary>
        readonly struct Finger
        {
            public readonly float Begin, End;
            public readonly Func<float, Vector2> Path;
            public Finger(float begin, float end, Func<float, Vector2> path) => (Begin, End, Path) = (begin, end, path);
        }

        sealed class Game
        {
            public TouchPresses? Presses;
            public List<Note> Notes = new();

            public static List<Note> Play(IEnumerable<(int Zone, float Seconds)> chart, List<Finger> fingers, JudgeRules rules)
            {
                var game = new Game { Presses = rules.HasWideAreas ? new TouchPresses(rules) : null };
                game.Notes = chart.OrderBy(x => x.Seconds)
                    .Select(x => new Note { Zone = x.Zone, Seconds = x.Seconds, Game = game }).ToList();
                game.Run(fingers);
                return game.Notes;
            }

            void Run(List<Finger> fingers)
            {
                var previous = new ulong[fingers.Count];
                var begun = new bool[fingers.Count];
                var end = Notes.Max(x => x.Seconds) + 1;
                for (var now = Frame; now < end; now += Frame)
                {
                    Presses?.BeginFrame(true);
                    var clicks = new List<(int Zone, float Seconds, long Ticks)>();
                    for (var i = 0; i < fingers.Count; i++)
                    {
                        var finger = fingers[i];
                        if (finger.Begin > now || finger.End < now - Frame)
                        {
                            continue;
                        }
                        // The time of the touch is exact, movements are sampled once in a frame.
                        var seconds = begun[i] ? now : finger.Begin;
                        var position = finger.Path(seconds);
                        var direct = Zones(position);
                        var ticks = (long)(seconds * 1e6f) * 100 + i;
                        for (var zone = 0; zone < NoteZone.Count; zone++)
                        {
                            if ((direct & ~previous[i] & NoteZone.Bit(zone)) != 0)
                            {
                                clicks.Add((zone, seconds, ticks));
                            }
                        }
                        Presses?.AddContact(new TouchContact
                        {
                            Id = i, Position = position, HasBegun = !begun[i], Seconds = seconds, Ticks = ticks,
                            Direct = direct, DirectEntered = direct & ~previous[i]
                        }, true);
                        begun[i] = true;
                        previous[i] = direct;
                    }
                    clicks.Sort((a, b) => a.Seconds.CompareTo(b.Seconds));
                    foreach (var note in Notes)
                    {
                        Step(note, now, clicks);
                    }
                    Presses?.Assign(now);
                }
            }

            void Step(Note note, float now, List<(int Zone, float Seconds, long Ticks)> clicks)
            {
                if (note.IsDone || Notes.Any(x => x != note && x.Zone == note.Zone && !x.IsDone && x.Seconds < note.Seconds))
                {
                    return;
                }
                if (now - note.Seconds > Late(note.Zone))
                {
                    if (Presses?.TryUsePending(note.Zone, note) != true)
                    {
                        note.Finish();
                    }
                    return;
                }
                if (now < note.Seconds - Early)
                {
                    return;
                }
                Presses?.AddHead(note.Zone, note, note.Seconds, false);
                for (var i = 0; i < clicks.Count; i++)
                {
                    var (zone, seconds, ticks) = clicks[i];
                    if (zone != note.Zone || seconds < note.Seconds - Early || seconds > note.Seconds + Late(zone))
                    {
                        continue;
                    }
                    clicks.RemoveAt(i--);
                    if (Presses?.IsSpent(zone, seconds, ticks) == true)
                    {
                        continue;
                    }
                    note.AcceptTouch(Presses?.Adjust(zone, seconds, note.Seconds, ticks) ?? seconds);
                    return;
                }
            }

            static ulong Zones(Vector2 position)
            {
                var sensors = 0UL;
                for (var i = 0; i < WideTouchAreas.SensorCount; i++)
                {
                    if ((WideTouchAreas.Center((SensorArea)i) - position).magnitude <= ArcadeRadius)
                    {
                        sensors |= 1UL << i;
                    }
                }
                return NoteZone.FromAreas(0, sensors, new AreaMap());
            }
        }

        static Vector2 Key(int key, float radius = 1f, float offsetDegrees = 0)
        {
            var angle = (22.5f + 45f * key + offsetDegrees) * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * radius;
        }

        static Finger Tap(float seconds, Vector2 position, float length = .06f) => new(seconds, seconds + length, _ => position);

        /// <summary>The error that counts. A press on a touch is Critical up to 150 ms after it.</summary>
        static float Badness(Note note) => note.Error is not { } error ? 1f
            : NoteZone.IsTouch(note.Zone) ? Math.Max(0, error - .15f) : Math.Abs(error);

        static Vector2 Center(int zone) => NoteZone.Center(zone, new AreaMap());

        static IEnumerable<(string Name, (int, float)[] Notes)> Patterns()
        {
            foreach (var bpm in new[] { 180, 240, 300 })
            {
                var step = 15f / bpm; // 16ths
                yield return ($"stream {bpm}", Enumerable.Range(0, 32).Select(i => (i % 8, 1 + i * step)).ToArray());
                yield return ($"trill {bpm}", Enumerable.Range(0, 32).Select(i => (i % 2, 1 + i * step)).ToArray());
                yield return ($"wide trill {bpm}", Enumerable.Range(0, 32).Select(i => (i % 2 * 4, 1 + i * step)).ToArray());
                yield return ($"jack {bpm}", Enumerable.Range(0, 16).Select(i => (2, 1 + i * step * 2)).ToArray());
                yield return ($"each {bpm}", Enumerable.Range(0, 32).Select(i => (i / 2 % 4 + i % 2, 1 + i / 2 * step * 2)).ToArray());
                var touches = new[] { SensorArea.B1, SensorArea.E2, SensorArea.B2, SensorArea.E3, SensorArea.D3, SensorArea.A3, SensorArea.D4, SensorArea.E4 };
                yield return ($"touch stream {bpm}", Enumerable.Range(0, 32).Select(i => (NoteZone.FromTouch(touches[i % 8]), 1 + i * step)).ToArray());
                yield return ($"touches and keys {bpm}", Enumerable.Range(0, 32).Select(i =>
                    (i % 2 == 0 ? NoteZone.FromTouch(SensorArea.E1 + i / 2 % 8) : i / 2 % 8, 1 + i * step)).ToArray());
                var random = new Random(bpm);
                yield return ($"random {bpm}", Enumerable.Range(0, 64).Select(i =>
                    (random.Next(3) == 0 ? random.Next(8) : NoteZone.FromTouch((SensorArea)random.Next(8, 33)), 1 + i * step)).ToArray());
                yield return ($"sweep {bpm}", Enumerable.Range(0, 32).Select(i => (i % 8, 1 + i * step / 2)).ToArray());
            }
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
                var arcade = Game.Play(chart, fingers, JudgeProfiles.Arcade);
                var mobile = Game.Play(chart, fingers, JudgeProfiles.Mobile);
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
                var arcade = Game.Play(chart, fingers, JudgeProfiles.Arcade);
                var mobile = Game.Play(chart, fingers, JudgeProfiles.Mobile);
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
                arcadeMisses += Game.Play(chart, fingers, JudgeProfiles.Arcade).Count(x => x.Error is null);
                mobileMisses += Game.Play(chart, fingers, JudgeProfiles.Mobile).Count(x => x.Error is null);
            }
            Assert.That(mobileMisses, Is.LessThan(arcadeMisses * 2 / 3));
        }

        [Test]
        public void OnePress_TakesOnlyTheNoteThatFitsBest()
        {
            // The finger is between both keys and outside of both arcade areas, slightly closer to the second one.
            var position = Key(0, 1f, 22.6f);
            var later = Game.Play(new[] { (0, 1f), (1, 1.1f) }, new List<Finger> { Tap(1f, position) }, JudgeProfiles.Mobile);
            Assert.That(later[0].Error, Is.EqualTo(0).Within(.001f));
            Assert.That(later[1].Error, Is.Null, "the press is not used for the next key too");

            var both = Game.Play(new[] { (0, 1f), (1, 1f) }, new List<Finger> { Tap(1f, position) }, JudgeProfiles.Mobile);
            Assert.That(both.Single(x => x.Error is not null).Zone, Is.EqualTo(1), "the closer one of two simultaneous notes");
        }

        [Test]
        public void PressThatJudgedANote_DoesNotTakeOneBesideItToo()
        {
            var chart = new[] { (NoteZone.FromTouch(SensorArea.B1), 1f), (NoteZone.FromTouch(SensorArea.E2), 1.1f) };
            var notes = Game.Play(chart, new List<Finger> { Tap(1.1f, WideTouchAreas.Center(SensorArea.B1)) }, JudgeProfiles.Mobile);
            Assert.That(notes[0].Error, Is.EqualTo(.1f).Within(.001f));
            Assert.That(notes[1].Error, Is.Null);
        }

        [Test]
        public void EarlyPressBesideAKey_WaitsForTheRealOne()
        {
            var beside = Key(0, .7f);
            var stray = Tap(.88f, beside, .3f);
            var alone = Game.Play(new[] { (0, 1f) }, new List<Finger> { stray }, JudgeProfiles.Mobile);
            Assert.That(alone[0].Error, Is.EqualTo(-.12f).Within(.001f));
            var replaced = Game.Play(new[] { (0, 1f) }, new List<Finger> { stray, Tap(1.01f, Key(0)) }, JudgeProfiles.Mobile);
            Assert.That(replaced[0].Error, Is.EqualTo(.01f).Within(.001f));
        }

        [Test]
        public void DirectPressAfterAWidePress_DoesNotHitTheNextNote()
        {
            var fingers = new List<Finger> { Tap(.99f, Key(0, .7f), .3f), Tap(1.02f, Key(0)), Tap(1.12f, Key(0)) };
            var notes = Game.Play(new[] { (0, 1f), (0, 1.1f) }, fingers, JudgeProfiles.Mobile);
            Assert.That(notes[0].Error, Is.EqualTo(-.01f).Within(.001f));
            Assert.That(notes[1].Error, Is.EqualTo(.02f).Within(.001f));
        }

        [Test]
        public void SecondFingerBesideAJudgedNote_LeavesTheNextNote()
        {
            var fingers = new List<Finger> { Tap(1f, Key(0)), Tap(1.01f, Key(0, .7f)), Tap(1.045f, Key(0)) };
            var notes = Game.Play(new[] { (0, 1f), (0, 1.04f) }, fingers, JudgeProfiles.Mobile);
            Assert.That(notes[0].Error, Is.EqualTo(0).Within(.001f));
            Assert.That(notes[1].Error, Is.EqualTo(.005f).Within(.001f));
        }

        [Test]
        public void SlidingIntoAKey_CountsThreeQuartersOfTheError()
        {
            // The finger comes from the center and enters the arcade area at 1.04 s; the wide area comes too early to be used.
            var finger = new Finger(.2f, 1.5f, t => Key(0, t < 1.02f ? .5f : 1f));
            var notes = Game.Play(new[] { (0, 1f) }, new List<Finger> { finger }, JudgeProfiles.Mobile);
            var arcade = Game.Play(new[] { (0, 1f) }, new List<Finger> { finger }, JudgeProfiles.Arcade);
            Assert.That(arcade[0].Error, Is.GreaterThan(0));
            Assert.That(notes[0].Error, Is.EqualTo(arcade[0].Error * .75f).Within(.001f));
        }

        [Test]
        public void FingerOnAHoldOrSlide_DoesNotPressNotesBesideIt()
        {
            foreach (var isClaimed in new[] { false, true })
            {
                var presses = new TouchPresses(JudgeProfiles.Mobile);
                var note = new Note { Zone = 0, Seconds = 1, Game = new Game { Presses = presses } };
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
            var presses = new TouchPresses(JudgeProfiles.Mobile);
            var mine = new Note { Zone = 0, Seconds = 1, Game = new Game { Presses = presses } };
            presses.BeginFrame(true);
            presses.AddContact(new TouchContact { Id = 1, Position = Key(0, .7f), HasBegun = true, Seconds = 1, Ticks = 1 }, true);
            presses.AddHead(0, mine, 1, true);
            presses.Assign(1);
            Assert.That(mine.IsDone, Is.False);
        }

        [Test]
        public void SecondScreen_PressesNothing()
        {
            var presses = new TouchPresses(JudgeProfiles.Mobile);
            presses.BeginFrame(true);
            presses.AddContact(new TouchContact { Id = 1, Position = Key(0), HasBegun = true, Seconds = 1, Ticks = 1 }, false);
            Assert.That(presses.Pressed, Is.Zero);
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using MajdataPlay.IO;
using MajdataPlay.Scenes.Game;
using MajdataPlay.Scenes.Game.Judging;
using MajdataPlay.Scenes.Game.Notes.Slide;
using MajdataPlay.Scenes.Game.Notes.Slide.Utils;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Random = System.Random;
using static MajdataPlay.Tests.Game.GamePlay.Judging.FingerSimulation;

#nullable enable
namespace MajdataPlay.Tests.Game.GamePlay.Judging
{
    public sealed partial class JudgeProfileComparisonTests
    {
        const float Frame = 1 / 60f;
        const float Begin = 1f;
        const float StarStart = 1.5f;

        // The limits of the best and of the last Great in the modern mode.
        const float BestSec = 14 * Frame / 3;
        const float WorstSec = 29 * Frame;

        static readonly string[] Traces =
        {
            "exact", "offset 0.2", "offset 0.3", "cut corners", "80% size", "stops short", "0.2 s early", "0.3 s late", "rushed"
        };

        static readonly string[] Strays = { "taps", "touches beside", "touches on the path", "holds beside" };

        /// <summary>The fingers of a frame, read in the way that a slide does.</summary>
        struct SlideInput : ISlideInput
        {
            public List<SlideFinger> Fingers;
            public SlideTracers Tracers;
            public bool IsStarMoving;
            public bool HasLargeAreas;

            public bool IsPressed(SensorArea area, out bool isArcadePressed)
            {
                var bit = NoteZone.Bit(NoteZone.FromTouch(area));
                isArcadePressed = Fingers.Any(x => (x.Direct & bit) != 0);
                return (HasLargeAreas && Tracers.Check(Fingers, NoteZone.FromTouch(area), IsStarMoving)) || isArcadePressed;
            }
        }

        /// <summary>The shapes of the game with their paths from key 1, in ring radii.</summary>
        static List<(string Name, Vector2[][] Paths)> LoadShapes()
        {
            var indices = PrivateMember.GetStaticField<IReadOnlyDictionary<string, int>>(typeof(NoteLoader), "SLIDE_PREFAB_MAP");
            var lines = File.ReadAllLines("Assets/Scenes/Game.unity");
            var first = Array.IndexOf(lines, "  slidePrefab:") + 1;
            var shapes = new List<(string, Vector2[][])>();
            foreach (var pair in indices.Where(x => x.Key != "Ex"))
            {
                if (pair.Key == "wifi")
                {
                    shapes.Add((pair.Key, new[] { 5, 4, 3 }.Select(x => new[] { Center(0), Center(x) }).ToArray()));
                    continue;
                }
                var guid = Regex.Match(lines[first + pair.Value], "guid: ([0-9a-f]+)").Groups[1].Value;
                var bars = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid)).transform;
                using var table = SlideTables.FindTableByName(pair.Key)!;
                var end = table.JudgeQueue.Span[table.JudgeQueue.Length - 1].IncludedAreas[0];
                // The last child is the result text.
                var path = Enumerable.Range(0, bars.childCount - 1).Select(x => (Vector2)bars.GetChild(x).position / JudgeProfiles.Ring);
                shapes.Add((pair.Key, new[] { path.Prepend(Center(0)).Append(Center((int)end)).ToArray() }));
            }
            return shapes;
        }

        /// <summary>Plays a slide.</summary>
        /// <returns>The time when it was done, if it was, and the number of areas that were passed.</returns>
        (float? Seconds, int Passed) PlaySlide(string shape, List<Finger> fingers, JudgeRules rules, float end, float judgeSeconds = 0)
        {
            using var table = shape == "wifi" ? null : SlideTables.FindTableByName(shape)!;
            using var wifi = shape == "wifi" ? SlideTables.GetWifiTable(1) : null;
            var queues = wifi is null ? new[] { table!.JudgeQueue } : new[] { wifi.Left, wifi.Center, wifi.Right };
            var count = queues[0].Length;
            var presses = new TouchPresses(rules, Neighbors);
            var tracers = new SlideTracers();
            using var arcade = rules.SlideCircles > 0 && !rules.SlideWindow ? new ArcadeProgress(queues) { IsCheckable = true } : null;
            float? reached = null;
            var areas = new RealAreas(_camera);
            var begun = new bool[fingers.Count];
            for (var now = .5f; now < end; now += Frame)
            {
                presses.BeginFrame(true);
                areas.BeginFrame();
                var direct = new List<SlideFinger>();
                for (var i = 0; i < fingers.Count; i++)
                {
                    if (fingers[i].Begin > now || fingers[i].End < now)
                    {
                        continue;
                    }
                    var position = fingers[i].Path(now);
                    var (pressed, entered) = areas.Read(i, position, fingers[i].End < now + Frame, (long)(now * 1e7f));
                    presses.AddContact(new TouchContact
                    {
                        Id = i, Position = position, HasBegun = !begun[i], Seconds = now, Direct = pressed, DirectEntered = entered
                    }, true);
                    direct.Add(new SlideFinger { Id = i, Direct = pressed });
                    begun[i] = true;
                }
                areas.EndFrame();
                if (now < Begin - .05f)
                {
                    continue;
                }
                var input = new SlideInput
                {
                    Fingers = rules.SlideCircles > 0 ? presses.SlideFingers.ToList() : direct, Tracers = tracers,
                    IsStarMoving = now >= StarStart, HasLargeAreas = rules.SlideCircles > 0
                };
                var arcadeInput = new SlideInput { Fingers = input.Fingers, Tracers = tracers };
                arcade?.Advance(ref arcadeInput);
                tracers.BeginFrame(input.Fingers);
                SlideArea? last = null;
                for (var i = 0; i < queues.Length; i++)
                {
                    SlideProgress.Advance(ref queues[i], rules.SlideAreasAhead, ref input, ref last);
                }
                if (!queues.All(x => x.IsEmpty))
                {
                    continue;
                }
                if (arcade is null)
                {
                    return (now, count);
                }
                reached ??= now;
                if (SlideEnd.Decide(reached.Value, now, arcade.Remaining == 0, tracers.HasFinger(input.Fingers), judgeSeconds, BestSec, WorstSec) is { } seconds)
                {
                    return (seconds, count);
                }
            }
            return (null, count - queues.Max(x => x.Length));
        }

        static Vector2 At(Vector2[] path, float progress)
        {
            var left = Mathf.Clamp01(progress) * LengthOf(path);
            for (var i = 1; i < path.Length; i++)
            {
                var step = Vector2.Distance(path[i - 1], path[i]);
                if (left <= step && step > 0)
                {
                    return Vector2.Lerp(path[i - 1], path[i], left / step);
                }
                left -= step;
            }
            return path[path.Length - 1];
        }

        static float LengthOf(Vector2[] path) => Enumerable.Range(1, path.Length - 1).Sum(x => Vector2.Distance(path[x - 1], path[x]));

        static Finger Trace(Vector2[] path, string how, float seconds, Vector2 direction)
        {
            var offset = how == "offset 0.2" ? direction * .2f : how == "offset 0.3" ? direction * .3f : Vector2.zero;
            var start = StarStart + (how == "0.2 s early" ? -.2f : how == "0.3 s late" ? .3f : 0);
            var length = how == "rushed" ? seconds * .55f : seconds;
            var cut = how == "cut corners" ? .35f / Mathf.Max(1, LengthOf(path) / 2) : 0;
            return new Finger(start - .08f, start + length + .1f, now =>
            {
                var progress = Mathf.Clamp01((now - start) / length) * (how == "stops short" ? .88f : 1);
                var position = Vector2.zero;
                for (var i = -3; i <= 3; i++)
                {
                    position += At(path, progress + i * cut / 6) / 7;
                }
                return position * (how == "80% size" ? .8f : 1) + offset;
            });
        }

        [Test]
        public void Slides_AreTracedAtLeastAsEasilyAsInTheArcadeProfile()
        {
            var table = new StringBuilder("trace | done in time: arcade, touchscreen, mobile | best grade: arcade, touchscreen\n");
            var shapes = LoadShapes();
            foreach (var how in Traces)
            {
                var random = new Random(3);
                var done = (Arcade: 0, Touch: 0, Mobile: 0);
                var best = (Arcade: 0, Touch: 0);
                foreach (var (name, paths) in shapes)
                {
                    var seconds = LengthOf(paths[0]) / (2 + (float)random.NextDouble() * 4);
                    var angle = (float)random.NextDouble() * 2 * Mathf.PI;
                    var fingers = paths.Select(x => Trace(x, how, seconds, new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)))).ToList();
                    var arcade = PlaySlide(name, fingers, JudgeProfiles.Arcade, StarStart + seconds + .6f);
                    var mobile = PlaySlide(name, fingers, JudgeProfiles.Mobile, StarStart + seconds + .6f);
                    // The judge time is a bit before the end, like in the slide tables.
                    var judge = StarStart + seconds * .85f;
                    var touch = PlaySlide(name, fingers, JudgeProfiles.TouchScreen, StarStart + seconds + .6f, judge);
                    float ErrorOf((float? Seconds, int Passed) x) => x.Seconds is { } time ? Mathf.Max(Mathf.Abs(time - judge) - BestSec, 0) : 9;
                    Assert.That(touch.Passed, Is.GreaterThanOrEqualTo(arcade.Passed), $"{how} {name}");
                    Assert.That(ErrorOf(touch), Is.LessThanOrEqualTo(ErrorOf(arcade) + .0001f), $"{how} {name}: {arcade} {touch}, best {judge}");
                    done.Touch += touch.Seconds is null ? 0 : 1;
                    best.Arcade += ErrorOf(arcade) == 0 ? 1 : 0;
                    best.Touch += ErrorOf(touch) == 0 ? 1 : 0;
                    done.Arcade += arcade.Seconds is null ? 0 : 1;
                    done.Mobile += mobile.Seconds is null ? 0 : 1;
                    Assert.That(mobile.Passed, Is.GreaterThanOrEqualTo(arcade.Passed), $"{how} {name}");
                    Assert.That(mobile.Seconds ?? float.MaxValue, Is.LessThanOrEqualTo(arcade.Seconds ?? float.MaxValue), $"{how} {name}");
                }
                table.AppendLine($"{how} | {done.Arcade} | {done.Touch} | {done.Mobile} of {shapes.Count} | {best.Arcade} | {best.Touch}");
                if (how is not ("offset 0.3" or "stops short"))
                {
                    Assert.That(done.Mobile, Is.EqualTo(shapes.Count), how);
                    Assert.That(done.Touch, Is.EqualTo(shapes.Count), how);
                }
            }
            TestContext.WriteLine(table);
        }

        [Test]
        public void Slides_AreNotAdvancedMoreByOtherNotesThanInTheArcadeProfile()
        {
            var table = new StringBuilder("stray fingers | areas passed: arcade, mobile\n");
            var shapes = LoadShapes();
            foreach (var stray in Strays)
            {
                var random = new Random(5);
                var passed = (Arcade: 0, Mobile: 0);
                foreach (var (name, paths) in shapes)
                {
                    for (var round = 0; round < 3; round++)
                    {
                        var seconds = LengthOf(paths[0]) / (2 + (float)random.NextDouble() * 3);
                        var fingers = Enumerable.Range(0, stray == "holds beside" ? 2 : 6)
                            .Select(_ => CreateStray(stray, paths, seconds, random)).ToList();
                        var arcade = PlaySlide(name, fingers, JudgeProfiles.Arcade, StarStart + seconds);
                        var mobile = PlaySlide(name, fingers, JudgeProfiles.Mobile, StarStart + seconds);
                        var touch = PlaySlide(name, fingers, JudgeProfiles.TouchScreen, StarStart + seconds, StarStart + seconds * .85f);
                        Assert.That(mobile, Is.EqualTo(arcade), $"{stray} {name}");
                        Assert.That(touch, Is.EqualTo(arcade), $"{stray} {name}");
                        passed.Arcade += arcade.Passed;
                        passed.Mobile += mobile.Passed;
                    }
                }
                table.AppendLine($"{stray} | {passed.Arcade} | {passed.Mobile}");
            }
            TestContext.WriteLine(table);
        }

        static Finger CreateStray(string kind, Vector2[][] paths, float seconds, Random random)
        {
            float DistanceTo(int area) => paths.Min(path => Enumerable.Range(0, 41)
                .Min(x => Vector2.Distance(At(path, x / 40f), WideTouchAreas.Center((SensorArea)area))));
            var candidates = Enumerable.Range(0, kind == "taps" ? 8 : WideTouchAreas.SensorCount)
                .Where(x => kind == "taps" || (kind == "touches on the path" ? DistanceTo(x) < .1f : DistanceTo(x) is > .2f and < .5f)).ToList();
            var center = WideTouchAreas.Center((SensorArea)candidates[random.Next(candidates.Count)]) +
                new Vector2((float)random.NextDouble() - .5f, (float)random.NextDouble() - .5f) * .2f;
            var begin = Begin + (float)random.NextDouble() * (StarStart + seconds - Begin);
            var isHold = kind == "holds beside";
            // A finger that rests on a hold is never quite still.
            return new Finger(begin, begin + (isHold ? .7f : .08f),
                now => center + new Vector2(Mathf.Sin(now * 9), Mathf.Cos(now * 7)) * (isHold ? .04f : .02f));
        }
    }
}

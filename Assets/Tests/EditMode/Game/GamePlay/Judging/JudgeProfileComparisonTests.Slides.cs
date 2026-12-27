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
            public bool IsAnyFingerUsed;

            public bool IsPressed(SensorArea area, out bool isArcadePressed)
            {
                var bit = NoteZone.Bit(NoteZone.FromTouch(area));
                isArcadePressed = Fingers.Any(x => (x.Direct & bit) != 0);
                return (HasLargeAreas && Tracers.Check(Fingers, NoteZone.FromTouch(area), IsStarMoving)) || isArcadePressed ||
                    (IsAnyFingerUsed && SlideTracers.IsPressed(Fingers, NoteZone.FromTouch(area)));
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
                    IsStarMoving = now >= StarStart, HasLargeAreas = rules.SlideCircles > 0,
                    IsAnyFingerUsed = rules.SlideAnyFinger && now >= Begin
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
        public void Slides_AreNotAdvancedMoreByOtherNotesInTheTouchScreenProfileThanInTheArcade()
        {
            var table = new StringBuilder("ACCIDENTS stray fingers | areas passed of all, slides done: arcade | touchscreen | mobile | AstroDX model\n");
            var shapes = LoadShapes();
            foreach (var stray in Strays)
            {
                var random = new Random(5);
                var passed = new int[4];
                var done = new int[4];
                var count = (Areas: 0, Slides: 0);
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
                        Assert.That(mobile.Passed, Is.GreaterThanOrEqualTo(arcade.Passed), $"{stray} {name}");
                        Assert.That(touch, Is.EqualTo(arcade), $"{stray} {name}");
                        var astro = PlayAstroSlide(name, fingers, StarStart + seconds, out var areas);
                        foreach (var (i, result) in new[] { arcade, touch, mobile, astro }.Select((x, i) => (i, x)))
                        {
                            passed[i] += result.Passed;
                            done[i] += result.Seconds is null ? 0 : 1;
                        }
                        count = (count.Areas + areas, count.Slides + 1);
                    }
                }
                table.AppendLine($"{stray} ({count.Areas} areas, {count.Slides} slides) | " +
                    string.Join(" | ", passed.Select((x, i) => $"{100f * x / count.Areas:F1}%, {done[i]}")));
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

        /// <summary>Plays a slide by the rules of AstroDX 2.2.0 (judgement.md, sections 3 and 5), without its rule for folded edges.</summary>
        static (float? Seconds, int Passed) PlayAstroSlide(string shape, List<Finger> fingers, float end, out int count)
        {
            using var table = shape == "wifi" ? null : SlideTables.FindTableByName(shape)!;
            using var wifi = shape == "wifi" ? SlideTables.GetWifiTable(1) : null;
            var paths = (wifi is null ? new[] { table!.JudgeQueue } : new[] { wifi.Left, wifi.Center, wifi.Right })
                .Select(x => x.ToArray().Select(y => y.IncludedAreas.ToArray()).ToArray()).ToArray();
            count = paths[0].Length;
            var cleared = paths.Select(_ => -1).ToArray();
            var before = new int[WideTouchAreas.SensorCount];
            for (var now = Begin; now < end; now += Frame)
            {
                var pressed = new int[WideTouchAreas.SensorCount];
                foreach (var finger in fingers.Where(x => x.Begin <= now && x.End >= now))
                {
                    var areas = WideTouchAreas.Sensors(finger.Path(now), 1);
                    for (var i = 0; i < pressed.Length; i++)
                    {
                        pressed[i] += (areas & (1UL << i)) != 0 ? 1 : 0;
                    }
                }
                for (var path = 0; path < paths.Length; path++)
                {
                    var areas = paths[path];
                    var last = areas.Length - 1;
                    var first = cleared[path] + 1;
                    var budget = 1;
                    for (var i = first; i <= last && budget >= 0; i++)
                    {
                        if (wifi is null && areas.Length <= 3 && i == 1)
                        {
                            budget = 0;
                        }
                        var isPressed = areas[i].Any(x => pressed[(int)x] > 0);
                        if (isPressed)
                        {
                            cleared[path] = Mathf.Max(cleared[path], i == last ? i : i - 1);
                            budget = 1;
                        }
                        if (i < last && areas[i].Any(x => pressed[(int)x] < before[(int)x]) && (wifi is null || (!isPressed && i == first)))
                        {
                            cleared[path] = Mathf.Max(cleared[path], i);
                            budget = 2;
                        }
                        budget--;
                    }
                }
                before = pressed;
                if (paths.Select((x, i) => cleared[i] == x.Length - 1).All(x => x))
                {
                    return (now, count);
                }
            }
            return (null, paths.Select((x, i) => cleared[i] + 1).Min());
        }

        static readonly string[] Techniques =
        {
            "one finger traces", "taps along the path", "two fingers take turns", "hand change in the middle",
            "a palm rests on the middle", "sweeps in from beside", "one finger between two slides"
        };

        static Vector2 Rotate(Vector2 position, float degrees) => Quaternion.Euler(0, 0, degrees) * position;

        /// <summary>Creates the fingers of a technique. A tap on the head always comes first.</summary>
        /// <param name="aim">How far the fingers land beside the path, in ring radii.</param>
        static List<Finger> CreateTechnique(string technique, Vector2[] path, float seconds, float aim, Random random)
        {
            Vector2 Miss()
            {
                var angle = (float)random.NextDouble() * 2 * Mathf.PI;
                return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * aim;
            }
            Vector2 Star(float now) => At(path, (now - StarStart) / seconds);
            var end = StarStart + seconds;
            var fingers = new List<Finger> { Tap(Begin, path[0]) };
            Finger Trace(float from, float to)
            {
                var miss = Miss();
                return new Finger(from, to, now => Star(now) + miss);
            }
            switch (technique)
            {
                case "one finger traces":
                    fingers.Add(Trace(StarStart - .08f, end + .1f));
                    break;
                case "taps along the path":
                    // Eight taps a second with each of two hands.
                    for (var now = StarStart; now < end + .1f; now += .0625f)
                    {
                        fingers.Add(Tap(now, Star(now) + Miss()));
                    }
                    break;
                case "two fingers take turns":
                    for (var i = 0; i < 4; i++)
                    {
                        fingers.Add(Trace(StarStart - .05f + i * seconds / 4, StarStart + (i + 1) * seconds / 4 + (i == 3 ? .1f : .02f)));
                    }
                    break;
                case "hand change in the middle":
                    fingers.Add(Trace(StarStart - .08f, StarStart + seconds * .45f));
                    fingers.Add(Trace(StarStart + seconds * .55f, end + .1f));
                    break;
                case "a palm rests on the middle":
                    var middle = At(path, .5f) + Miss();
                    for (var i = 0; i < 5; i++)
                    {
                        var part = middle + Rotate(new Vector2(.25f, 0), i * 72);
                        fingers.Add(new Finger(StarStart + seconds * .2f, StarStart + seconds * .8f, _ => part));
                    }
                    fingers.Add(Trace(StarStart - .08f, StarStart + seconds * .25f));
                    fingers.Add(Trace(StarStart + seconds * .75f, end + .1f));
                    break;
                case "sweeps in from beside":
                    var direction = At(path, .3f) - At(path, 0);
                    var side = new Vector2(-direction.y, direction.x).normalized * (random.Next(2) == 0 ? .5f : -.5f);
                    var miss = Miss();
                    fingers.Add(new Finger(StarStart, end + .1f, now => Star(now) + miss + side * Mathf.Clamp01(1 - (now - StarStart) / (seconds * .3f))));
                    break;
            }
            return fingers;
        }

        /// <summary>Compares techniques that do not trace a slide with one finger on its arcade areas.</summary>
        [Test]
        public void Slides_Techniques()
        {
            var table = new StringBuilder("TECHNIQUES slides done | beside the path | arcade | touchscreen | mobile | AstroDX model\n");
            var shapes = LoadShapes().Where(x => x.Name != "wifi").ToList();
            foreach (var technique in Techniques)
            {
                foreach (var aim in new[] { 0, .1f, .2f, .3f })
                {
                    var random = new Random(7);
                    var done = new int[4];
                    var count = 0;
                    foreach (var (name, paths) in shapes)
                    {
                        var seconds = Mathf.Max(.3f, LengthOf(paths[0]) / (2 + (float)random.NextDouble() * 3));
                        var end = StarStart + seconds + .6f;
                        var slides = new List<List<Finger>>();
                        if (technique == "one finger between two slides")
                        {
                            // The second slide is the same one key further. The finger goes between both, so in the second it is mirrored.
                            var between = paths[0].Select(x => (x + Rotate(x, -45)) / 2).ToArray();
                            var trace = CreateTechnique("one finger traces", between, seconds, aim, random)[1];
                            slides.Add(new List<Finger> { Tap(Begin, paths[0][0]), trace });
                            slides.Add(new List<Finger> { Tap(Begin, paths[0][0]), new(trace.Begin, trace.End, now => Rotate(trace.Path(now), 45)) });
                        }
                        else
                        {
                            slides.Add(CreateTechnique(technique, paths[0], seconds, aim, random));
                        }
                        count++;
                        var judge = StarStart + seconds * .85f;
                        done[0] += slides.All(x => PlaySlide(name, x, JudgeProfiles.Arcade, end).Seconds != null) ? 1 : 0;
                        done[1] += slides.All(x => PlaySlide(name, x, JudgeProfiles.TouchScreen, end, judge).Seconds != null) ? 1 : 0;
                        done[2] += slides.All(x => PlaySlide(name, x, JudgeProfiles.Mobile, end).Seconds != null) ? 1 : 0;
                        done[3] += slides.All(x => PlayAstroSlide(name, x, end, out _).Seconds != null) ? 1 : 0;
                    }
                    Assert.That(done[1], Is.GreaterThanOrEqualTo(done[0]), technique);
                    Assert.That(done[2], Is.GreaterThanOrEqualTo(done[1]), technique);
                    table.AppendLine($"{technique} | {aim} R | " + string.Join(" | ", done.Select(x => $"{100f * x / count:F0}%")));
                }
            }
            TestContext.WriteLine(table);
        }
    }
}

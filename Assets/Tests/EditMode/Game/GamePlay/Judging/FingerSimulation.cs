using System;
using System.Collections.Generic;
using System.Linq;
using MajdataPlay.IO;
using MajdataPlay.Scenes.Game.Judging;
using UnityEngine;
using Random = System.Random;

#nullable enable
namespace MajdataPlay.Tests.Game.GamePlay.Judging
{
    /// <summary>Plays taps and touches with fingers in the way the notes use the input.</summary>
    internal static class FingerSimulation
    {
        /// <summary>The arcade areas of the simulation.</summary>
        internal interface IAreas
        {
            void BeginFrame();
            /// <summary>Gets the zones under a finger and those that it entered in this frame.</summary>
            (ulong Direct, ulong Entered) Read(int finger, Vector2 position, bool isEnded, long ticks);
            void EndFrame();
        }

        /// <summary>Small circles around the centers.</summary>
        sealed class SmallAreas : IAreas
        {
            readonly Dictionary<int, ulong> _previous = new();

            public void BeginFrame() { }
            public void EndFrame() { }

            public (ulong Direct, ulong Entered) Read(int finger, Vector2 position, bool isEnded, long ticks)
            {
                var sensors = 0UL;
                for (var i = 0; i < WideTouchAreas.SensorCount; i++)
                {
                    if ((WideTouchAreas.Center((SensorArea)i) - position).magnitude <= ArcadeRadius)
                    {
                        sensors |= 1UL << i;
                    }
                }
                var zones = NoteZone.FromAreas(0, sensors, new AreaMap());
                var entered = zones & ~(_previous.TryGetValue(finger, out var previous) ? previous : 0);
                _previous[finger] = zones;
                return (zones, entered);
            }
        }

        const float Frame = 1 / 60f;
        internal const float ArcadeRadius = .25f;
        const float Early = .15f;

        static float Late(int zone) => NoteZone.IsTouch(zone) ? .3f : .15f;

        internal sealed class Note : ITouchTarget
        {
            public int Zone;
            public float Seconds;
            public float? Error;
            public bool IsDone;
            public PlayedSong Song = null!;
            public List<Note>? Group;

            public void AcceptTouch(float seconds)
            {
                Error = seconds - Seconds;
                Finish();
            }

            public void Finish()
            {
                IsDone = true;
                Song.Presses?.OnJudged(Zone);
            }
        }

        /// <summary>A finger that is on the screen from one time to another.</summary>
        internal readonly struct Finger
        {
            public readonly float Begin, End;
            public readonly Func<float, Vector2> Path;
            public Finger(float begin, float end, Func<float, Vector2> path) => (Begin, End, Path) = (begin, end, path);
        }

        internal sealed class PlayedSong
        {
            public TouchPresses? Presses;
            public List<Note> Notes = new();

            public IAreas Areas = null!;

            /// <summary>Plays a chart and gets its notes in the order of their times.</summary>
            public static List<Note> Play(IEnumerable<(int Zone, float Seconds)> chart, List<Finger> fingers, JudgeRules rules, IAreas? areas = null)
            {
                var song = new PlayedSong { Presses = rules.HasWideAreas ? new TouchPresses(rules, Neighbors) : null, Areas = areas ?? new SmallAreas() };
                song.Notes = chart.OrderBy(x => x.Seconds)
                    .Select(x => new Note { Zone = x.Zone, Seconds = x.Seconds, Song = song }).ToList();
                song.FindGroups();
                song.Run(fingers);
                return song.Notes;
            }

            /// <summary>Hits the other touches of a group when more than half of it is hit, as TouchGroup does.</summary>
            void HitGroups(float now)
            {
                foreach (var note in Notes)
                {
                    if (note.IsDone || note.Group is not { } group || now < note.Seconds - Early)
                    {
                        continue;
                    }
                    var hit = group.Where(x => x.Error is not null).ToList();
                    if (hit.Count * 2 > group.Count)
                    {
                        note.AcceptTouch(note.Seconds + hit[0].Error!.Value);
                    }
                }
            }

            /// <summary>Joins the simultaneous touches on neighboring areas.</summary>
            void FindGroups()
            {
                foreach (var touches in Notes.Where(x => NoteZone.IsTouch(x.Zone)).GroupBy(x => x.Seconds))
                {
                    foreach (var note in touches)
                    {
                        if (note.Group is not null)
                        {
                            continue;
                        }
                        var group = note.Group = new List<Note> { note };
                        for (var i = 0; i < group.Count; i++)
                        {
                            foreach (var other in touches.Where(x => x.Group is null && AreNeighbors(group[i].Zone, x.Zone)))
                            {
                                other.Group = group;
                                group.Add(other);
                            }
                        }
                    }
                }
            }

            void Run(List<Finger> fingers)
            {
                var begun = new bool[fingers.Count];
                var end = Notes.Max(x => x.Seconds) + 1;
                for (var now = Frame; now < end; now += Frame)
                {
                    Presses?.BeginFrame(true);
                    Areas.BeginFrame();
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
                        var ticks = (long)(seconds * 1e6f) * 100 + i;
                        var (direct, entered) = Areas.Read(i, position, finger.End < now, ticks);
                        for (var zone = 0; zone < NoteZone.Count; zone++)
                        {
                            if ((entered & NoteZone.Bit(zone)) != 0)
                            {
                                clicks.Add((zone, seconds, ticks));
                            }
                        }
                        Presses?.AddContact(new TouchContact
                        {
                            Id = i, Position = position, HasBegun = !begun[i], Seconds = seconds, Ticks = ticks,
                            Direct = direct, DirectEntered = entered
                        }, true);
                        begun[i] = true;
                    }
                    Areas.EndFrame();
                    clicks.Sort((a, b) => a.Seconds.CompareTo(b.Seconds));
                    foreach (var note in Notes)
                    {
                        Step(note, now, clicks);
                    }
                    Presses?.Assign(now);
                    HitGroups(now);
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
                    if (Presses?.IsSpent(zone, seconds, ticks) == true ||
                        (!NoteZone.IsTouch(zone) && Presses?.TryDefer(zone, seconds, ticks) == true))
                    {
                        continue;
                    }
                    note.AcceptTouch(Presses?.Adjust(zone, seconds, note.Seconds, ticks) ?? seconds);
                    return;
                }
            }
        }

        internal static Finger Tap(float seconds, Vector2 position, float length = .06f) => new(seconds, seconds + length, _ => position);

        /// <summary>The error that counts. A press on a touch is Critical up to 150 ms after it.</summary>
        internal static float Badness(Note note) => note.Error is not { } error ? 1f
            : NoteZone.IsTouch(note.Zone) ? Math.Max(0, error - .15f) : Math.Abs(error);

        /// <summary>Checks whether two touches belong to one group. This is the table of NoteLoader.</summary>
        internal static bool AreNeighbors(int zone, int other) => IsNeighbor(zone, other) || IsNeighbor(other, zone);

        internal static readonly ulong[] Neighbors = Enumerable.Range(0, WideTouchAreas.SensorCount)
            .Select(x => Enumerable.Range(0, WideTouchAreas.SensorCount)
                .Where(y => AreNeighbors(NoteZone.FromTouch((SensorArea)x), NoteZone.FromTouch((SensorArea)y)))
                .Aggregate(0UL, (mask, y) => mask | NoteZone.Bit(NoteZone.FromTouch((SensorArea)y)))).ToArray();

        static bool IsNeighbor(int zone, int other)
        {
            var (from, to) = (NoteZone.AreaOf(zone), NoteZone.AreaOf(other));
            var index = (from - SensorArea.A1) % 8;
            return from switch
            {
                <= SensorArea.A8 => to == SensorArea.B1 + index || to == SensorArea.D1 + index || to == SensorArea.D1 + (index + 1) % 8 ||
                                    to == SensorArea.E1 + index || to == SensorArea.E1 + (index + 1) % 8,
                <= SensorArea.B8 => to == SensorArea.C || to == SensorArea.B1 + (index + 1) % 8 || to == SensorArea.E1 + index ||
                                    to == SensorArea.E1 + (index + 1) % 8,
                >= SensorArea.D1 and <= SensorArea.D8 => to == SensorArea.E1 + (from - SensorArea.D1),
                _ => false
            };
        }

        internal static Vector2 Center(int zone) => NoteZone.Center(zone, new AreaMap());

        internal static readonly string[] TouchKinds =
        {
            "group, 1 finger", "group, 2 fingers", "group, 3 fingers", "group, sliding", "fast groups, 2 fingers", "run, taps", "run, sliding"
        };

        /// <summary>Creates touches on neighboring areas and fingers that play them.</summary>
        /// <param name="aim">The limit of the aiming error in ring radii.</param>
        internal static ((int, float)[] Notes, List<Finger> Fingers) TouchPattern(string kind, Random random, float aim)
        {
            var notes = new List<(int, float)>();
            var fingers = new List<Finger>();
            float Spread(float size) => (float)(random.NextDouble() * 2 - 1) * size;
            Vector2 Aim(Vector2 position) => position + new Vector2(Spread(aim), Spread(aim));
            var isRun = kind.StartsWith("run");
            var step = isRun ? .0625f + (float)random.NextDouble() * .04f : kind.StartsWith("fast") ? .2f : .5f;
            var zone = NoteZone.FromTouch(SensorArea.B1 + random.Next(25));
            var path = new List<Vector2>();
            for (var beat = 0; beat < (isRun ? 24 : 8); beat++)
            {
                var seconds = 1 + beat * step;
                if (isRun)
                {
                    // Each touch is beside the one before it.
                    var next = Enumerable.Range(NoteZone.FromTouch(SensorArea.B1), 25).Where(x => AreNeighbors(zone, x)).ToList();
                    zone = next[random.Next(next.Count)];
                    notes.Add((zone, seconds));
                    path.Add(Aim(Center(zone)));
                    if (kind == "run, taps")
                    {
                        fingers.Add(Tap(seconds + Spread(.04f), path[beat], .07f));
                    }
                    continue;
                }
                var group = new List<int> { NoteZone.FromTouch(SensorArea.B1 + random.Next(25)) };
                var size = random.Next(3, 8);
                while (group.Count < size)
                {
                    var beside = Enumerable.Range(NoteZone.FromTouch(SensorArea.B1), 25)
                        .Where(x => !group.Contains(x) && group.Any(y => AreNeighbors(x, y))).ToList();
                    group.Add(beside[random.Next(beside.Count)]);
                }
                notes.AddRange(group.Select(x => (x, seconds)));
                if (kind == "group, sliding")
                {
                    // One finger wipes over the group in 150 ms.
                    var stops = group.OrderBy(x => Center(x).x).Select(x => Aim(Center(x))).ToList();
                    var begin = seconds - .05f + Spread(.03f);
                    fingers.Add(new Finger(begin, begin + .15f, now => Along(stops, (now - begin) / .15f)));
                    continue;
                }
                var count = kind.Contains("1") ? 1 : kind.Contains("2") ? 2 : 3;
                // The fingers share the group from left to right.
                var parts = group.OrderBy(x => Center(x).x).Select((x, i) => (x, i * count / size)).GroupBy(x => x.Item2);
                foreach (var part in parts)
                {
                    var center = part.Aggregate(Vector2.zero, (sum, x) => sum + Center(x.x)) / part.Count();
                    fingers.Add(Tap(seconds + Spread(.04f), Aim(center), .08f));
                }
            }
            if (kind == "run, sliding")
            {
                fingers.Add(new Finger(1, 1 + 23 * step, now => Along(path, (now - 1) / (23 * step))));
            }
            return (notes.ToArray(), fingers);
        }

        static Vector2 Along(List<Vector2> points, float progress)
        {
            var at = Mathf.Clamp01(progress) * (points.Count - 1);
            var index = Math.Min((int)at, points.Count - 2);
            return Vector2.Lerp(points[index], points[index + 1], at - index);
        }

        internal static IEnumerable<(string Name, (int, float)[] Notes)> Patterns()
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
    }
}

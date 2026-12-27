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
                var song = new PlayedSong { Presses = rules.HasWideAreas ? new TouchPresses(rules) : null, Areas = areas ?? new SmallAreas() };
                song.Notes = chart.OrderBy(x => x.Seconds)
                    .Select(x => new Note { Zone = x.Zone, Seconds = x.Seconds, Song = song }).ToList();
                song.Run(fingers);
                return song.Notes;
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

        internal static Vector2 Center(int zone) => NoteZone.Center(zone, new AreaMap());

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

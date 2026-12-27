using System.Collections.Generic;
using UnityEngine;

#nullable enable
namespace MajdataPlay.Scenes.Game.Judging
{
    /// <summary>One finger as the slides see it.</summary>
    internal struct SlideFinger
    {
        public int Id;
        /// <summary>The position in ring radii.</summary>
        public Vector2 Position;
        /// <summary>The zones that the finger presses in the arcade profile.</summary>
        public ulong Direct;
        /// <summary>The zones that it presses while it traces a slide.</summary>
        public ulong Traced;
    }

    /// <summary>
    /// Finds the fingers that trace a slide. Unless <see cref="JudgeRules.SlideAnyFinger"/> is set, only they can press its
    /// larger areas.
    /// </summary>
    /// <remarks>
    /// With larger areas for every finger, a hand that plays the notes beside a slide advances it by accident. A finger
    /// traces the slide once it pressed the arcade area of one that is next on the path and then moved on. So taps and
    /// holds only do what they also do in the arcade.
    /// </remarks>
    internal sealed class SlideTracers
    {
        struct Tracer
        {
            public int Id;
            public Vector2 Start;
            public bool HasMoved;
        }

        readonly List<Tracer> _tracers = new();

        /// <summary>Starts a frame. The parts of a connected slide share their tracers and can all call it.</summary>
        public void BeginFrame(IReadOnlyList<SlideFinger> fingers)
        {
            for (var i = _tracers.Count - 1; i >= 0; i--)
            {
                var tracer = _tracers[i];
                if (Find(fingers, tracer.Id) is not { } finger)
                {
                    _tracers.RemoveAt(i);
                    continue;
                }
                tracer.HasMoved |= (finger.Position - tracer.Start).magnitude >= JudgeProfiles.SlideTraceDistance;
                _tracers[i] = tracer;
            }
        }

        /// <summary>Checks whether a finger that traces the slide presses an area that is next on its path.</summary>
        /// <param name="zone">The zone of the area.</param>
        /// <param name="isStarMoving">Whether the star has started. Before that only the arcade areas count.</param>
        public bool Check(IReadOnlyList<SlideFinger> fingers, int zone, bool isStarMoving)
        {
            var bit = NoteZone.Bit(zone);
            var isPressed = false;
            for (var i = 0; i < fingers.Count; i++)
            {
                var finger = fingers[i];
                var index = IndexOf(finger.Id);
                if ((finger.Direct & bit) != 0 && index < 0)
                {
                    _tracers.Add(new Tracer { Id = finger.Id, Start = finger.Position });
                }
                isPressed |= isStarMoving && index >= 0 && _tracers[index].HasMoved && (finger.Traced & bit) != 0;
            }
            return isPressed;
        }

        /// <summary>Lets the fingers on the round area of a zone trace the slide, as if they had traced it before.</summary>
        public void Add(IReadOnlyList<SlideFinger> fingers, int zone)
        {
            for (var i = 0; i < fingers.Count; i++)
            {
                var finger = fingers[i];
                if ((finger.Traced & NoteZone.Bit(zone)) == 0)
                {
                    continue;
                }
                var tracer = new Tracer { Id = finger.Id, Start = finger.Position, HasMoved = true };
                var index = IndexOf(finger.Id);
                if (index < 0)
                {
                    _tracers.Add(tracer);
                }
                else
                {
                    _tracers[index] = tracer;
                }
            }
        }

        /// <summary>Checks whether any finger is on the round area of a zone.</summary>
        public static bool IsPressed(IReadOnlyList<SlideFinger> fingers, int zone)
        {
            for (var i = 0; i < fingers.Count; i++)
            {
                if ((fingers[i].Traced & NoteZone.Bit(zone)) != 0)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Checks whether a finger that traces the slide is still on the screen.</summary>
        public bool HasFinger(IReadOnlyList<SlideFinger> fingers)
        {
            foreach (var tracer in _tracers)
            {
                if (Find(fingers, tracer.Id) is not null)
                {
                    return true;
                }
            }
            return false;
        }

        int IndexOf(int id)
        {
            for (var i = 0; i < _tracers.Count; i++)
            {
                if (_tracers[i].Id == id)
                {
                    return i;
                }
            }
            return -1;
        }

        static SlideFinger? Find(IReadOnlyList<SlideFinger> fingers, int id)
        {
            for (var i = 0; i < fingers.Count; i++)
            {
                if (fingers[i].Id == id)
                {
                    return fingers[i];
                }
            }
            return null;
        }
    }
}

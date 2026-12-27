using System;
using System.Collections.Generic;
using MajdataPlay.IO;
using UnityEngine;

#nullable enable
namespace MajdataPlay.Scenes.Game.Judging
{
    /// <summary>A note that a finger beside its arcade area can press.</summary>
    internal interface ITouchTarget
    {
        /// <summary>Judges the note as if it was pressed at a chart time.</summary>
        void AcceptTouch(float seconds);
    }

    /// <summary>The places where notes wait: the keys, the heads between two keys and the touch areas.</summary>
    internal static class NoteZone
    {
        public const int Count = BetweenKeys + WideTouchAreas.KeyCount + WideTouchAreas.SensorCount;
        const int BetweenKeys = WideTouchAreas.KeyCount;
        const int Touch = BetweenKeys + WideTouchAreas.KeyCount;

        /// <summary>Gets the zone of a tap or hold from its key index, which is above 8 for the heads between two keys.</summary>
        public static int FromKeyIndex(int keyIndex) => keyIndex - 1;
        public static int FromTouch(SensorArea area) => Touch + (int)area;
        public static bool IsTouch(int zone) => zone >= Touch;
        public static ulong Bit(int zone) => 1UL << zone;

        /// <summary>Gets the zones that belong to pressed keys and areas.</summary>
        /// <param name="keys">The pressed keys of the ring.</param>
        /// <param name="sensors">The pressed touch areas.</param>
        /// <param name="map">Where the chart moved the areas to.</param>
        public static ulong FromAreas(uint keys, ulong sensors, AreaMap map)
        {
            var zones = 0UL;
            for (var i = 0; i < WideTouchAreas.SensorCount; i++)
            {
                if (map.Reads(map.Sensors[i], sensors))
                {
                    zones |= Bit(FromTouch((SensorArea)i));
                }
            }
            var isKeyOn = 0u;
            for (var i = 0; i < WideTouchAreas.KeyCount; i++)
            {
                if (map.Reads(map.Keys[i], keys))
                {
                    isKeyOn |= 1u << i;
                }
            }
            for (var i = 0; i < WideTouchAreas.KeyCount; i++)
            {
                if ((isKeyOn & (1u << i)) != 0 || (zones & Bit(FromTouch(SensorArea.A1 + i))) != 0)
                {
                    zones |= Bit(i);
                }
                var neighbors = (1u << i) | (1u << ((i + 7) % 8));
                if ((isKeyOn & neighbors) != 0 || (zones & Bit(FromTouch(SensorArea.D1 + i))) != 0)
                {
                    zones |= Bit(BetweenKeys + i);
                }
            }
            return zones;
        }

        /// <summary>Gets the center of a zone in ring radii.</summary>
        public static Vector2 Center(int zone, AreaMap map) =>
            WideTouchAreas.Center((SensorArea)map.Sensors[(int)AreaOf(zone)].Primary);

        /// <summary>Gets the touch area of a zone.</summary>
        public static SensorArea AreaOf(int zone) => zone switch
        {
            >= Touch => (SensorArea)(zone - Touch),
            >= BetweenKeys => SensorArea.D1 + (zone - BetweenKeys),
            _ => SensorArea.A1 + zone
        };
    }

    /// <summary>The physical areas that each area of the chart reads.</summary>
    internal sealed class AreaMap
    {
        /// <summary>The second area is -1 when there is only one.</summary>
        public readonly (int Primary, int Secondary)[] Keys = new (int, int)[WideTouchAreas.KeyCount];
        public readonly (int Primary, int Secondary)[] Sensors = new (int, int)[WideTouchAreas.SensorCount];

        public AreaMap()
        {
            for (var i = 0; i < Keys.Length; i++)
            {
                Keys[i] = (i, -1);
            }
            for (var i = 0; i < Sensors.Length; i++)
            {
                Sensors[i] = (i, -1);
            }
        }

        public bool Reads((int Primary, int Secondary) source, ulong areas) =>
            (areas & (1UL << source.Primary)) != 0 || (source.Secondary >= 0 && (areas & (1UL << source.Secondary)) != 0);
    }

    /// <summary>One finger in one input frame.</summary>
    internal struct TouchContact
    {
        public int Id;
        /// <summary>The position relative to the center of the ring, in ring radii.</summary>
        public Vector2 Position;
        /// <summary>Whether the finger touched the screen in this frame.</summary>
        public bool HasBegun;
        /// <summary>The chart time of the position.</summary>
        public float Seconds;
        public long Ticks;
        /// <summary>The zones that the finger presses in the arcade profile.</summary>
        public ulong Direct;
        /// <summary>The zones that it entered in this frame in the arcade profile.</summary>
        public ulong DirectEntered;
        /// <summary>All zones that it presses, including the direct ones.</summary>
        public ulong Wide;
        /// <summary>The zones of <see cref="Wide"/> that it entered in this frame.</summary>
        public ulong WideEntered;
        /// <summary>The zones that it left in this frame by moving.</summary>
        public ulong WideLeft;
    }

    /// <summary>
    /// Gives presses beside the arcade areas to notes.
    /// </summary>
    /// <remarks>
    /// The arcade judgement runs first and is not changed, so a press inside an arcade area never gets a worse result.
    /// Only a press that found no note there can judge a tap or hold beside it, and only one: the closest in time, then in
    /// distance. When an early press could still be replaced by a better one, the note waits for that. A direct press that
    /// follows on a note that was already judged this way is ignored, so that it does not hit the next note of its zone.
    /// The only direct presses that change are early ones on a tap by a finger that touches a better note too. They also
    /// wait, and count as in the arcade when nothing better comes.
    /// Touches are easier, since an early press on one is Critical: a finger gets all of one time that are around it, and
    /// a moving finger gets each one that it passes.
    /// </remarks>
    internal sealed class TouchPresses
    {
        struct Zone
        {
            /// <summary>The note that waits in the zone and is inside its window in this frame.</summary>
            public ITouchTarget? Head;
            public float HeadSeconds;
            /// <summary>Whether a note waited here in this frame, even if it is judged now.</summary>
            public bool HadHead;
            /// <summary>Whether <see cref="HeadSeconds"/> belongs to the note in front.</summary>
            public bool HasHeadSeconds;
            public bool IsHeadDirectOnly;
            /// <summary>The time of the note before the head, or NaN.</summary>
            public float LastSeconds;
            /// <summary>The time of the last note if a wide press judged it, or NaN.</summary>
            public float WideSeconds;
            /// <summary>The finger of that press while it stays in the zone.</summary>
            public int? WideContact;
            public bool HasPending;
            public Press Pending;
        }

        struct Press
        {
            public ITouchTarget Target;
            public float Seconds;
            /// <summary>The error of the press after all rules.</summary>
            public float Error;
            public int Contact;
        }

        readonly Zone[] _zones = new Zone[NoteZone.Count];
        readonly Dictionary<int, (ulong Wide, int Frame)> _previousWide = new();
        readonly List<int> _endedContacts = new();
        readonly List<TouchContact> _contacts = new();
        readonly List<SlideFinger> _slideFingers = new();
        readonly JudgeRules _rules;
        readonly ulong[] _neighbors;
        ulong _claims;
        int _frame;

        /// <param name="rules">The rules of the song.</param>
        /// <param name="neighbors">The zones of the touch areas beside each touch area.</param>
        public TouchPresses(JudgeRules rules, ulong[] neighbors)
        {
            _rules = rules;
            _neighbors = neighbors;
            Reset();
        }

        /// <summary>The zones that any finger presses.</summary>
        public ulong Pressed { get; private set; }

        /// <summary>The fingers on the screen as the slides see them.</summary>
        public IReadOnlyList<SlideFinger> SlideFingers => _slideFingers;

        /// <summary>The map used for the contacts of the frame.</summary>
        public AreaMap Map { get; } = new();

        public void Reset()
        {
            for (var i = 0; i < _zones.Length; i++)
            {
                _zones[i] = new Zone { LastSeconds = float.NaN, WideSeconds = float.NaN };
            }
            _contacts.Clear();
            _slideFingers.Clear();
            _claims = 0;
            Pressed = 0;
        }

        /// <summary>Starts a frame. Call it before the notes look for presses.</summary>
        /// <param name="isNewInput">Whether the fingers of a new input frame follow. Otherwise they stay where they are.</param>
        public void BeginFrame(bool isNewInput)
        {
            _contacts.Clear();
            if (isNewInput)
            {
                RemoveEndedContacts();
                _frame++;
                Pressed = 0;
                _slideFingers.Clear();
            }
            for (var i = 0; i < _zones.Length; i++)
            {
                ref var zone = ref _zones[i];
                zone.Head = null;
                zone.HadHead = false;
            }
        }

        /// <summary>Adds a finger. Its wide zones are filled in here.</summary>
        /// <param name="contact">The finger with its direct zones.</param>
        /// <param name="isOnField">Whether the position can press the round areas and directions.</param>
        public void AddContact(TouchContact contact, bool isOnField)
        {
            var keys = 0u;
            var sensors = 0UL;
            if (isOnField)
            {
                keys = _rules.KeysByDirection ? WideTouchAreas.Keys(contact.Position) : 0;
                sensors = _rules.TouchCircles > 0 ? WideTouchAreas.Sensors(contact.Position, _rules.TouchCircles) : 0;
            }
            // The directions reach half of the way to the next key, so they do not press the heads between two keys.
            contact.Wide = contact.Direct | NoteZone.FromAreas(0, sensors, Map) | (NoteZone.FromAreas(keys, 0, Map) & 0xFF);
            var previous = _previousWide.TryGetValue(contact.Id, out var known) ? known.Wide : contact.HasBegun ? 0 : contact.Wide;
            contact.WideEntered = contact.Wide & ~previous;
            contact.WideLeft = previous & ~contact.Wide;
            _previousWide[contact.Id] = (contact.Wide, _frame);
            Pressed |= contact.Wide;
            if (_rules.SlideCircles > 0)
            {
                var traced = isOnField ? WideTouchAreas.Sensors(contact.Position, _rules.SlideCircles) : 0;
                _slideFingers.Add(new SlideFinger
                {
                    Id = contact.Id, Position = contact.Position, Direct = contact.Direct,
                    Traced = contact.Direct | NoteZone.FromAreas(0, traced, Map)
                });
            }

            for (var i = 0; i < _zones.Length; i++)
            {
                if (_zones[i].WideContact == contact.Id && (contact.Wide & NoteZone.Bit(i)) == 0)
                {
                    _zones[i].WideContact = null;
                }
            }
            var index = _contacts.Count;
            while (index > 0 && _contacts[index - 1].Seconds > contact.Seconds)
            {
                index--;
            }
            _contacts.Insert(index, contact);
        }

        void RemoveEndedContacts()
        {
            _endedContacts.Clear();
            foreach (var pair in _previousWide)
            {
                if (pair.Value.Frame != _frame)
                {
                    _endedContacts.Add(pair.Key);
                }
            }
            foreach (var id in _endedContacts)
            {
                _previousWide.Remove(id);
            }
        }

        /// <summary>Reports the note that waits in a zone while it is inside its window.</summary>
        /// <param name="isDirectOnly">Whether only a press in the arcade area counts, as for a mine.</param>
        public void AddHead(int zone, ITouchTarget target, float seconds, bool isDirectOnly)
        {
            ref var item = ref _zones[zone];
            item.Head = target;
            item.HeadSeconds = seconds;
            item.HadHead = true;
            item.HasHeadSeconds = true;
            item.IsHeadDirectOnly = isDirectOnly;
        }

        /// <summary>Reports that the note in front of a zone is judged.</summary>
        public void OnJudged(int zone)
        {
            ref var item = ref _zones[zone];
            item.LastSeconds = item.HasHeadSeconds ? item.HeadSeconds : float.NaN;
            item.HasHeadSeconds = false;
            item.WideSeconds = float.NaN;
            item.WideContact = null;
            item.Head = null;
            item.HasPending = false;
        }

        /// <summary>Reports zones where a finger has something to do that is not a new note, such as a hold or a slide.</summary>
        public void Claim(ulong zones) => _claims |= zones;

        /// <summary>Checks whether a direct press belongs to the note before, which a wide press judged already.</summary>
        /// <param name="zone">The zone of the press.</param>
        /// <param name="seconds">The chart time of the press.</param>
        /// <param name="ticks">The input time of the press.</param>
        public bool IsSpent(int zone, float seconds, long ticks)
        {
            ref var item = ref _zones[zone];
            // An early press on a touch is Critical, so it cannot spoil the next one.
            if (float.IsNaN(item.WideSeconds) || (NoteZone.IsTouch(zone)))
            {
                return false;
            }
            if (item.WideContact is { } id && FindEntry(zone, ticks) is { } contact && contact.Id == id)
            {
                return true;
            }
            if (Math.Abs(seconds - item.WideSeconds) > Math.Abs(seconds - item.HeadSeconds))
            {
                return false;
            }
            item.WideSeconds = float.NaN;
            return true;
        }

        /// <summary>
        /// Lets an early direct press on a tap wait for a better one if the finger was meant for another note that it also
        /// touches, such as a touch beside the key. The press still counts when no other one comes.
        /// </summary>
        /// <param name="zone">The zone of the tap.</param>
        /// <param name="seconds">The chart time of the press.</param>
        /// <param name="ticks">The input time of the press.</param>
        /// <returns>Whether the press waits.</returns>
        public bool TryDefer(int zone, float seconds, long ticks)
        {
            ref var item = ref _zones[zone];
            var error = seconds - item.HeadSeconds;
            if (!_rules.HasWideAreas || error >= -JudgeProfiles.EarlyPressLimit || item.Head is null ||
                FindEntry(zone, ticks) is not { } contact)
            {
                return false;
            }
            for (var i = 0; i < _zones.Length; i++)
            {
                ref var other = ref _zones[i];
                if (i == zone || (contact.DirectEntered & NoteZone.Bit(i)) == 0 ||
                    !((other.HasHeadSeconds && Math.Abs(seconds - other.HeadSeconds) < -error) || Math.Abs(seconds - other.LastSeconds) < -error))
                {
                    continue;
                }
                seconds = Adjust(zone, seconds, item.HeadSeconds, !contact.HasBegun);
                Wait(ref item, new Press
                {
                    Target = item.Head, Seconds = seconds, Error = seconds - item.HeadSeconds, Contact = contact.Id
                });
                return true;
            }
            return false;
        }

        /// <summary>Applies the rule for a finger that slides into a key.</summary>
        public float Adjust(int zone, float seconds, float noteSeconds, long ticks) =>
            FindEntry(zone, ticks) is { HasBegun: false } ? Adjust(zone, seconds, noteSeconds, true) : seconds;

        float Adjust(int zone, float seconds, float noteSeconds, bool isSlidingIn) =>
            isSlidingIn && _rules.SlideIntoKeys && !NoteZone.IsTouch(zone)
                ? noteSeconds + (seconds - noteSeconds) * JudgeProfiles.SlideIntoKeyFactor
                : seconds;

        TouchContact? FindEntry(int zone, long ticks)
        {
            foreach (var contact in _contacts)
            {
                if (contact.Ticks == ticks && (contact.DirectEntered & NoteZone.Bit(zone)) != 0)
                {
                    return contact;
                }
            }
            return null;
        }

        /// <summary>Gives the wide presses of the frame to the notes that are still waiting.</summary>
        /// <param name="now">The chart time of the frame.</param>
        public void Assign(float now)
        {
            if (_rules.HasWideAreas)
            {
                foreach (var contact in _contacts)
                {
                    Assign(contact);
                }
                for (var i = 0; i < _zones.Length; i++)
                {
                    ref var zone = ref _zones[i];
                    if (zone.HasPending && zone.Head == zone.Pending.Target && now >= zone.HeadSeconds + Math.Abs(zone.Pending.Error))
                    {
                        Accept(i, zone.Pending);
                    }
                }
            }
            _claims = 0;
        }

        /// <summary>
        /// Gives a finger that pressed a touch all others of the same time that it covers or that are beside it, as in
        /// AstroDX. Such a group is meant for a few fingers, and no later note is lost.
        /// </summary>
        void AcceptGroup(in TouchContact contact, float groupSeconds)
        {
            var reach = GetGroupReach(contact);
            for (var i = 0; i < _zones.Length; i++)
            {
                if ((reach & NoteZone.Bit(i)) != 0 && Math.Abs(_zones[i].HeadSeconds - groupSeconds) <= JudgeProfiles.SimultaneousSec)
                {
                    TryAcceptTouch(i, contact);
                }
            }
        }

        /// <summary>Gives a moving finger the touches whose areas it enters or leaves, as in AstroDX.</summary>
        void AcceptPassedTouches(in TouchContact contact)
        {
            var passed = contact.HasBegun ? 0 : contact.WideEntered | contact.WideLeft;
            for (var i = 0; passed != 0 && i < _zones.Length; i++)
            {
                if ((passed & NoteZone.Bit(i)) != 0)
                {
                    TryAcceptTouch(i, contact);
                }
            }
        }

        bool TryAcceptTouch(int index, in TouchContact contact)
        {
            ref var zone = ref _zones[index];
            if (!NoteZone.IsTouch(index) || zone.Head is not { } head || zone.IsHeadDirectOnly)
            {
                return false;
            }
            Accept(index, new Press
            {
                Target = head, Seconds = contact.Seconds, Error = contact.Seconds - zone.HeadSeconds, Contact = contact.Id
            });
            return true;
        }

        /// <summary>Gets the zones of a finger and those beside the touch areas that it presses in the arcade.</summary>
        ulong GetGroupReach(in TouchContact contact)
        {
            var zones = contact.Wide;
            for (var i = 0; i < WideTouchAreas.SensorCount; i++)
            {
                if ((contact.Direct & NoteZone.Bit(NoteZone.FromTouch((SensorArea)i))) != 0)
                {
                    zones |= _neighbors[i];
                }
            }
            return zones;
        }

        /// <summary>Gets the time of a touch that the finger judged in its arcade area in this frame.</summary>
        float? FindDirectTouch(in TouchContact contact)
        {
            for (var i = 0; i < _zones.Length; i++)
            {
                if (NoteZone.IsTouch(i) && (contact.DirectEntered & NoteZone.Bit(i)) != 0 && _zones[i] is { HadHead: true, Head: null })
                {
                    return _zones[i].LastSeconds;
                }
            }
            return null;
        }

        void Assign(in TouchContact contact)
        {
            if (FindDirectTouch(contact) is { } groupSeconds)
            {
                AcceptGroup(contact, groupSeconds);
                return;
            }
            if ((contact.Direct & _claims) != 0)
            {
                return;
            }
            AcceptPassedTouches(contact);
            if (contact.WideEntered == 0)
            {
                return;
            }
            var bestZone = -1;
            var bestError = float.MaxValue;
            var bestDistance = float.MaxValue;
            var judgedError = float.MaxValue;
            for (var i = 0; i < _zones.Length; i++)
            {
                ref var zone = ref _zones[i];
                var bit = NoteZone.Bit(i);
                if ((contact.DirectEntered & bit) != 0 && zone.HadHead)
                {
                    return;
                }
                if (((contact.DirectEntered | contact.WideEntered) & bit) == 0)
                {
                    continue;
                }
                if (!float.IsNaN(zone.LastSeconds))
                {
                    // A press right on a judged note was meant for it, even when a note beside it is a bit closer in time.
                    var margin = (contact.DirectEntered & bit) != 0 ? JudgeProfiles.EarlyPressLimit : 0;
                    judgedError = Math.Min(judgedError, Math.Abs(contact.Seconds - zone.LastSeconds) - margin);
                }
                if (zone.Head is null || zone.IsHeadDirectOnly || (contact.WideEntered & bit) == 0)
                {
                    continue;
                }
                var error = contact.Seconds - zone.HeadSeconds;
                var latest = NoteZone.IsTouch(i) ? JudgeProfiles.TouchWindow[3] : JudgeProfiles.TapWindow[3];
                if (error < -JudgeProfiles.TapWindow[3] || error > latest)
                {
                    continue;
                }
                error = Math.Abs(error);
                var distance = (contact.Position - NoteZone.Center(i, Map)).sqrMagnitude;
                if (error < bestError - JudgeProfiles.SimultaneousSec ||
                    (error <= bestError + JudgeProfiles.SimultaneousSec && distance < bestDistance))
                {
                    bestZone = i;
                    bestError = error;
                    bestDistance = distance;
                }
            }
            if (bestZone < 0 || judgedError <= bestError)
            {
                return;
            }

            ref var best = ref _zones[bestZone];
            var seconds = Adjust(bestZone, contact.Seconds, best.HeadSeconds, !contact.HasBegun);
            var press = new Press
            {
                Target = best.Head!,
                Seconds = seconds,
                Error = seconds - best.HeadSeconds,
                Contact = contact.Id
            };
            // An early press on a touch is always Critical. A finger that slides past a key is less certain than a tap.
            var limit = contact.HasBegun ? JudgeProfiles.EarlyPressLimit : (float)JudgeProfiles.TapWindow[0];
            if (NoteZone.IsTouch(bestZone))
            {
                AcceptGroup(contact, best.HeadSeconds);
            }
            else if (press.Error >= -limit)
            {
                Accept(bestZone, press);
            }
            else
            {
                Wait(ref best, press);
            }
        }

        static void Wait(ref Zone zone, Press press)
        {
            if (!zone.HasPending || zone.Pending.Target != zone.Head || press.Error > zone.Pending.Error)
            {
                zone.HasPending = true;
                zone.Pending = press;
            }
        }

        /// <summary>Uses the early press that a note waits with, because its window ends.</summary>
        /// <returns>Whether there was one.</returns>
        public bool TryUsePending(int zone, ITouchTarget target)
        {
            ref var item = ref _zones[zone];
            if (!item.HasPending || item.Pending.Target != target)
            {
                return false;
            }
            Accept(zone, item.Pending);
            return true;
        }

        void Accept(int index, Press press)
        {
            var seconds = _zones[index].HeadSeconds;
            press.Target.AcceptTouch(press.Seconds);
            // The note reported that it was judged, which cleared the zone.
            ref var zone = ref _zones[index];
            zone.HasPending = false;
            zone.Head = null;
            zone.LastSeconds = seconds;
            zone.WideSeconds = seconds;
            zone.WideContact = press.Contact;
        }
    }
}

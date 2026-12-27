using System;
using System.Collections.Generic;
using MajdataPlay.Alpha;
using MajdataPlay.IO;
using MajdataPlay.Numerics;
using MajdataPlay.Scenes.Game.Buffers;
using MajdataPlay.Scenes.Game.Judging;

#nullable enable
namespace MajdataPlay.Scenes.Game.Notes.Controllers
{
    // The presses that the lenient judge profiles accept in addition to the arcade ones.
    internal partial class NoteManager
    {
        /// <summary>The fingers and waiting notes, or null when only the arcade areas count.</summary>
        TouchPresses? _touchPresses;

        /// <summary>The input time of the click that a note used last.</summary>
        long _usedClickTicks;

        /// <summary>The judgement rules of the song.</summary>
        internal JudgeRules Rules { get; private set; } = JudgeProfiles.Arcade;

        /// <summary>Reads the judge profile. The settings of a running song do not change it.</summary>
        internal void InitRules()
        {
            Rules = MajEnv.UserSettings is { } settings ? JudgeRules.From(settings.Judge) : JudgeProfiles.Arcade;
            _touchPresses = !USERSETTING_IS_AUTOPLAY && (Rules.HasWideAreas || Rules.SlideCircles > 0 || Rules.SlideIntoKeys) ? new TouchPresses(Rules, GetNeighbors()) : null;
        }

        static ulong[] GetNeighbors()
        {
            var neighbors = new ulong[WideTouchAreas.SensorCount];
            for (var i = 0; i < neighbors.Length; i++)
            {
                foreach (var area in NoteLoader.GetTouchNeighbors((SensorArea)i))
                {
                    neighbors[i] |= NoteZone.Bit(NoteZone.FromTouch(area));
                }
            }
            return neighbors;
        }

        void UpdateTouchPresses(bool isNewInput)
        {
            if (_touchPresses is not { } presses)
            {
                return;
            }
            presses.BeginFrame(isNewInput);
            if (!isNewInput)
            {
                return;
            }
            var map = presses.Map;
            for (var i = 0; i < map.Keys.Length; i++)
            {
                map.Keys[i] = AlphaJudgementTransform.GetButtonSources(i);
            }
            for (var i = 0; i < map.Sensors.Length; i++)
            {
                map.Sensors[i] = AlphaJudgementTransform.GetSensorSources(i);
            }
            var now = NoteTimeProvider?.ThisFrameSec ?? 0;
            var contacts = _frameClicks.Contacts;
            for (var i = 0; i < contacts.Count; i++)
            {
                var contact = contacts[i];
                presses.AddContact(new TouchContact
                {
                    Id = contact.Id,
                    Position = contact.Position / JudgeProfiles.Ring,
                    HasBegun = contact.HasBegun,
                    Seconds = TryGetPressTime(contact.Ticks, out var seconds) ? seconds : now,
                    Ticks = contact.Ticks,
                    Direct = ToZones(contact.Areas),
                    DirectEntered = ToZones(contact.ClickedAreas)
                }, contact.IsOnField);
            }

            ulong ToZones(ulong areas) =>
                NoteZone.FromAreas(PointerContact.GetButtons(areas), PointerContact.GetSensors(areas), map);
        }

        /// <summary>Reports the first note of a zone while it is inside its judgment window.</summary>
        /// <param name="isMine">Whether the note is a mine, which only the arcade areas reach.</param>
        internal void ReportWaitingNote(int zone, ITouchTarget note, float judgeSec, bool isMine)
        {
            // Noise areas also keep the arcade areas.
            if (_touchPresses is { } presses)
            {
                presses.AddHead(zone, note, judgeSec, isMine || AlphaNoiseInputGate.IsBlocked(NoteZone.AreaOf(zone)));
            }
        }

        /// <summary>Uses the early press that a note waits with, because its window ends.</summary>
        internal bool TryUseWaitingPress(int zone, ITouchTarget note) => _touchPresses?.TryUsePending(zone, note) == true;

        /// <summary>Reports that a finger may stay on a judged hold without pressing other notes.</summary>
        internal void ClaimHold(int zone) => ClaimSlideArea(NoteZone.AreaOf(zone));

        /// <summary>Reports that a finger may trace an area of a slide without pressing other notes.</summary>
        internal void ClaimSlideArea(SensorArea area)
        {
            if (_touchPresses is not { } presses)
            {
                return;
            }
            var zones = NoteZone.Bit(NoteZone.FromTouch(area));
            if (area <= SensorArea.A8)
            {
                zones |= NoteZone.Bit((int)area);
            }
            presses.Claim(zones);
        }

        /// <summary>Consumes the next press on the key of a tap or hold, first from the ring and then from the touch area.</summary>
        /// <param name="queue">The place of the note.</param>
        /// <param name="button">The ring button of the note.</param>
        /// <param name="sensor">The touch area of the note.</param>
        /// <param name="touchOffsetSec">The input delay of the touch area.</param>
        /// <param name="judgeSec">The time of the note.</param>
        /// <param name="window">The window of the note.</param>
        /// <param name="isMine">Whether the note is a mine.</param>
        /// <param name="pressSec">The chart time of the press.</param>
        internal bool TryUseKeyPress(in TapQueueInfo queue, ButtonZone? button, SensorArea sensor, float touchOffsetSec,
                                     float judgeSec, Range<float> window, bool isMine, out float pressSec)
        {
            var frameSec = NoteTimeProvider?.ThisFrameSec ?? 0;
            while (TryUseButtonClickEvent(button, frameSec, out pressSec, window) ||
                   TryUseSensorClickEvent(sensor, frameSec, out pressSec, touchOffsetSec, window))
            {
                if (_touchPresses is not { } presses)
                {
                    return true;
                }
                var zone = NoteZone.FromKeyIndex(queue.KeyIndex);
                if (presses.IsSpent(zone, pressSec, _usedClickTicks))
                {
                    continue;
                }
                if (!isMine)
                {
                    if (presses.TryDefer(zone, pressSec, _usedClickTicks))
                    {
                        continue;
                    }
                    pressSec = presses.Adjust(zone, pressSec, judgeSec, _usedClickTicks);
                }
                return true;
            }
            return false;
        }

        /// <summary>Checks whether the last click of a touch area belongs to the note before.</summary>
        internal bool IsPressSpent(in TouchQueueInfo queue, float pressSec) =>
            _touchPresses?.IsSpent(NoteZone.FromTouch(queue.SensorPos), pressSec, _usedClickTicks) == true;

        /// <summary>The fingers on the screen, when slides have larger areas.</summary>
        internal IReadOnlyList<SlideFinger> SlideFingers => _touchPresses?.SlideFingers ?? (IReadOnlyList<SlideFinger>)Array.Empty<SlideFinger>();

        /// <summary>Checks whether a finger that traces a slide presses one of its next areas.</summary>
        internal bool IsTraced(SensorArea area, SlideTracers? tracers, bool isStarMoving) =>
            tracers is not null && _touchPresses is { } presses && !AlphaNoiseInputGate.IsBlocked(area) &&
            tracers.Check(presses.SlideFingers, NoteZone.FromTouch(area), isStarMoving);

        /// <summary>Checks whether any finger is on the round area of a slide.</summary>
        internal bool IsSlideAreaPressed(SensorArea area) =>
            _touchPresses is { } presses && !AlphaNoiseInputGate.IsBlocked(area) &&
            SlideTracers.IsPressed(presses.SlideFingers, NoteZone.FromTouch(area));

        /// <summary>Checks whether a finger is on the wide area of a zone.</summary>
        bool IsWidePressed(int zone) =>
            _touchPresses is { } presses && (presses.Pressed & NoteZone.Bit(zone)) != 0 &&
            !AlphaNoiseInputGate.IsBlocked(NoteZone.AreaOf(zone));
    }
}

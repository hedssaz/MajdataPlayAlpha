using System;
using System.Collections.Generic;
using MajdataPlay.IO;
using MajdataPlay.Numerics;

namespace MajdataPlay.Scenes.Game.Notes.Controllers
{
    internal partial class NoteManager
    {
        readonly int[] _alphaDCurrentIndex = new int[8];
        int _alphaDHead;
        bool _alphaDPath;
        internal int AlphaDHead => _alphaDHead;
        internal AlphaInputScope AlphaInput(int head, bool path) => new(this, head, path);
        internal readonly struct AlphaInputScope : IDisposable
        {
            readonly NoteManager _manager;
            readonly int _head;
            readonly bool _path;
            public AlphaInputScope(NoteManager manager, int head, bool path)
            { _manager = manager; _head = manager._alphaDHead; _path = manager._alphaDPath; manager._alphaDHead = head; manager._alphaDPath = path; }
            public void Dispose() { _manager._alphaDHead = _head; _manager._alphaDPath = _path; }
        }
        static int PreviousButton(int index) => (index + 7) % 8;
        SwitchStatus AlphaButtonState(ButtonZone zone, SwitchStatus[] states)
        {
            if(MajdataPlay.Alpha.AlphaNoiseInputGate.IsBlocked(_alphaDHead>0 ? SensorArea.D1+_alphaDHead-1 : (SensorArea)zone)) return SwitchStatus.Off;
            if (_alphaDHead == 0) return states[(int)zone];
            var index = _alphaDHead - 1;
            return ReadUnblockedButton(index, states) | ReadUnblockedButton(PreviousButton(index), states);
        }
        static SwitchStatus ReadUnblockedButton(int index, SwitchStatus[] states) =>
            MajdataPlay.Alpha.AlphaNoiseInputGate.IsBlocked((SensorArea)index) ? SwitchStatus.Off : states[index];
        SwitchStatus AlphaSensorState(SensorArea area, SwitchStatus[] sensors, SwitchStatus[] buttons)
        {
            if(MajdataPlay.Alpha.AlphaNoiseInputGate.IsBlocked(area)) return SwitchStatus.Off;
            var state = sensors[(int)area];
            if (!_alphaDPath || area < SensorArea.D1 || area > SensorArea.D8) return state;
            var index = area - SensorArea.D1;
            return state | ReadUnblockedButton(index, buttons) | ReadUnblockedButton(PreviousButton(index), buttons);
        }
        /// <summary>Checks whether a noise zone covered an area at the moment of a press.</summary>
        /// <param name="ticks">The timestamp of the press, or zero to use the time of the frame.</param>
        bool IsBlockedAtPress(SensorArea area, long ticks)
        {
            if (!MajdataPlay.Alpha.AlphaSimaiParser.Current.HasNoise) return false;
            return TryGetPressTime(ticks, out var pressSec)
                ? MajdataPlay.Alpha.AlphaNoiseInputGate.IsBlocked(area, pressSec)
                : MajdataPlay.Alpha.AlphaNoiseInputGate.IsBlocked(area);
        }
        bool HasUnblockedClick(IReadOnlyList<long> clicks, SensorArea area)
        {
            for (var i = 0; i < clicks.Count; i++)
                if (!IsBlockedAtPress(area, clicks[i])) return true;
            return false;
        }
        /// <summary>Consumes the next click that no noise zone covered. Covered ones are dropped.</summary>
        bool TryConsumeUnblockedClick(IReadOnlyList<long> clicks, ref int cursor, SensorArea area, out long ticks)
        {
            while (TryConsumeClick(clicks, ref cursor, out ticks))
                if (!IsBlockedAtPress(area, ticks)) return true;
            return false;
        }
        bool TryConsumeDHeadClick(out long ticks) => TryConsumeDHeadClick(0, null, out ticks, out _);

        bool TryUseDHeadClick(float fallbackSec, Range<float>? judgeWindow, out float musicSec) =>
            TryConsumeDHeadClick(fallbackSec, judgeWindow, out _, out musicSec);

        // Two buttons belong to a D head, and each also belongs to its own notes. So a click is only consumed when this
        // note can use it.
        bool TryConsumeDHeadClick(float fallbackSec, Range<float>? judgeWindow, out long ticks, out float musicSec)
        {
            var head = _alphaDHead - 1;
            return TryConsumeDHeadClick(head, fallbackSec, judgeWindow, out ticks, out musicSec) ||
                   TryConsumeDHeadClick(PreviousButton(head), fallbackSec, judgeWindow, out ticks, out musicSec);
        }
        bool TryConsumeDHeadClick(int button, float fallbackSec, Range<float>? judgeWindow, out long ticks, out float musicSec)
        {
            var clicks = GetButtonClicks(button);
            for (var i = _buttonClickCursors[button]; i < clicks.Count; i++)
            {
                ticks = clicks[i];
                if (IsBlockedAtPress(SensorArea.D1 + _alphaDHead - 1, ticks) || IsBlockedAtPress((SensorArea)button, ticks) ||
                    !TryGetClickJudgeTime(ticks, fallbackSec, 0f, judgeWindow, out musicSec)) continue;
                _buttonClickCursors[button] = i + 1;
                return true;
            }
            ticks = 0;
            musicSec = fallbackSec;
            return false;
        }
        ButtonZone AlphaSimulationButton(bool press = false)
        {
            var index = _alphaDHead - 1;
            if (press)
            {
                if (_btnStatusInThisFrame[index] == SwitchStatus.On || _btnStatusInNextFrame[index] == SwitchStatus.On) return (ButtonZone)index;
                var previous = PreviousButton(index);
                if (_btnStatusInThisFrame[previous] == SwitchStatus.On || _btnStatusInNextFrame[previous] == SwitchStatus.On) return (ButtonZone)previous;
                return (ButtonZone)index;
            }
            if (_btnStatusInThisFrame[index] == SwitchStatus.On || _btnStatusInNextFrame[index] == SwitchStatus.On) index = PreviousButton(index);
            return (ButtonZone)index;
        }
    }
}

using MajdataPlay.IO;
using MajdataPlay.Settings;
using UnityEngine;

#nullable enable
namespace MajdataPlay.Scenes.Game
{
    /// <summary>Recognizes gameplay shortcuts from the scene's input dispatch.</summary>
    [DisallowMultipleComponent]
    internal sealed class FnController : MajBehaviour
    {
        /// <summary>Seconds to ignore input while entering the scene.</summary>
        private const float StartupSeconds = 1f;

        /// <summary>Continuous hold required for a four-key shortcut.</summary>
        private const float ChordSeconds = 0.5f;

        /// <summary>Longer hold required when notes use some of the four keys, so that playing them does not trigger a shortcut.</summary>
        private const float SharedChordSeconds = 1f;

        /// <summary>Whether this platform accepts a complete touch chord as an alternative to buttons.</summary>
#if UNITY_ANDROID || UNITY_IOS
        private const bool UseTouchChords = true;
#else
        private const bool UseTouchChords = false;
#endif

        /// <summary>Fingers required for a chord on a touchscreen, since one finger can touch the next key too.</summary>
        private const int ChordFingers = 4;

        /// <summary>Whether chords come from a touchscreen.</summary>
        private bool _useTouchChords;

        /// <summary>Whether a chord also counts while notes use some, but not all, of its keys.</summary>
        private bool _shareWithNotes;

        /// <summary>Physical sub-screen button, independent of the ring rotation.</summary>
        private static readonly ulong s_subScreen = UiInputSource.From(ButtonZone.P1).Bit;

        /// <summary>Rotated track skip binding, empty when disabled.</summary>
        private Chord _trackSkip;

        /// <summary>Rotated fast retry binding, empty when disabled.</summary>
        private Chord _fastRetry;

        /// <summary>Rotated fast practice binding, empty when disabled.</summary>
        private Chord _fastPractice;

        /// <summary>The configured P1 action and delay.</summary>
        private GameplaySubScreenClickBehaviorOption _subScreenBehavior;

        /// <summary>Contacts that must all be released after entering or regaining focus.</summary>
        private ulong _armingSources;

        /// <summary>Whether the first neutral frame has been observed.</summary>
        private bool _armed;

        /// <summary>The physical chord contributing to the current hold.</summary>
        private ulong _activeSources;

        /// <summary>Time spent holding the current chord without interruption.</summary>
        private UiHoldState _hold;

        /// <summary>Elapsed time since the controller was initialized.</summary>
        private UiHoldState _startup;

        /// <summary>Prevents duplicate dispatch from advancing a hold twice.</summary>
        private UiFrameGate _gate;

        /// <summary>The input generation in which the controller was armed.</summary>
        private uint _generation;

        /// <summary>The gameplay action selected by the current shortcut input.</summary>
        internal enum FnAction
        {
            /// <summary>No shortcut has reached its hold threshold.</summary>
            None,

            /// <summary>Skips the track using the standard practice return delay.</summary>
            TrackSkip,

            /// <summary>Skips the track using the shorter practice return transition.</summary>
            QuickTrackSkip,

            /// <summary>Restarts the current track.</summary>
            FastRetry,

            /// <summary>Opens practice selection around the current playback time.</summary>
            FastPractice,
        }

        /// <summary>Loads the shortcut settings and maps the ring to the configured screen rotation.</summary>
        /// <param name="useTouchChords">Whether all four contacts may come from the touch panel.</param>
        /// <param name="shareWithNotes">Whether chords may include keys that hold notes are using.</param>
        internal void Init(bool useTouchChords = UseTouchChords, bool shareWithNotes = UseTouchChords)
        {
            _useTouchChords = useTouchChords;
            _shareWithNotes = shareWithNotes;
            var settings = MajEnv.UserSettings.Game;
            var offset = (int)MajEnv.SystemSettings.Rendering.GameplayScreenRotationAngle * 2;
            var skip = new Chord(offset, useTouchChords, SensorArea.A2, SensorArea.A3, SensorArea.A6, SensorArea.A7);
            var retry = new Chord(offset, useTouchChords, SensorArea.A3, SensorArea.A4, SensorArea.A5, SensorArea.A6);
            var practice = new Chord(offset, useTouchChords, SensorArea.A7, SensorArea.A8, SensorArea.A1, SensorArea.A2);
            _armingSources = s_subScreen | skip.Sources | retry.Sources | practice.Sources;
            _trackSkip = settings.TrackSkip ? skip : default;
            _fastRetry = settings.FastRetry ? retry : default;
            _fastPractice = settings.FastPractice ? practice : default;
            _subScreenBehavior = settings.GameplaySubScreenClickBehavior;
            _startup.Cancel();
            CancelInput();
        }

        private void OnDisable()
        {
            CancelInput();
        }

        /// <summary>Discards progress and requires neutral controls before accepting another shortcut.</summary>
        internal void CancelInput()
        {
            _armed = false;
            _activeSources = 0;
            _hold.Cancel();
        }

        /// <summary>Claims the highest priority available shortcut and advances only its continuous hold.</summary>
        /// <param name="context">The scene's dispatch after higher priority input claims.</param>
        /// <param name="deltaTime">The scaled gameplay frame duration in seconds.</param>
        /// <param name="fingers">The number of touches on the screen.</param>
        /// <returns>The action that reached its threshold, or none when waiting for input.</returns>
        internal FnAction UpdateInputState(ref UiInputContext context, float deltaTime, int fingers = 0)
        {
            if (!_gate.TryEnter(context.Frame))
            {
                return FnAction.None;
            }
            if (_generation != context.Frame.Generation)
            {
                _generation = context.Frame.Generation;
                CancelInput();
            }
            if (!_startup.IsAtLeast(StartupSeconds))
            {
                _startup.Advance(true, deltaTime);
                return FnAction.None;
            }
            if (!_armed)
            {
                _armed = (context.Frame.HeldSources & _armingSources) == 0;
                return FnAction.None;
            }

            var threshold = ChordSeconds;
            FnAction action;
            ulong sources;
            var shared = false;
            var mayShare = _shareWithNotes && fingers >= ChordFingers;
            // Without any finger the keys belong to an external device.
            var hasTooFewFingers = _useTouchChords && fingers is > 0 and < ChordFingers;
            if (context.TryConsumeChord(s_subScreen))
            {
                sources = s_subScreen;
                threshold = _subScreenBehavior is GameplaySubScreenClickBehaviorOption.TrackSkip_1_Sec_Delay
                    or GameplaySubScreenClickBehaviorOption.FastRetry_1_Sec_Delay ? 1f : 0f;
                action = _subScreenBehavior switch
                {
                    GameplaySubScreenClickBehaviorOption.TrackSkip or
                        GameplaySubScreenClickBehaviorOption.TrackSkip_1_Sec_Delay => FnAction.QuickTrackSkip,
                    GameplaySubScreenClickBehaviorOption.FastRetry or
                        GameplaySubScreenClickBehaviorOption.FastRetry_1_Sec_Delay => FnAction.FastRetry,
                    _ => FnAction.None
                };
            }
            else if (hasTooFewFingers)
            {
                action = FnAction.None;
                sources = 0;
            }
            else if (_trackSkip.TryConsume(ref context, mayShare, out sources, out shared))
            {
                action = FnAction.TrackSkip;
            }
            else if (_fastRetry.TryConsume(ref context, mayShare, out sources, out shared))
            {
                action = FnAction.FastRetry;
            }
            else if (_fastPractice.TryConsume(ref context, mayShare, out sources, out shared))
            {
                action = FnAction.FastPractice;
            }
            else
            {
                action = FnAction.None;
            }

            if (shared)
            {
                threshold = SharedChordSeconds;
            }

            if (_activeSources != sources)
            {
                _hold.Cancel();
                _activeSources = sources;
            }
            _hold.Advance(action != FnAction.None, deltaTime);
            if (!_hold.IsAtLeast(threshold))
            {
                return FnAction.None;
            }
            CancelInput();
            return action;
        }

        /// <summary>Two independent physical alternatives for a single rotated shortcut.</summary>
        private readonly struct Chord
        {
            /// <summary>Buttons that must all be held together.</summary>
            private readonly ulong _buttons;

            /// <summary>Touch contacts that must all be held together on supported platforms.</summary>
            private readonly ulong _sensors;

            /// <summary>Gets all possible contacts for the initial release check.</summary>
            internal ulong Sources => _buttons | _sensors;

            /// <summary>Builds the physical masks once at scene initialization.</summary>
            /// <param name="offset">Clockwise rotation in ring positions.</param>
            /// <param name="useTouch">Whether to include an independent touch alternative.</param>
            /// <param name="areas">Logical outer ring positions of the shortcut.</param>
            internal Chord(int offset, bool useTouch, params SensorArea[] areas)
            {
                _buttons = 0;
                _sensors = 0;
                foreach (var area in areas)
                {
                    var rotated = area.Diff(offset);
                    _buttons |= UiInputSource.From(rotated.ToButtonZone()).Bit;
                    if (useTouch)
                    {
                        _sensors |= UiInputSource.From(rotated).Bit;
                    }
                }
            }

            /// <summary>Tries buttons before touch without combining contacts from different devices.</summary>
            /// <param name="context">The live input dispatch.</param>
            /// <param name="shareWithNotes">Whether some of the contacts may already be reserved.</param>
            /// <param name="sources">The held physical chord, or zero when unavailable.</param>
            /// <param name="shared">Whether some of its contacts are reserved.</param>
            /// <returns>True when one complete alternative was available.</returns>
            internal bool TryConsume(ref UiInputContext context, bool shareWithNotes, out ulong sources, out bool shared)
            {
                sources = context.TryConsumeChord(_buttons) ? _buttons : context.TryConsumeChord(_sensors) ? _sensors : 0;
                shared = sources == 0 && shareWithNotes;
                if (shared)
                {
                    sources = IsPartlyReserved(in context, _buttons) ? _buttons : IsPartlyReserved(in context, _sensors) ? _sensors : 0;
                    shared = sources != 0;
                }
                return sources != 0;
            }

            /// <summary>Checks for a fully held chord with at least one contact that nothing else uses.</summary>
            private static bool IsPartlyReserved(in UiInputContext context, ulong chord)
            {
                return (context.Frame.HeldSources & chord) == chord && (chord & ~context.Consumed) != 0;
            }
        }
    }
}

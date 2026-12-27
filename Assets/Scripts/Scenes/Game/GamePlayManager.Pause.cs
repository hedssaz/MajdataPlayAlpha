using MajdataPlay.IO;
using MajdataPlay.Settings;
using System;
using UnityEngine;
#nullable enable
namespace MajdataPlay.Scenes.Game
{
    // Pausing and continuing a play.
    //
    // While paused nothing of the play is updated and its clock stands still. To continue, the clock is set back a
    // little, a countdown runs and then the song plays again up to the moment of the pause (GamePause.IsReplaying).
    // Notes only move during that time; what was judged stays judged, and judging continues with the frame after the
    // pause. So a hold or slide in progress has the same state as if there had been no pause.
    public partial class GamePlayManager
    {
        /// <summary>How far the song is set back when the play continues.</summary>
        internal const float PAUSE_REWIND_SEC = 1.5f;
        /// <summary>How long each number of the countdown is shown.</summary>
        internal const float PAUSE_COUNT_SEC = 0.7f;
        const int PAUSE_COUNTS = 3;

        /// <summary>Gets whether the play stands still: in the pause menu, in the countdown or when it is given up from there.</summary>
        public bool IsPaused { get; private set; }

        /// <summary>Gets what made this play easier than on the arcade cabinet.</summary>
        public PlayAssists Assists => _judgeAssist | (_wasPaused ? PlayAssists.Paused : PlayAssists.None);

        PauseUI? _pauseUI;
        bool _wasPaused;
        /// <summary>The judge profile of the song.</summary>
        PlayAssists _judgeAssist;
        /// <summary>Whether the play was given up in the pause menu.</summary>
        bool _isLeavingPause;
        /// <summary>The state to return to.</summary>
        GamePlayStatus _stateBeforePause;
        /// <summary>The time of the song when it was paused.</summary>
        float _pausedAtSec;
        /// <summary>The time of the song that is shown while paused.</summary>
        float _pausedTimeSec;
        /// <summary>The remaining time of the countdown; null in the menu.</summary>
        float? _countdownSec;

        /// <summary>The time of the song and the position in the video when the video started; null before.</summary>
        (float SongSec, float PositionSec)? _videoStart;
        /// <summary>Whether the video has to continue when the replay reaches its start.</summary>
        bool _isVideoWaiting;
        /// <summary>Whether the music was started again after a pause.</summary>
        bool _isMusicRestarted;

        bool IsMusicStarted => _hasPreRollMusic || _musicPlaybackStartedAt.HasValue;

        void InitPause()
        {
            GamePause.IsReplaying = false;
            GameManager.OnAppFocus += OnAppFocus;
            GameManager.OnAppPause += OnAppPause;
            _pauseUI = gameObject.AddComponent<PauseUI>();
            _pauseUI.Init(this, _userSettings.Game);
        }

        void EndPause()
        {
            GameManager.OnAppFocus -= OnAppFocus;
            GameManager.OnAppPause -= OnAppPause;
            GamePause.IsReplaying = false;
            InputManager.GameplayExcludedArea = default;
            Time.timeScale = 1;
        }

        void OnAppFocus(object? sender, bool hasFocus)
        {
            if (!hasFocus)
            {
                PauseWithoutPlayer();
            }
        }

        void OnAppPause(object? sender, bool isPaused)
        {
            if (isPaused)
            {
                PauseWithoutPlayer();
            }
        }

        /// <summary>Pauses because the app is no longer in front.</summary>
        void PauseWithoutPlayer()
        {
            // The system stops a phone or tablet app, so the play would be lost there in any case.
#if !(UNITY_ANDROID || UNITY_IOS)
            if (!_userSettings.Game.PauseButton)
            {
                return;
            }
#endif
            Pause();
        }

        /// <summary>Opens the pause menu. Does nothing before the play started or after it ended.</summary>
        internal void Pause()
        {
            if (_isLeavingPause)
            {
                return;
            }
            if (IsPaused)
            {
                // The countdown is cancelled.
                _countdownSec = null;
                _pauseUI?.ShowMenu();
                return;
            }
            if (!IsStart || State is not (GamePlayStatus.Running or GamePlayStatus.WaitForEnd))
            {
                return;
            }

            if (GamePause.IsReplaying)
            {
                // Judging did not continue yet, so the moment to return to stays the same.
                GamePause.IsReplaying = false;
            }
            else
            {
                _pausedAtSec = _thisFrameSec;
                _wasPaused = true;
            }
            _pausedTimeSec = _thisFrameSec;
            _countdownSec = null;
            _stateBeforePause = State;
            // The media controllers stop for this state.
            State = GamePlayStatus.Blocking;
            IsPaused = true;
            Time.timeScale = 0;
            if (IsMusicStarted)
            {
                _audioSample!.Pause();
                _noteAudioManager.PauseAnswerTrack();
            }
            _bgManager.PauseVideo();
            _noteAudioManager.StopLongSounds();
            Cursor.visible = true;
            _pauseUI?.ShowMenu();
        }

        /// <summary>Sets the song back and starts the countdown.</summary>
        internal void Resume()
        {
            if (!IsPaused || _isLeavingPause || _countdownSec is not null)
            {
                return;
            }
            _countdownSec = PAUSE_COUNTS * PAUSE_COUNT_SEC;
            _pausedTimeSec = _pausedAtSec - PAUSE_REWIND_SEC;
            if (IsMusicStarted)
            {
                _pausedTimeSec = MathF.Max(_pausedTimeSec, _hasPreRollMusic ? -_preRollSeconds : _audioTrackStartAt);
            }
            _thisFrameSec = _pausedTimeSec;
            if (GetVideoPosition(_pausedTimeSec) is float position)
            {
                _bgManager.SeekPausedVideo(MathF.Max(position, 0));
            }
            // The notes show the moment from which the song continues.
            GamePause.IsReplaying = true;
            _noteManager.OnUpdate();
            _noteManager.OnLateUpdate();
            GamePause.IsReplaying = false;
        }

        /// <summary>Closes the menu because the play is given up. The play stands still while the screen fades.</summary>
        void LeavePause()
        {
            _isLeavingPause = true;
            _countdownSec = null;
            Time.timeScale = 1;
            _pauseUI?.Hide();
        }

        /// <summary>Starts the song again from the pause menu.</summary>
        internal void RetryFromPause()
        {
            LeavePause();
            FastRetry().Forget();
        }

        /// <summary>Returns to the song list from the pause menu.</summary>
        internal void ExitFromPause()
        {
            LeavePause();
            SkipTrack(quickReturn: true).Forget();
        }

        /// <summary>Keeps the clock at its place while paused, and counts down.</summary>
        /// <returns>Whether the play is paused.</returns>
        bool UpdatePausedTime()
        {
            if (!IsPaused)
            {
                return false;
            }
            var timerSec = _timer.ElapsedSecondsAsFloat;
            _thisFrameSec = _pausedTimeSec;
            _audioStartTime = timerSec - _pausedTimeSec;
            if (_countdownSec is not float countdown)
            {
                return true;
            }
            countdown -= MajTimeline.UnscaledDeltaTime;
            if (countdown > 0)
            {
                _countdownSec = countdown;
                _pauseUI?.ShowCountdown(Mathf.CeilToInt(countdown / PAUSE_COUNT_SEC));
                return true;
            }
            Continue();
            return true;
        }

        void Continue()
        {
            IsPaused = false;
            _countdownSec = null;
            Time.timeScale = 1;
            State = _stateBeforePause;
            GamePause.IsReplaying = true;
            RestartMusic(_pausedTimeSec);
            _isVideoWaiting = _videoStart is not null;
#if !UNITY_EDITOR && UNITY_STANDALONE
            Cursor.visible = !_systemSettings.Common.HideCursorInGame;
#endif
            _pauseUI?.ShowReplay();
        }

        /// <summary>Plays the music from a time and lets the clock lock to it again, as at the start of the song.</summary>
        void RestartMusic(float songSec)
        {
            _gameClock.Clear();
            _musicTimeMap.Clear();
            if (!IsMusicStarted)
            {
                return;
            }
            _isMusicRestarted = true;
            _musicPlaybackStartSec = songSec;
            _musicPlaybackStartedAt = _timer.ElapsedSeconds;
            var musicSec = (double)songSec * PlaybackSpeed;
            // A stream that has ended would start from its beginning.
            if (musicSec >= _audioSample!.Length.TotalSeconds)
            {
                return;
            }
            _audioSample.CurrentSec = musicSec;
            _noteAudioManager.SeekAnswerTrack(musicSec, PlaybackSpeed);
            _audioSample.Play();
            _noteAudioManager.PlayAnswerTrack();
        }

        /// <summary>Ends the replay when the song reached the moment of the pause.</summary>
        void UpdateReplay()
        {
            if (!GamePause.IsReplaying)
            {
                return;
            }
            // The clock stands still until the music is heard, and the video has to wait as well.
            if (_isVideoWaiting && _thisFrameSec > _pausedTimeSec && GetVideoPosition(_thisFrameSec) >= 0)
            {
                _isVideoWaiting = false;
                _bgManager.ResumeVideo();
            }
            if (_thisFrameSec < _pausedAtSec)
            {
                return;
            }
            GamePause.IsReplaying = false;
            _pauseUI?.ShowButton();
        }

        void RememberVideoStart(float position)
        {
            _videoStart = (_thisFrameSec, position);
        }

        /// <summary>Gets where the background video has to be.</summary>
        /// <returns>The position in the video, or null when it did not start.</returns>
        float? GetVideoPosition(float songSec)
        {
            return _videoStart is { } start ? start.PositionSec + ((songSec - start.SongSec) * PlaybackSpeed) : null;
        }
    }
}

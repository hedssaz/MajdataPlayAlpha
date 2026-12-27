using System;
using MajdataPlay.Scenes.Game.Judging;
using MajdataPlay.Scenes.Game.Notes.Slide;
using MajdataPlay.Settings;
using UnityEngine;

#nullable enable
namespace MajdataPlay.Scenes.Game.Notes.Behaviours
{
    // A slide that was under way when the game was paused.
    //
    // The fingers left the screen for the menu. While the song plays again up to the pause, the player follows the star,
    // but the slide still waits for the area where it was paused. So when judging continues, a slide that the player has
    // started or follows again is at least where the star is, until the finger is back on it. The last area always waits
    // for the finger.
    internal abstract partial class SlideBase
    {
        /// <summary>How the player follows a slide during a replay. The parts of a connected slide share it.</summary>
        sealed class FollowState
        {
            /// <summary>The song time of the last frame.</summary>
            public float Seconds = float.NegativeInfinity;
            /// <summary>The song time when a finger was last on the path.</summary>
            public float PressedSeconds = float.NaN;
            /// <summary>The areas that were pressed one after the other.</summary>
            public int PressedAreas;
            /// <summary>Whether the player had pressed the slide before the pause, at least its head.</summary>
            public bool WasStarted;

            // One area can be pressed by accident, for another note. A finger that is there when judging continues is meant.
            public bool IsFollowed => WasStarted || PressedAreas >= 2 || PressedSeconds == Seconds;
        }

        /// <summary>How many areas the player may be further than the star after a pause.</summary>
        const int REPLAY_AREAS_AHEAD = 2;

        SlideReplay? _replay;
        /// <summary>Whether the player traced the slide before judging continued.</summary>
        bool? _isFollowed;
        FollowState? _followState;
        (GameObject? Star, Transform? Transform, SpriteRenderer? Renderer)[]? _arrivedStars;

        FollowState Follow => Parent is SlideBase parent ? parent.Follow : _followState ??= new FollowState();

        bool IsReplayable => IsInited && !IsEnded && !IsJudged && !IsMine && !IsFake && AutoplayMode == AutoplayModeOption.Disable;

        bool HasLastArea => ConnectInfo.IsGroupPartEnd || !ConnectInfo.IsConnSlide;

        /// <summary>Reads the fingers in a frame of the replay. The progress of the slide itself does not change.</summary>
        protected void FollowReplay()
        {
            if (!IsReplayable || !NoteManager.HasReplayInput)
            {
                return;
            }
            var now = ThisFrameSec;
            var follow = Follow;
            if (now < follow.Seconds)
            {
                // Paused again during the replay.
                follow.WasStarted |= follow.IsFollowed;
                follow.PressedAreas = 0;
                follow.PressedSeconds = float.NaN;
            }
            follow.Seconds = now;
            if (now < _replay?.Seconds)
            {
                StopReplay();
            }
            if (_replay is null)
            {
                var paths = new Memory<SlideArea>[JudgeQueues.Length];
                for (var i = 0; i < paths.Length; i++)
                {
                    paths[i] = GetInitialJudgeQueue(i);
                    follow.WasStarted |= JudgeQueues[i].Length < paths[i].Length || (!paths[i].IsEmpty && paths[i].Span[0].On);
                }
                _replay = new SlideReplay(paths, HasLastArea);
            }
            var pressedAreas = _replay.PressedAreas;
            if (FollowStar(_replay))
            {
                follow.PressedSeconds = now;
            }
            follow.PressedAreas += _replay.PressedAreas - pressedAreas;
        }

        /// <summary>Moves a replay to the star, or further to the fingers.</summary>
        /// <returns>Whether a finger is on the path there.</returns>
        bool FollowStar(SlideReplay replay)
        {
            var now = ThisFrameSec;
            replay.Seconds = now;
            var progress = GetStarProgress(now);
            for (var i = 0; i < JudgeQueues.Length; i++)
            {
                replay.Skip(i, CountPassedAreas(i, progress));
            }
            var canBePressed = Parent is SlideBase parent
                ? now >= StartTiming || parent.IsFinished || (parent._replay?.Remaining ?? parent.QueueRemaining) <= 1
                : now >= Timing - 0.05f;
            if (!canBePressed)
            {
                return false;
            }
            var input = new SlideInput(this);
            return replay.Follow(Math.Max(Rules.SlideAreasAhead, REPLAY_AREAS_AHEAD), ref input);
        }

        /// <summary>
        /// Continues the slide where the star or the player is. This starts in the first frame that is judged again and ends
        /// when a finger is on the path, or a moment later.
        /// </summary>
        protected void EndReplay()
        {
            if (_replay is not { } replay)
            {
                return;
            }
            if (!IsReplayable)
            {
                StopReplay();
                return;
            }
            _isFollowed ??= Follow.IsFollowed;
            UseBetterTime();
            var isPressed = FollowStar(replay);
            var hasSkipped = false;
            for (var i = 0; i < JudgeQueues.Length && _isFollowed.Value; i++)
            {
                ref var queue = ref JudgeQueues[i];
                var remaining = replay.GetRemaining(i);
                if (remaining < queue.Length)
                {
                    queue = queue.Slice(queue.Length - remaining);
                    hasSkipped = true;
                }
                if (queue.IsEmpty || !isPressed)
                {
                    continue;
                }
                foreach (var area in queue.Span[0].IncludedAreas)
                {
                    Tracers.Add(NoteManager.SlideFingers, NoteZone.FromTouch(area));
                }
            }
            if (isPressed || ThisFrameSec >= GamePause.HoldGraceEndSec)
            {
                StopReplay();
            }
            if (!hasSkipped)
            {
                return;
            }
            _arcadeProgress?.SkipTo(JudgeQueues);
            HidePassedBars();
            if (Parent is { IsFinished: false })
            {
                Parent.ForceFinish();
            }
        }

        void StopReplay()
        {
            _replay?.Dispose();
            _replay = null;
            _isFollowed = null;
        }

        /// <summary>Moves the time of a slide that was done early and waited for a better one.</summary>
        void UseBetterTime()
        {
            if (_reachedSeconds is not { } reached)
            {
                return;
            }
            var best = JudgeTimingWithOffset + USERSETTING_TOUCHPANEL_OFFSET_SEC;
            if (Mathf.Abs(ThisFrameSec - best) < Mathf.Abs(reached - best))
            {
                _reachedSeconds = ThisFrameSec;
            }
        }

        /// <summary>Gets how much of the path the star has passed.</summary>
        float GetStarProgress(float seconds)
        {
            if (seconds <= StartTiming)
            {
                return 0;
            }
            var hasArrived = seconds >= ArriveTiming;
            return hasArrived && !NoteTimeline.HasSlideSV
                ? 1
                : Mathf.Clamp01(NoteTimeline.SlideProgress(hasArrived ? (double)StartTiming + Length : seconds, StartTiming, Length));
        }

        /// <summary>Counts the areas of a path that the star has passed.</summary>
        /// <param name="index">The index of the queue.</param>
        /// <param name="progress">How much of the path the star has passed.</param>
        private protected virtual int CountPassedAreas(int index, float progress)
        {
            var areas = GetInitialJudgeQueue(index).Span;
            if (progress >= 1)
            {
                return areas.Length;
            }
            // The star goes from the head over all arrows to the end.
            var arrows = (int)(progress * (SlideBars.Count + 1));
            var passed = 0;
            while (passed < areas.Length - 1 && areas[passed].ArrowProgressWhenFinished <= arrows)
            {
                passed++;
            }
            return passed;
        }

        /// <summary>Hides the arrows of the areas that are done.</summary>
        private protected virtual void HidePassedBars()
        {
            var areas = GetInitialJudgeQueue(0).Span;
            var passed = areas.Length - JudgeQueues[0].Length;
            if (passed == areas.Length)
            {
                HideAllBar();
            }
            else if (passed > 0)
            {
                HideBar(areas[passed - 1].ArrowProgressWhenFinished);
            }
        }

        /// <summary>Brings the star of a part back that it had left before the pause.</summary>
        protected void RestoreStars()
        {
            if (_arrivedStars is null)
            {
                return;
            }
            for (var i = 0; i < _arrivedStars.Length; i++)
            {
                (Stars.Span[i], StarTransforms.Span[i], StarRenderers.Span[i]) = _arrivedStars[i];
            }
            _arrivedStars = null;
        }
    }
}

using MajdataPlay.Diagnostics;
using System;
using UnityEngine;

#nullable enable
namespace MajdataPlay.Scenes.Game
{
    /// <summary>Logs the steps of loading a play and finds one that stands still.</summary>
    internal sealed class LoadingWatch
    {
        /// <summary>How long a step may stand still.</summary>
        public const float LIMIT_SEC = 15;
        /// <summary>How long a step may take that depends on other work, for example on the recorder.</summary>
        public const float LONG_LIMIT_SEC = 60;
        /// <summary>The longest frame that counts. A stall of the whole game says nothing about the step.</summary>
        const float FRAME_LIMIT_SEC = 0.1f;

        float _limitSec;
        float _waitedSec;
        float _startedAt;
        float _progress;

        /// <summary>Gets the step that runs, or null.</summary>
        public string? Step { get; private set; }

        /// <summary>Starts a step and logs the time of the one before.</summary>
        /// <param name="step">The name in the log, or null when loading is done.</param>
        /// <param name="limitSec">How long the step may stand still.</param>
        public void Begin(string? step, float limitSec = LIMIT_SEC)
        {
            var now = Time.realtimeSinceStartup;
            if (Step is not null)
            {
                MajDebug.LogInfo("Loading", $"{Step}: {now - _startedAt:F2} s");
            }
            Step = step;
            _limitSec = limitSec;
            _waitedSec = 0;
            _startedAt = now;
            _progress = 0;
        }

        /// <summary>Reports how far the step is. A change means that it does not stand still.</summary>
        public void Report(float progress)
        {
            if (progress != _progress)
            {
                _progress = progress;
                _waitedSec = 0;
            }
        }

        /// <summary>Checks a frame while the app is in front.</summary>
        /// <param name="deltaSec">The real time since the last frame in seconds.</param>
        /// <returns>Whether the step stands still for too long.</returns>
        public bool IsStuck(float deltaSec)
        {
            if (Step is null)
            {
                return false;
            }
            _waitedSec += Math.Min(deltaSec, FRAME_LIMIT_SEC);
            return _waitedSec >= _limitSec;
        }
    }
}

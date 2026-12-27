using System;
using System.Globalization;
using System.Text;

#nullable enable
namespace MajdataPlay.Diagnostics
{
    /// <summary>Collects how long the frames of a play took, without allocating, for one line in the log.</summary>
    internal sealed class PlayFrameSummary
    {
        const double SLOW_FRAME_MS = 25;
        const double BIN_MS = 0.1;

        /// <summary>The number of frames per <see cref="BIN_MS"/>; the last one also has all longer frames.</summary>
        readonly int[] _bins = new int[2000];
        /// <summary>The longest frames, longest first, with the time of the song.</summary>
        readonly (double Ms, double SongSec)[] _longest = new (double, double)[3];
        /// <summary>The number of slow frames in each part of the song; the first one also has the frames before the song.</summary>
        readonly int[] _slowFramesPerPart = new int[120];
        const double PART_SEC = 10;
        double _sumMs;
        double _cpuSumMs, _gpuSumMs, _cpuMaxMs, _gpuMaxMs;
        int _timings, _slowGpuFrames;
        /// <summary>The time in which 60 frames per second are possible.</summary>
        const double GPU_LIMIT_MS = 1000 / 60d;
        int _slowFrames;
        long _memoryAtStart;

        /// <summary>Gets the number of frames.</summary>
        public int Count { get; private set; }

        /// <summary>Adds a frame.</summary>
        /// <param name="ms">How long it took in milliseconds.</param>
        /// <param name="songSec">The time of the song in seconds.</param>
        public void Add(double ms, double songSec)
        {
            if (Count++ == 0)
            {
                _memoryAtStart = GC.GetTotalMemory(false);
            }
            _sumMs += ms;
            _bins[Math.Clamp((int)(ms / BIN_MS), 0, _bins.Length - 1)]++;
            if (ms > SLOW_FRAME_MS)
            {
                _slowFrames++;
                _slowFramesPerPart[Math.Clamp((int)(songSec / PART_SEC), 0, _slowFramesPerPart.Length - 1)]++;
            }
            for (var i = 0; i < _longest.Length; i++)
            {
                if (ms > _longest[i].Ms)
                {
                    Array.Copy(_longest, i, _longest, i + 1, _longest.Length - i - 1);
                    _longest[i] = (ms, songSec);
                    break;
                }
            }
        }

        /// <summary>Adds the work of a frame, as far as the engine measures it.</summary>
        /// <param name="cpuMs">The time of the main thread in milliseconds.</param>
        /// <param name="gpuMs">The time of the graphics processor in milliseconds, or 0 when unknown.</param>
        public void AddTiming(double cpuMs, double gpuMs)
        {
            _timings++;
            _cpuSumMs += cpuMs;
            _cpuMaxMs = Math.Max(_cpuMaxMs, cpuMs);
            _gpuSumMs += gpuMs;
            _gpuMaxMs = Math.Max(_gpuMaxMs, gpuMs);
            if (gpuMs > GPU_LIMIT_MS)
            {
                _slowGpuFrames++;
            }
        }

        /// <summary>Describes the parts of the song with slow frames.</summary>
        string DescribeSlowParts()
        {
            var text = new StringBuilder();
            for (var i = 0; i < _slowFramesPerPart.Length; i++)
            {
                if (_slowFramesPerPart[i] != 0)
                {
                    text.Append(text.Length == 0 ? " (" : ", ").Append(_slowFramesPerPart[i]).Append(" from ").Append(i * PART_SEC).Append(" s");
                }
            }
            return text.Length == 0 ? string.Empty : text.Append(')').ToString();
        }

        /// <summary>Gets the time in milliseconds that a share of the frames did not exceed.</summary>
        /// <param name="share">The share from 0 to 1.</param>
        internal double GetPercentile(double share)
        {
            var remaining = Math.Ceiling(Count * share);
            for (var i = 0; i < _bins.Length; i++)
            {
                remaining -= _bins[i];
                if (remaining <= 0)
                {
                    return (i + 1) * BIN_MS;
                }
            }
            return _bins.Length * BIN_MS;
        }

        /// <summary>Describes the frames since the last call and starts again.</summary>
        /// <param name="video">How the background video was shown.</param>
        public string Complete(string video)
        {
            var memory = (GC.GetTotalMemory(false) - _memoryAtStart) / 1048576d;
            var timing = _timings == 0 ? string.Empty : string.Format(CultureInfo.InvariantCulture,
                "main thread {0:F1} ms, longest {1:F1} ms; GPU {2:F1} ms, longest {3:F1} ms, {4} over {5:F1} ms; ",
                _cpuSumMs / _timings, _cpuMaxMs, _gpuSumMs / _timings, _gpuMaxMs, _slowGpuFrames, GPU_LIMIT_MS);
            var text = string.Format(CultureInfo.InvariantCulture,
                "{0} frames, average {1:F2} ms, 99% within {2:F1} ms, {3} over {4} ms{13}, longest {5:F1} ms at {6:F1} s, {7:F1} ms at {8:F1} s, {9:F1} ms at {10:F1} s; managed memory {11:+0.0;-0.0} MB; {14}video: {12}",
                Count, _sumMs / Math.Max(Count, 1), GetPercentile(0.99), _slowFrames, SLOW_FRAME_MS,
                _longest[0].Ms, _longest[0].SongSec, _longest[1].Ms, _longest[1].SongSec, _longest[2].Ms, _longest[2].SongSec, memory, video, DescribeSlowParts(), timing);
            Array.Clear(_bins, 0, _bins.Length);
            Array.Clear(_longest, 0, _longest.Length);
            Array.Clear(_slowFramesPerPart, 0, _slowFramesPerPart.Length);
            _sumMs = _cpuSumMs = _gpuSumMs = _cpuMaxMs = _gpuMaxMs = 0;
            _timings = _slowGpuFrames = 0;
            _slowFrames = 0;
            Count = 0;
            return text;
        }
    }
}

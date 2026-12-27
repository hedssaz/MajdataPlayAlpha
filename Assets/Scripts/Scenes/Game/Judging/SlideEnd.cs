using System;
using MajdataPlay.Scenes.Game.Notes.Slide;

#nullable enable
namespace MajdataPlay.Scenes.Game.Judging
{
    /// <summary>The progress that a slide would have with the arcade areas only.</summary>
    /// <remarks>
    /// Larger areas finish a slide earlier. With the windows of the arcade that can be too early, so the arcade progress is
    /// followed too, and the better time counts.
    /// </remarks>
    internal sealed class ArcadeProgress : IDisposable
    {
        readonly Memory<SlideArea>[] _paths;
        readonly Memory<SlideArea>[] _left;

        /// <param name="paths">The areas of each path, before any was pressed.</param>
        public ArcadeProgress(Memory<SlideArea>[] paths)
        {
            _paths = new Memory<SlideArea>[paths.Length];
            for (var i = 0; i < paths.Length; i++)
            {
                var copy = new SlideArea[paths[i].Length];
                for (var j = 0; j < copy.Length; j++)
                {
                    copy[j] = paths[i].Span[j].CopyUnpressed();
                }
                _paths[i] = copy;
            }
            _left = (Memory<SlideArea>[])_paths.Clone();
        }

        /// <summary>Whether the areas can be pressed yet.</summary>
        public bool IsCheckable { get; set; }

        /// <summary>The areas that are left on the longest path.</summary>
        public int Remaining
        {
            get
            {
                var remaining = 0;
                foreach (var path in _left)
                {
                    remaining = Math.Max(remaining, path.Length);
                }
                return remaining;
            }
        }

        /// <summary>Checks the next areas.</summary>
        /// <returns>Whether an area was reached.</returns>
        public bool Advance<TInput>(ref TInput input) where TInput : struct, ISlideInput
        {
            var isAnyReached = false;
            if (IsCheckable)
            {
                SlideArea? last = null;
                for (var i = 0; i < _left.Length; i++)
                {
                    isAnyReached |= SlideProgress.Advance(ref _left[i], JudgeProfiles.ArcadeSlideAreasAhead, ref input, ref last);
                }
            }
            return isAnyReached;
        }

        /// <summary>Skips the areas that the slide itself has passed.</summary>
        /// <param name="paths">The areas of the slide that are left.</param>
        public void SkipTo(Memory<SlideArea>[] paths)
        {
            for (var i = 0; i < _left.Length; i++)
            {
                if (_left[i].Length > paths[i].Length)
                {
                    _left[i] = _left[i].Slice(_left[i].Length - paths[i].Length);
                }
            }
        }

        /// <summary>Skips the areas that are left, because the next part of the slide goes on.</summary>
        public void Finish() => Array.Clear(_left, 0, _left.Length);

        public void Dispose()
        {
            foreach (var path in _paths)
            {
                foreach (ref var area in path.Span)
                {
                    area.Dispose();
                }
            }
        }
    }

    /// <summary>Decides when a slide with larger areas and the windows of the arcade ends.</summary>
    internal static class SlideEnd
    {
        /// <param name="reached">The time when the larger areas were done.</param>
        /// <param name="now">The time of the frame.</param>
        /// <param name="isArcadeDone">Whether the arcade areas are done too.</param>
        /// <param name="isTraced">Whether a finger still traces the slide.</param>
        /// <param name="judgeSeconds">The best time for the end.</param>
        /// <param name="bestSec">How far from it the result is still the best.</param>
        /// <param name="worstSec">How far after it the arcade gives no better result than an early end.</param>
        /// <returns>The time that counts, or null while a better one can still come.</returns>
        public static float? Decide(float reached, float now, bool isArcadeDone, bool isTraced, float judgeSeconds, float bestSec, float worstSec)
        {
            var early = judgeSeconds - reached;
            if (early <= bestSec)
            {
                return reached;
            }
            if (isArcadeDone)
            {
                return Math.Abs(now - judgeSeconds) < early ? now : reached;
            }
            return !isTraced || now - judgeSeconds >= Math.Min(early, worstSec) ? reached : null;
        }
    }
}

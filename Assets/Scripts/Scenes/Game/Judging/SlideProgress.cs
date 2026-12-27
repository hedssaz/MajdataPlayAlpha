using System;
using MajdataPlay.IO;
using MajdataPlay.Scenes.Game.Notes.Slide;

#nullable enable
namespace MajdataPlay.Scenes.Game.Judging
{
    /// <summary>Reads the touch areas for a slide.</summary>
    internal interface ISlideInput
    {
        /// <summary>Checks an area that is next on the path.</summary>
        /// <param name="isArcadePressed">Whether it is pressed in the arcade profile.</param>
        /// <returns>Whether it is pressed.</returns>
        bool IsPressed(SensorArea area, out bool isArcadePressed);
    }

    /// <summary>Moves a slide forward along its areas.</summary>
    internal static class SlideProgress
    {
        /// <summary>Checks the next areas of a path and removes those that are done.</summary>
        /// <param name="areas">The areas that are left.</param>
        /// <param name="areasAhead">How many areas may be missed at once.</param>
        /// <param name="last">Receives the last area that was reached.</param>
        /// <returns>Whether an area was reached.</returns>
        public static bool Advance<TInput>(ref Memory<SlideArea> areas, int areasAhead, ref TInput input, ref SlideArea? last)
            where TInput : struct, ISlideInput
        {
            var isAnyReached = false;
            while (!areas.IsEmpty)
            {
                var queue = areas.Span;
                ref var first = ref queue[0];
                Check(ref first, ref input);

                // Check the areas after it, as far as the ones before them can be skipped

                var reached = -1;
                var end = Math.Min(queue.Length - 1, first.On ? Math.Max(1, areasAhead) : areasAhead);
                for (var i = 1; i <= end && (queue[i - 1].IsSkippable || queue[i - 1].On); i++)
                {
                    Check(ref queue[i], ref input);
                    if (queue[i].On)
                    {
                        reached = i;
                        break;
                    }
                }
                if (reached > 0)
                {
                    last = queue[reached];
                    isAnyReached = true;
                    areas = areas.Slice(queue[reached].IsFinished ? reached + 1 : reached);
                    continue;
                }

                // Finally check the first area

                if (first.On)
                {
                    last = first;
                    isAnyReached = true;
                    if (first.IsFinished)
                    {
                        areas = areas.Slice(1);
                    }
                }
                break;
            }
            return isAnyReached;
        }

        static void Check<TInput>(ref SlideArea slideArea, ref TInput input) where TInput : struct, ISlideInput
        {
            var areas = slideArea.IncludedAreas;
            for (var i = 0; i < areas.Length; i++)
            {
                var state = input.IsPressed(areas[i], out var isArcadePressed) ? SwitchStatus.On : SwitchStatus.Off;
                slideArea.Check(areas[i], state, isArcadePressed ? SwitchStatus.On : SwitchStatus.Off);
            }
        }
    }
}

using System;
using MajdataPlay.Scenes.Game.Notes.Slide;

#nullable enable
namespace MajdataPlay.Scenes.Game.Judging
{
    /// <summary>What the player does with a slide while the song plays again up to the moment of a pause.</summary>
    /// <remarks>
    /// The star comes back along the path as a lead-in, and the player follows it. The real progress stays as it was at
    /// the pause, so this follows the path from the star on.
    /// </remarks>
    internal sealed class SlideReplay : IDisposable
    {
        /// <summary>How many areas a finger may be behind the star and still follow it.</summary>
        const int AREAS_BEHIND = 2;

        readonly Memory<SlideArea>[] _paths;
        readonly Memory<SlideArea>[] _left;
        readonly int[] _lastPressed;
        readonly int[] _pressedAreas;
        readonly int _kept;

        /// <param name="paths">All areas of each path. They are copied.</param>
        /// <param name="keepsLast">Whether the last area always waits for the end of the replay, because it finishes the slide.</param>
        public SlideReplay(Memory<SlideArea>[] paths, bool keepsLast)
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
            _lastPressed = new int[paths.Length];
            Array.Fill(_lastPressed, -1);
            _pressedAreas = new int[paths.Length];
            _kept = keepsLast ? 1 : 0;
        }

        /// <summary>The song time of the last frame.</summary>
        public float Seconds { get; set; }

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

        /// <summary>How many areas of one path were pressed one after the other.</summary>
        public int PressedAreas
        {
            get
            {
                var count = 0;
                foreach (var areas in _pressedAreas)
                {
                    count = Math.Max(count, areas);
                }
                return count;
            }
        }

        /// <summary>Gets the areas that are left on a path.</summary>
        public int GetRemaining(int path) => _left[path].Length;

        /// <summary>Skips the areas of a path that the star has passed.</summary>
        public void Skip(int path, int passed)
        {
            var remaining = Math.Max(_paths[path].Length - passed, Math.Min(_kept, _paths[path].Length));
            if (remaining < _left[path].Length)
            {
                _left[path] = _left[path].Slice(_left[path].Length - remaining);
            }
        }

        /// <summary>Checks the next areas.</summary>
        /// <returns>Whether a finger is on the path where the slide goes on, or a little behind.</returns>
        public bool Follow<TInput>(int areasAhead, ref TInput input) where TInput : struct, ISlideInput
        {
            var isAnyPressed = false;
            SlideArea? last = null;
            for (var i = 0; i < _left.Length; i++)
            {
                if (_left[i].Length > _kept)
                {
                    var areas = _left[i].Slice(0, _left[i].Length - _kept);
                    var count = areas.Length;
                    SlideProgress.Advance(ref areas, areasAhead, ref input, ref last);
                    _left[i] = _left[i].Slice(count - areas.Length);
                }
                var next = Math.Min(_paths[i].Length - _left[i].Length, _paths[i].Length - 1);
                for (var index = next; index >= Math.Max(0, next - AREAS_BEHIND); index--)
                {
                    if (!IsPressed(_paths[i].Span[index], ref input))
                    {
                        continue;
                    }
                    isAnyPressed = true;
                    if (index != _lastPressed[i])
                    {
                        _lastPressed[i] = index;
                        _pressedAreas[i]++;
                    }
                    break;
                }
            }
            return isAnyPressed;
        }

        static bool IsPressed<TInput>(in SlideArea slideArea, ref TInput input) where TInput : struct, ISlideInput
        {
            foreach (var area in slideArea.IncludedAreas)
            {
                if (input.IsPressed(area, out _))
                {
                    return true;
                }
            }
            return false;
        }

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
}

#nullable enable
using System;

namespace MajdataPlay.FFmpeg.Internal
{
    /// <summary>Limits how many frames are presented in the long run, without holding back single frames.</summary>
    /// <remarks>
    /// A display refresh seldom matches the time of a video frame: at 60 Hz a video with 24 fps alternates between two and
    /// three refreshes. A fixed minimum distance would make every frame wait for the third one, so some would be dropped.
    /// </remarks>
    internal struct PresentationPacer
    {
        /// <summary>The wall-clock time in seconds from which the next frame can be presented.</summary>
        private double _earliest;

        /// <summary>Tells whether a frame can be presented.</summary>
        /// <param name="now">The wall-clock time in seconds.</param>
        public readonly bool CanPresent(double now) => now >= _earliest;

        /// <summary>Remembers a presented frame.</summary>
        /// <param name="now">The wall-clock time in seconds.</param>
        /// <param name="interval">The nominal time between two frames in seconds.</param>
        public void Present(double now, double interval) => _earliest = Math.Max(_earliest + interval, now);
    }
}

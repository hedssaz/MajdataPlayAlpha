using UnityEngine;

#nullable enable
namespace MajdataPlay.IO
{
    /// <summary>One finger on the screen in one input frame.</summary>
    internal readonly struct PointerContact
    {
        public int Id { get; init; }

        /// <summary>The position relative to the center of the ring, in units of the scene.</summary>
        public Vector2 Position { get; init; }

        /// <summary>Whether <see cref="Position"/> is on or around the ring and not on another display or outside of the window.</summary>
        public bool IsOnField { get; init; }

        /// <summary>Whether the finger touched the screen in this frame.</summary>
        public bool HasBegun { get; init; }

        /// <summary>The time of the position on the input clock, or zero when it is unknown.</summary>
        public long Ticks { get; init; }

        /// <summary>The areas under the finger in the layout of <see cref="ScreenTouchMapper"/>.</summary>
        public ulong Areas { get; init; }

        /// <summary>The areas that got a click from the finger in this frame, in the same layout.</summary>
        public ulong ClickedAreas { get; init; }

        /// <summary>Gets the ring buttons of a mask, with bit 0 for the first button.</summary>
        /// <remarks>Buttons that act as touch areas are not included.</remarks>
        public static uint GetButtons(ulong areas) => IsSensorOnly(areas) ? 0 : (uint)areas & 0xFF;

        /// <summary>Gets the 33 touch areas of a mask, with one bit for both halves of the center.</summary>
        public static ulong GetSensors(ulong areas)
        {
            const int Center = (int)SensorArea.C;
            var physical = (areas >> 12) & ((1UL << 34) - 1);
            var upToCenter = physical & ((1UL << (Center + 1)) - 1);
            var fromSecondHalf = physical >> (Center + 1);
            var sensors = upToCenter | (fromSecondHalf << Center);
            return IsSensorOnly(areas) ? sensors | (areas & 0xFF) : sensors;
        }

        static bool IsSensorOnly(ulong areas) => (areas & (1UL << 63)) != 0;
    }
}

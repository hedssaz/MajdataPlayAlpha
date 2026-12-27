using System;
using MajdataPlay.IO;
using UnityEngine;

#nullable enable
namespace MajdataPlay.Scenes.Game.Judging
{
    /// <summary>The areas that a finger presses in the lenient profiles: overlapping circles and directions to the keys.</summary>
    internal static class WideTouchAreas
    {
        /// <summary>The number of touch areas, with one for the center.</summary>
        public const int SensorCount = 33;
        public const int KeyCount = 8;

        static readonly Vector2[] s_centers = new Vector2[SensorCount];
        static readonly float[] s_radii = new float[SensorCount];

        static WideTouchAreas()
        {
            for (var i = 0; i < SensorCount; i++)
            {
                var area = (SensorArea)i;
                var (distance, radius, angle) = area switch
                {
                    <= SensorArea.A8 => (JudgeProfiles.CircleCenterA, JudgeProfiles.CircleRadiusA, KeyAngle(i)),
                    <= SensorArea.B8 => (JudgeProfiles.CircleCenterB, JudgeProfiles.CircleRadiusB, KeyAngle(area - SensorArea.B1)),
                    SensorArea.C => (0f, JudgeProfiles.CircleRadiusC, 0f),
                    <= SensorArea.D8 => (JudgeProfiles.CircleCenterD, JudgeProfiles.CircleRadiusD, 45f * (area - SensorArea.D1)),
                    _ => ((area - SensorArea.E1) % 2 == 0 ? JudgeProfiles.CircleCenterE : JudgeProfiles.CircleCenterEDiagonal,
                          JudgeProfiles.CircleRadiusE, 45f * (area - SensorArea.E1))
                };
                s_centers[i] = Direction(angle) * distance;
                s_radii[i] = radius;
            }
        }

        /// <summary>Gets the center of a touch area in ring radii.</summary>
        public static Vector2 Center(SensorArea area) => s_centers[(int)area];

        /// <summary>Gets the touch areas around a position as a mask with one bit per area.</summary>
        /// <param name="position">The position relative to the center of the ring, in ring radii.</param>
        /// <param name="scale">The size of the circles.</param>
        public static ulong Sensors(Vector2 position, float scale)
        {
            var mask = 0UL;
            for (var i = 0; i < SensorCount; i++)
            {
                var radius = s_radii[i] * scale;
                if ((position - s_centers[i]).sqrMagnitude <= radius * radius)
                {
                    mask |= 1UL << i;
                }
            }
            return mask;
        }

        /// <summary>Gets the keys that a position points to. There can be two on the border between them.</summary>
        public static uint Keys(Vector2 position)
        {
            if (position.magnitude < JudgeProfiles.KeyInnerLimit)
            {
                return 0;
            }
            // Clockwise from the top.
            var angle = Mathf.Atan2(position.x, position.y) * Mathf.Rad2Deg;
            var mask = 0u;
            for (var i = 0; i < KeyCount; i++)
            {
                if (Math.Abs(Mathf.DeltaAngle(angle, KeyAngle(i))) <= JudgeProfiles.KeyHalfAngle)
                {
                    mask |= 1u << i;
                }
            }
            return mask;
        }

        static float KeyAngle(int index) => 22.5f + 45f * index;

        static Vector2 Direction(float degrees) =>
            new(Mathf.Sin(degrees * Mathf.Deg2Rad), Mathf.Cos(degrees * Mathf.Deg2Rad));
    }
}

using System;
using MajdataPlay.Scenes.Game.Notes;

#nullable enable
namespace MajdataPlay.Scenes.Game.Judging
{
    /// <summary>The grades of AstroDX, computed from the numbers in <see cref="JudgeProfiles"/>.</summary>
    /// <remarks>A value is 0 to 1 for Critical, 1 to 2 for Perfect, 2 to 3 for Great, 3 to 4 for Good and 4 for Miss.</remarks>
    internal static class LenientGrades
    {
        /// <summary>Gets the position of an error in a table of limits.</summary>
        public static double Interpolate(double error, double[] limits)
        {
            error = Math.Abs(error);
            if (error <= limits[0])
            {
                return error / limits[0];
            }
            for (var i = 1; i < limits.Length; i++)
            {
                if (error <= limits[i])
                {
                    return i + (error - limits[i - 1]) / (limits[i] - limits[i - 1]);
                }
            }
            return limits.Length;
        }

        /// <summary>Converts a value to a grade of this game.</summary>
        /// <param name="value">The value of the note.</param>
        /// <param name="isFast">Whether the input was early.</param>
        public static JudgeGrade ToGrade(double value, bool isFast)
        {
            var progress = value - Math.Truncate(value);
            var late = (int)value switch
            {
                0 => JudgeGrade.Perfect,
                1 => progress <= 1d / 2 ? JudgeGrade.LatePerfect2nd : JudgeGrade.LatePerfect3rd,
                2 => progress < 1d / 3 ? JudgeGrade.LateGreat
                    : progress < 2d / 3 ? JudgeGrade.LateGreat2nd : JudgeGrade.LateGreat3rd,
                3 => JudgeGrade.LateGood,
                _ => JudgeGrade.Miss
            };
            // The early grades mirror the late ones around Perfect.
            return isFast && late != JudgeGrade.Miss ? JudgeGrade.Perfect + (JudgeGrade.Perfect - late) : late;
        }

        /// <summary>Gets the better of two grades, or the first one when they are worth the same.</summary>
        public static JudgeGrade Better(JudgeGrade first, JudgeGrade second) =>
            DistanceToPerfect(second) < DistanceToPerfect(first) ? second : first;

        static int DistanceToPerfect(JudgeGrade grade) => Math.Abs(grade - JudgeGrade.Perfect);

        /// <summary>Grades a finished slide.</summary>
        /// <param name="sinceEnd">The seconds since the star arrived. Negative before that.</param>
        /// <param name="distance">The distance that the star still has to go, in ring radii.</param>
        /// <param name="rules">Supplies which of the two rules apply.</param>
        public static double Slide(double sinceEnd, float distance, JudgeRules rules)
        {
            var value = rules.SlideWindow ? Interpolate(sinceEnd, JudgeProfiles.SlideFinish) : 4d;
            if (rules.SlideDistance && sinceEnd <= 0)
            {
                var limit = distance < JudgeProfiles.SlideCriticalDistance ? 0
                    : distance < JudgeProfiles.SlideGreatDistance ? 2 : 3;
                if (limit < (int)value)
                {
                    value = limit;
                }
            }
            return value;
        }

        /// <summary>Combines the head of a hold with its releases.</summary>
        /// <param name="head">The value of the head.</param>
        /// <param name="released">The seconds without contact that remain after the allowed ones.</param>
        /// <param name="length">The length of the hold in seconds.</param>
        /// <param name="isTouch">Whether it is a touch hold.</param>
        public static double Hold(double head, float released, float length, bool isTouch)
        {
            var ratio = length > 0 ? released / length : 0;
            var body = Interpolate(ratio, isTouch ? JudgeProfiles.TouchHoldBody : JudgeProfiles.HoldBody);
            if (isTouch && body <= 1)
            {
                head = Math.Max(0, head - 1);
            }
            head = Math.Min(head, 3);
            return head + body / 4 * (4 - head);
        }
    }

    /// <summary>Measures how long a hold is not pressed.</summary>
    internal struct HoldReleaseMeter
    {
        float _gap;
        float _sum;

        /// <summary>Adds a frame between the head and the end of the hold.</summary>
        public void Add(bool isPressed, float seconds, bool isTouch)
        {
            if (isPressed)
            {
                CloseGap(isTouch);
            }
            else
            {
                _gap += seconds;
            }
        }

        /// <summary>Ends the measurement and gets the seconds that count.</summary>
        public float Finish(bool isTouch)
        {
            CloseGap(isTouch);
            return Math.Max(0, _sum - (isTouch ? JudgeProfiles.TouchHoldReleaseSec : JudgeProfiles.HoldReleaseSec));
        }

        void CloseGap(bool isTouch)
        {
            _sum += isTouch ? _gap : Math.Max(0, _gap - JudgeProfiles.HoldReleaseSec);
            _gap = 0;
        }
    }
}

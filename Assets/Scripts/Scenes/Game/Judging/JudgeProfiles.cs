using System;
using MajdataPlay.Settings;

#nullable enable
namespace MajdataPlay.Scenes.Game.Judging
{
    /// <summary>What a song allows on top of the arcade judgement. The arcade profile allows nothing.</summary>
    internal sealed class JudgeRules
    {
        /// <summary>Also grades a slide by the end of its star. The better of both grades counts.</summary>
        public bool SlideWindow { get; init; }

        /// <summary>Also grades an early or unfinished slide by the distance that is left.</summary>
        public bool SlideDistance { get; init; }

        /// <summary>How many areas of a slide may be missed at once.</summary>
        public int SlideAreasAhead { get; init; } = JudgeProfiles.ArcadeSlideAreasAhead;

        /// <summary>The size of the round touch areas relative to AstroDX, or zero to use only the arcade areas.</summary>
        public float TouchCircles { get; init; }

        /// <summary>The size of the round touch areas of slides, or zero to use only the arcade areas.</summary>
        public float SlideCircles { get; init; }

        /// <summary>Whether <see cref="SlideCircles"/> counts for every finger from the time of the head on, not only for one that traces the slide.</summary>
        public bool SlideAnyFinger { get; init; }

        /// <summary>Presses the key that a finger points to, also inside the ring.</summary>
        public bool KeysByDirection { get; init; }

        /// <summary>Reduces the error of a tap that a finger reaches without leaving the screen.</summary>
        public bool SlideIntoKeys { get; init; }

        /// <summary>Forgives short releases of a hold.</summary>
        public bool HoldReleases { get; init; }

        /// <summary>Whether a finger can press more than the arcade areas under it.</summary>
        public bool HasWideAreas => TouchCircles > 0f || KeysByDirection;

        public bool IsArcade => IsSameAs(JudgeProfiles.Arcade);

        /// <summary>Whether nothing but the size of the touch areas is easier than in the arcade profile.</summary>
        public bool HasOnlyLargerAreas => !SlideWindow && !SlideDistance && !SlideIntoKeys && !HoldReleases &&
            !SlideAnyFinger && SlideAreasAhead <= JudgeProfiles.ArcadeSlideAreasAhead;

        public bool IsSameAs(JudgeRules other) =>
            SlideWindow == other.SlideWindow && SlideDistance == other.SlideDistance &&
            SlideAreasAhead == other.SlideAreasAhead && Math.Abs(TouchCircles - other.TouchCircles) < .01f &&
            Math.Abs(SlideCircles - other.SlideCircles) < .01f && SlideAnyFinger == other.SlideAnyFinger &&
            KeysByDirection == other.KeysByDirection && SlideIntoKeys == other.SlideIntoKeys &&
            HoldReleases == other.HoldReleases;

        public static JudgeRules From(JudgeOptions options) => options.JudgeProfile switch
        {
            JudgeProfileOption.TouchScreen => JudgeProfiles.TouchScreen,
            JudgeProfileOption.Mobile => JudgeProfiles.Mobile,
            JudgeProfileOption.Custom => FromItems(options),
            _ => JudgeProfiles.Arcade
        };

        public static JudgeRules FromItems(JudgeOptions options) => new()
        {
            SlideWindow = options.SlideWindow,
            SlideDistance = options.SlideDistance,
            SlideAreasAhead = options.SlideAreasAhead,
            TouchCircles = options.TouchCircles,
            SlideCircles = options.SlideCircles,
            SlideAnyFinger = options.SlideAnyFinger,
            KeysByDirection = options.KeysByDirection,
            SlideIntoKeys = options.SlideIntoKeys,
            HoldReleases = options.HoldReleases
        };

        /// <summary>Gets the profile of the results. Custom rules that change nothing count as arcade.</summary>
        public static JudgeProfileOption ProfileOf(JudgeOptions options) =>
            options.JudgeProfile == JudgeProfileOption.Custom && From(options).IsArcade
                ? JudgeProfileOption.Arcade
                : options.JudgeProfile;

        /// <summary>Gets the mark of the scores that the settings lead to.</summary>
        public static PlayAssists GetAssist(JudgeOptions options) => ProfileOf(options) switch
        {
            JudgeProfileOption.TouchScreen => PlayAssists.TouchScreenJudge,
            JudgeProfileOption.Mobile => PlayAssists.MobileJudge,
            JudgeProfileOption.Custom when From(options).HasOnlyLargerAreas => PlayAssists.CustomJudge | PlayAssists.TouchScreenJudge,
            JudgeProfileOption.Custom => PlayAssists.CustomJudge,
            _ => PlayAssists.None
        };
    }

    /// <summary>
    /// The judgement profiles and all of their numbers.
    /// </summary>
    /// <remarks>
    /// The numbers marked with a section come from an analysis of AstroDX 2.2.0 for Android (judgement.md). Lengths there
    /// are in units of its scene, in which the ring has a radius of 4.335; here they are in ring radii. Numbers marked as
    /// "own choice" are not from AstroDX.
    /// </remarks>
    internal static class JudgeProfiles
    {
        /// <summary>The judgement of this game before the profiles: the area after the next one also counts.</summary>
        public const int ArcadeSlideAreasAhead = 1;

        public static readonly JudgeRules Arcade = new();

        public static readonly JudgeRules Mobile = new()
        {
            SlideWindow = true,
            SlideDistance = true,
            SlideAreasAhead = 1,    // section 2, SlideTolerance
            TouchCircles = 1f,      // section 2, TouchSensorRadius
            SlideCircles = 1f,      // the same
            SlideAnyFinger = true,  // section 5.1, from the time of the head
            KeysByDirection = true, // section 4
            SlideIntoKeys = true,   // section 1.2
            HoldReleases = true     // section 1.4
        };

        /// <summary>
        /// The areas of <see cref="Mobile"/>, for slides only under a finger that traces them (own choice, see
        /// <see cref="SlideTracers"/>). Everything about time stays as in the arcade.
        /// </summary>
        public static readonly JudgeRules TouchScreen = new()
        {
            SlideAreasAhead = Mobile.SlideAreasAhead,
            TouchCircles = Mobile.TouchCircles,
            SlideCircles = Mobile.SlideCircles,
            KeysByDirection = Mobile.KeysByDirection
        };

        /// <summary>Gets the profile whose values the custom items have, or custom when they are different from all.</summary>
        public static JudgeProfileOption FindValues(JudgeOptions options)
        {
            var values = JudgeRules.FromItems(options);
            return values.IsSameAs(Arcade) ? JudgeProfileOption.Arcade
                : values.IsSameAs(TouchScreen) ? JudgeProfileOption.TouchScreen
                : values.IsSameAs(Mobile) ? JudgeProfileOption.Mobile : JudgeProfileOption.Custom;
        }

        /// <summary>Copies the values of a profile into the custom items.</summary>
        public static void CopyValues(JudgeProfileOption profile, JudgeOptions options)
        {
            if (profile == JudgeProfileOption.Custom)
            {
                return;
            }
            var values = profile switch
            {
                JudgeProfileOption.TouchScreen => TouchScreen,
                JudgeProfileOption.Mobile => Mobile,
                _ => Arcade
            };
            options.SlideWindow = values.SlideWindow;
            options.SlideDistance = values.SlideDistance;
            options.SlideAreasAhead = values.SlideAreasAhead;
            options.TouchCircles = values.TouchCircles;
            options.SlideCircles = values.SlideCircles;
            options.SlideAnyFinger = values.SlideAnyFinger;
            options.KeysByDirection = values.KeysByDirection;
            options.SlideIntoKeys = values.SlideIntoKeys;
            options.HoldReleases = values.HoldReleases;
        }

        /// <summary>The radius of the ring in units of the AstroDX scene (section 3).</summary>
        const float SourceRing = 4.335f;

        /// <summary>The radius of the ring in units of the scene of this game.</summary>
        public const float Ring = 4.8f;

        // Upper limits of Critical, Perfect, Great and Good (section 1.1). A zero skips the grade.
        public static readonly double[] TapWindow = { .017, .050, .100, .150 };
        public static readonly double[] TouchWindow = { .150, .217, .250, .300 };
        public static readonly double[] HoldBody = { .35, 0, .55, .75 };
        public static readonly double[] TouchHoldBody = { .25, 0, .50, .75 };
        public static readonly double[] SlideFinish = { .383, 0, .583, .700 };

        /// <summary>The part of a release that a hold ignores, in seconds, each time and once more in total (section 1.4).</summary>
        public const float HoldReleaseSec = .150f;

        /// <summary>The part of all releases of a touch hold that is ignored, in seconds (section 1.4).</summary>
        public const float TouchHoldReleaseSec = .300f;

        /// <summary>The error that remains when a finger slides into a key (section 1.2).</summary>
        public const float SlideIntoKeyFactor = .75f;

        // Distances that the star of a slide still has to go, in ring radii (section 1.5).
        public const float SlideCriticalDistance = 6f / SourceRing;
        public const float SlideGreatDistance = 11f / SourceRing;
        public const float SlideUnfinishedGoodDistance = 4.5f / SourceRing;

        // Centers and radii of the round touch areas in ring radii (section 3).
        public const float CircleCenterA = 3.6f * 1.205f / SourceRing;
        public const float CircleCenterB = 2f / SourceRing;
        public const float CircleCenterD = 3.8f / SourceRing;
        public const float CircleCenterE = 2.8114f / SourceRing;
        public const float CircleCenterEDiagonal = 2.817962f / SourceRing;
        public const float CircleRadiusA = 1.66f / SourceRing;
        public const float CircleRadiusB = 1.4f / SourceRing;
        public const float CircleRadiusC = 1.8f / SourceRing;
        public const float CircleRadiusD = 1.8f / SourceRing;
        public const float CircleRadiusE = 1.4f / SourceRing;

        /// <summary>The distance from the center, in ring radii, from which a finger points to a key (section 4).</summary>
        /// <remarks>AstroDX also has an outer limit of 1.369. Here everything outside counts, as in the arcade profile.</remarks>
        public const float KeyInnerLimit = (SourceRing - 3.2f / 2f) / SourceRing;

        /// <summary>Half of the angle in which a finger points to a key, in degrees (section 4).</summary>
        /// <remarks>It is slightly more than 22.5 there, so that no direction lies between two keys.</remarks>
        public const float KeyHalfAngle = 22.722f;

        /// <summary>
        /// Own choice: a press beside the arcade area that is earlier than this, in seconds, waits for a better press. The
        /// value is the limit of Perfect. AstroDX uses such a press at once, so it can take a later note early. A press
        /// right on a note that is already judged is also preferred by this time over a note beside it.
        /// </summary>
        public const float EarlyPressLimit = .050f;

        /// <summary>
        /// Own choice: how far a finger moves, in ring radii, until it traces the slide that it pressed. AstroDX advances
        /// a slide with every finger. The value is above the trembling of a finger that rests on a hold.
        /// </summary>
        public const float SlideTraceDistance = .15f;

        /// <summary>Own choice: notes that differ less than this, in seconds, count as simultaneous.</summary>
        public const float SimultaneousSec = .001f;
    }
}

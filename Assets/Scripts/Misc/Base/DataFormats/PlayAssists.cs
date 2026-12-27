using System;

namespace MajdataPlay
{
    /// <summary>
    /// What made a play easier than on the arcade cabinet. Such a play is not sent online, and it is stored apart unless
    /// only the touch areas are different, see <see cref="PlayAssistsExtensions.IsNormalScore"/>.
    /// </summary>
    /// <remarks>The values are stored in the score database.</remarks>
    [Flags]
    public enum PlayAssists
    {
        None = 0,
        /// <summary>The play was paused.</summary>
        Paused = 1,
        /// <summary>The mobile judge profile.</summary>
        MobileJudge = 2,
        /// <summary>Judge rules set by the player.</summary>
        CustomJudge = 4,
        /// <summary>
        /// Other touch areas with the windows and scoring of the arcade. Together with <see cref="CustomJudge"/>, the areas
        /// were set by the player.
        /// </summary>
        TouchScreenJudge = 8
    }

    internal static class PlayAssistsExtensions
    {
        /// <summary>Whether the times and the scoring were those of the arcade, so that the play counts for its record.</summary>
        public static bool IsNormalScore(this PlayAssists assists) =>
            (assists & PlayAssists.MobileJudge) == 0 && (assists & (PlayAssists.CustomJudge | PlayAssists.TouchScreenJudge)) != PlayAssists.CustomJudge;
    }
}

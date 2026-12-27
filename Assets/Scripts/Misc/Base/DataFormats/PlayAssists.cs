using System;

namespace MajdataPlay
{
    /// <summary>
    /// What made a play easier than on the arcade cabinet. Such a play is stored apart and is not sent online.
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
        /// <summary>The judge profile with larger touch areas and the windows of the arcade.</summary>
        TouchScreenJudge = 8
    }
}

namespace MajdataPlay.Scenes.Game
{
    /// <summary>Tells the notes about a pause of the game.</summary>
    internal static class GamePause
    {
        /// <summary>
        /// Gets whether the song plays again from before the pause up to the moment of the pause.
        /// </summary>
        /// <remarks>
        /// Notes only show themselves during that time. They keep what they know about the player, because judging starts
        /// again exactly where it was paused. Only slides look at the fingers already, to see who follows the star again.
        /// </remarks>
        internal static bool IsReplaying { get; set; }

        /// <summary>How long a hold in progress waits for the finger after judging continues.</summary>
        internal const float HoldGraceSec = 0.25f;

        /// <summary>Gets the song time until which a missing finger does not count as a release.</summary>
        internal static float HoldGraceEndSec { get; set; } = float.NegativeInfinity;
    }
}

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
        /// again exactly where it was paused.
        /// </remarks>
        internal static bool IsReplaying { get; set; }
    }
}

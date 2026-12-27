using UnityEngine.Scripting;

namespace MajdataPlay.Settings
{
    /// <summary>How easily input counts. <see cref="JudgeModeOption"/> decides how the result is scored.</summary>
    /// <remarks>
    /// The names and numbers are stored in settings files, so new ones go to the end. The order in the settings is that of
    /// <see cref="OptionEnumerators.JudgeProfileEnumerator"/>.
    /// </remarks>
    [Preserve]
    public enum JudgeProfileOption
    {
        /// <summary>The areas and windows of the arcade cabinet.</summary>
        Arcade = 0,
        /// <summary>Larger touch areas and more forgiving slides and holds.</summary>
        Mobile = 1,
        Custom = 2,
        /// <summary>The touch areas of <see cref="Mobile"/> with the windows of <see cref="Arcade"/>.</summary>
        TouchScreen = 3
    }
}

using UnityEngine.Scripting;

namespace MajdataPlay.Settings
{
    /// <summary>How easily input counts. <see cref="JudgeModeOption"/> decides how the result is scored.</summary>
    [Preserve]
    public enum JudgeProfileOption
    {
        /// <summary>The areas and windows of the arcade cabinet.</summary>
        Arcade,
        /// <summary>Larger touch areas and more forgiving slides and holds.</summary>
        Mobile,
        Custom
    }
}

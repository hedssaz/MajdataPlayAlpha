using UnityEngine.Scripting;

namespace MajdataPlay.Settings
{
    [Preserve]
    public enum PauseTriggerOption
    {
        /// <summary>A tap on a wide screen, a hold on a tall screen, where the button is closer to the notes.</summary>
        Auto,
        Tap,
        DoubleTap,
        Hold
    }
}

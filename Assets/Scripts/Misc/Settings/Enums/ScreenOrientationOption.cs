using UnityEngine.Scripting;
#nullable enable
namespace MajdataPlay.Settings
{
    /// <summary>Specifies the orientations a phone or tablet may use.</summary>
    [Preserve]
    public enum ScreenOrientationOption
    {
        /// <summary>Follows the device.</summary>
        Auto = 0,

        /// <summary>Uses both portrait orientations.</summary>
        Portrait = 1,

        /// <summary>Uses both landscape orientations.</summary>
        Landscape = 2
    }
}

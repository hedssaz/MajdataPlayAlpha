#nullable enable
namespace MajdataPlay.Diagnostics
{
    /// <summary>Reads why the system may limit the frame rate. Only iOS and iPadOS report it.</summary>
    internal static class SystemLimits
    {
        /// <summary>The thermal state from which the system slows the game down.</summary>
        const int SERIOUS = 2;

        static readonly string[] THERMAL_STATES = { "nominal", "fair", "serious", "critical" };

        static int _thermalState;

        /// <summary>Gets whether the low power mode is on, as of the last <see cref="Refresh"/>.</summary>
        public static bool IsLowPower { get; private set; }

        /// <summary>Gets whether the device is hot, as of the last <see cref="Refresh"/>.</summary>
        public static bool IsHot => _thermalState >= SERIOUS;

#if UNITY_IOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")]
        static extern int MajGetSystemLimits();

        [System.Runtime.InteropServices.DllImport("__Internal")]
        static extern int MajGetMaximumFrameRate();
#endif

        /// <summary>Reads the state again. It costs little, but is not needed in every frame.</summary>
        public static void Refresh()
        {
#if UNITY_IOS && !UNITY_EDITOR
            var limits = MajGetSystemLimits();
            IsLowPower = (limits & 1) != 0;
            _thermalState = limits >> 1;
#endif
        }

        /// <summary>Describes the state for the log.</summary>
        public static string Describe()
        {
            Refresh();
            var state = System.Math.Clamp(_thermalState, 0, THERMAL_STATES.Length - 1);
            var screen = 0;
#if UNITY_IOS && !UNITY_EDITOR
            screen = MajGetMaximumFrameRate();
#endif
            return $"screen up to {screen} Hz, {UnityEngine.Application.targetFrameRate} frames per second requested, " +
                   $"low power mode {(IsLowPower ? "on" : "off")}, thermal state {THERMAL_STATES[state]}";
        }
    }
}

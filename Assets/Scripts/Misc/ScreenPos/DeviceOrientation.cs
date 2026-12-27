#nullable enable
using MajdataPlay.Settings;
using UnityEngine;

namespace MajdataPlay
{
    /// <summary>
    /// Restricts the orientations a phone or tablet may rotate to.
    /// </summary>
    internal static class DeviceOrientation
    {
        /// <summary>
        /// The option that was last applied, or <see langword="null"/> before the first call.
        /// </summary>
        private static ScreenOrientationOption? s_option;

        /// <summary>
        /// Whether rotation was locked by the last call.
        /// </summary>
        private static bool s_locked;

        /// <summary>
        /// Applies the orientation setting and the lock. Does nothing while neither changes.
        /// </summary>
        /// <param name="option">The orientation setting.</param>
        /// <param name="locked">Whether the current orientation must be kept.</param>
        internal static void Apply(ScreenOrientationOption option, bool locked)
        {
            if (!Application.isMobilePlatform || (s_option == option && s_locked == locked))
            {
                return;
            }
            s_option = option;
            s_locked = locked;

            var current = Screen.orientation;
            var portrait = option != ScreenOrientationOption.Landscape;
            var landscape = option != ScreenOrientationOption.Portrait;
            // With automatic rotation the system still turns the screen if the present orientation is no longer allowed.
            Screen.orientation = ScreenOrientation.AutoRotation;
            Screen.autorotateToPortrait = locked ? current == ScreenOrientation.Portrait : portrait;
            Screen.autorotateToPortraitUpsideDown = locked ? current == ScreenOrientation.PortraitUpsideDown : portrait;
            Screen.autorotateToLandscapeLeft = locked ? current == ScreenOrientation.LandscapeLeft : landscape;
            Screen.autorotateToLandscapeRight = locked ? current == ScreenOrientation.LandscapeRight : landscape;
#if UNITY_IOS && !UNITY_EDITOR
            SetInterfaceOrientationLocked(locked);
#endif
        }

#if UNITY_IOS && !UNITY_EDITOR
        /// <summary>
        /// Asks iPadOS 26 and later to keep the orientation; it may ignore the allowed orientations of an app.
        /// </summary>
        /// <param name="locked">Whether the orientation must be kept.</param>
        [System.Runtime.InteropServices.DllImport("__Internal", EntryPoint = "MajSetInterfaceOrientationLocked")]
        private static extern void SetInterfaceOrientationLocked([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.I1)] bool locked);
#endif
    }
}

#nullable enable
using MajdataPlay.Diagnostics;
using MajdataPlay.IO;
using MajdataPlay.Scenes.Game;
using MajdataPlay.Settings;
using UnityEngine;
using UnityEngine.UI;

namespace MajdataPlay
{
    /// <summary>
    /// Calculates the shared <see cref="ScreenPosCanvasLayout"/> from the screen size and the screen layout settings.
    /// </summary>
    /// <remarks>
    /// This component lives on the persistent <c>GlobalCanvas</c>. Every canvas, including <c>GlobalCanvas</c> itself,
    /// applies the result through <see cref="ScreenPosCanvasLayoutApplier"/>.
    /// </remarks>
    [DefaultExecutionOrder(140)]
    public sealed class ScreenPosCanvasLayoutProvider : MonoBehaviour
    {
        /// <summary>
        /// The reference resolution used when <c>GlobalCanvas</c> has no <see cref="CanvasScaler"/>.
        /// </summary>
        private static readonly Vector2 s_defaultReferenceResolution = new Vector2(1080f, 1920f);

        /// <summary>
        /// Gets a value indicating whether <see cref="Layout"/> has been calculated at least once.
        /// </summary>
        public bool HasLayout { get; private set; }

        /// <summary>
        /// Gets a number that changes every time <see cref="Layout"/> is recalculated.
        /// </summary>
        public int Version { get; private set; }

        /// <summary>
        /// Gets the most recently calculated layout. Only valid while <see cref="HasLayout"/> is <see langword="true"/>.
        /// </summary>
        public ScreenPosCanvasLayout Layout { get; private set; }

        /// <summary>
        /// Gets the distance of <c>GlobalCanvas</c>, which has the black frame around the displays, from the camera.
        /// </summary>
        public float FrameDistance => _canvas.planeDistance;

        /// <summary>
        /// The canvas of <c>GlobalCanvas</c>.
        /// </summary>
        private Canvas _canvas = null!;

        /// <summary>
        /// The reference resolution of <c>GlobalCanvas</c> before any display scale is applied.
        /// </summary>
        private Vector2 _baseReferenceResolution;

        /// <summary>
        /// The seconds in which the column moves in or out.
        /// </summary>
        private const float ColumnMoveDuration = 0.25f;

        /// <summary>
        /// How far the column has moved in, from 0 to 1.
        /// </summary>
        private float _columnPosition;

        /// <summary>
        /// The input used for the current <see cref="Layout"/>.
        /// </summary>
        private ScreenPosCanvasLayoutInput _lastInput;

        private void Awake()
        {
            Majdata<ScreenPosCanvasLayoutProvider>.SetAsSingleton(this);
            // Read before any applier changes the scaler; appliers only write in LateUpdate.
            _canvas = GetComponent<Canvas>();
            var canvasScaler = GetComponent<CanvasScaler>();
            _baseReferenceResolution = canvasScaler != null ? canvasScaler.referenceResolution : s_defaultReferenceResolution;
        }

        private void LateUpdate()
        {
            var renderingOptions = MajEnv.SystemSettings?.Rendering;
            if (renderingOptions is null)
            {
                return;
            }
            var fitsScreen = renderingOptions.FitDisplaysToScreen;
            // A song keeps the orientation it was started in.
            DeviceOrientation.Apply(
                fitsScreen ? renderingOptions.ScreenOrientation : ScreenOrientationOption.Portrait,
                fitsScreen && Majdata<GamePlayManager>.Instance != null);
            var screenWidth = Screen.width;
            var screenHeight = Screen.height;
            if (screenWidth <= 0 || screenHeight <= 0)
            {
                return;
            }

            var input = CreateInput(screenWidth, screenHeight, renderingOptions);
            if (HasLayout && input.Equals(_lastInput))
            {
                return;
            }

            var layout = ScreenPosCanvasLayout.Calculate(input);
            _lastInput = input;
            Layout = layout;
            HasLayout = true;
            Version++;
            InputManager.HasSideSpace = layout.Arrangement is ScreenArrangement.Circle or ScreenArrangement.CircleAndColumn;
            if (layout.Arrangement == ScreenArrangement.Cabinet)
            {
                renderingOptions.MainScreenCachedScreenCenterY = layout.ScreenCenterY;
            }
            MajDebug.LogDebug(nameof(ScreenPosCanvasLayoutProvider), $"Layout v{Version}: screen {screenWidth}x{screenHeight}, reference resolution {layout.ReferenceResolution}");
        }

        /// <summary>
        /// Creates the layout input for the current frame.
        /// </summary>
        /// <param name="screenWidth">The screen width in pixels.</param>
        /// <param name="screenHeight">The screen height in pixels.</param>
        /// <param name="renderingOptions">The rendering settings to read.</param>
        /// <returns>The layout input.</returns>
        private ScreenPosCanvasLayoutInput CreateInput(int screenWidth, int screenHeight, RenderingOptions renderingOptions)
        {
            MoveColumn(
                renderingOptions.LandscapeSubDisplay || IsColumnRequired(),
                !HasLayout || screenWidth != _lastInput.ScreenWidth || screenHeight != _lastInput.ScreenHeight);
            var arrangement = renderingOptions.FitDisplaysToScreen
                ? ScreenPosCanvasLayout.SelectArrangement(screenWidth, screenHeight, _columnPosition > 0f)
                : ScreenArrangement.Cabinet;
            var isLandscape = arrangement is ScreenArrangement.Circle or ScreenArrangement.CircleAndColumn;
            return new ScreenPosCanvasLayoutInput(
                screenWidth,
                screenHeight,
                _baseReferenceResolution,
                renderingOptions.MainScreenTransform,
                isLandscape ? renderingOptions.LandscapeMainScreenOffset : renderingOptions.MainScreenOffset,
                isLandscape ? renderingOptions.LandscapeMainScreenScale : renderingOptions.MainScreenScale,
                renderingOptions.SubDisplayOffset,
                renderingOptions.SubDisplayScale,
                arrangement,
                Screen.safeArea,
                arrangement == ScreenArrangement.CircleAndColumn ? Mathf.SmoothStep(0f, 1f, _columnPosition) : 1f);
        }

        /// <summary>
        /// Moves the column in or out, so that the circle does not jump when a scene shows or hides it.
        /// </summary>
        /// <param name="isShown">Whether the column belongs on the screen.</param>
        /// <param name="isImmediate">Whether it moves at once because the screen changed.</param>
        private void MoveColumn(bool isShown, bool isImmediate)
        {
            // A long frame while a scene loads must not skip the movement.
            var step = isImmediate ? 1f : Mathf.Min(Time.unscaledDeltaTime, 1f / 30f) / ColumnMoveDuration;
            _columnPosition = Mathf.MoveTowards(_columnPosition, isShown ? 1f : 0f, step);
        }

        /// <summary>
        /// Gets whether the current scene has information or controls in the sub display that the player needs.
        /// </summary>
        /// <returns><see langword="true"/> for the song list, which opens the search there, and for the result.</returns>
        private static bool IsColumnRequired()
        {
            return SceneSwitcher.CurrentScene is MajScenes.List or MajScenes.Result;
        }
    }
}

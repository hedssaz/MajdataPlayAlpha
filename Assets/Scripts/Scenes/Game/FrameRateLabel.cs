using Cysharp.Text;
using MajdataPlay.Diagnostics;
using MajdataPlay.i18n;
using System;
using TMPro;
using UnityEngine;

#nullable enable
namespace MajdataPlay.Scenes.Game
{
    /// <summary>
    /// Shows the frame rate in the lower right corner of a wide screen, where the display with the usual text is hidden.
    /// </summary>
    internal sealed class FrameRateLabel
    {
        const float REFRESH_SEC = 0.5f;
        const float MARGIN = 14;
        const float MAX_WIDTH = 330;
        const float HEIGHT = 34;
        public const float FONT_SIZE = 24;
        static readonly Color COLOR = new(1, 1, 1, 0.5f);
        static readonly Color32 OUTLINE_COLOR = new(0, 0, 0, 200);

        readonly TextMeshProUGUI _text;
        readonly string _lowPower = "MAJTEXT_FRAME_RATE_LOW_POWER".i18n();
        readonly string _hot = "MAJTEXT_FRAME_RATE_HOT".i18n();
        float _nextRefreshSec;

        /// <summary>Uses a text whose parent is the whole screen.</summary>
        public FrameRateLabel(TextMeshProUGUI text)
        {
            _text = text;
            text.name = "Frame Rate";
            text.color = COLOR;
            text.raycastTarget = false;
            text.outlineWidth = 0.2f;
            text.outlineColor = OUTLINE_COLOR;
            // The outline takes half of its width from the letters.
            text.fontMaterial.SetFloat(ShaderUtilities.ID_FaceDilate, 0.2f);
            var place = text.rectTransform;
            place.anchorMin = place.anchorMax = place.pivot = new Vector2(1, 0);
            place.sizeDelta = new Vector2(MAX_WIDTH, HEIGHT);
            text.enabled = false;
        }

        /// <summary>Checks whether the text would be on the ring, which the player can make larger than the screen.</summary>
        internal static bool CoversRing(Rect safeArea, Rect ring, float pixelsPerUnit)
        {
            var corner = new Vector2(safeArea.xMax - ((MARGIN + MAX_WIDTH) * pixelsPerUnit), safeArea.yMin + ((MARGIN + HEIGHT) * pixelsPerUnit));
            var nearest = new Vector2(Mathf.Max(ring.center.x, corner.x), Mathf.Min(ring.center.y, corner.y));
            return Vector2.Distance(nearest, ring.center) < ring.width / 2;
        }

        /// <summary>Updates the place in every frame and the text twice a second.</summary>
        /// <param name="screenWidth">The screen width in pixels.</param>
        /// <param name="safeArea">The safe area in pixels.</param>
        /// <param name="ring">The area of the main display in pixels, or empty.</param>
        /// <param name="pixelsPerUnit">The scale of the canvas.</param>
        public void Update(int screenWidth, Rect safeArea, Rect ring, float pixelsPerUnit)
        {
            var layout = Majdata<ScreenPosCanvasLayoutProvider>.Instance;
            var frames = Majdata<RuntimeInfoDisplayer>.Instance;
            var isShown = MajEnv.SystemSettings.Rendering.DisplayRuntimeInfo && frames != null &&
                          layout != null && layout.HasLayout && layout.Layout.Arrangement == ScreenArrangement.Circle &&
                          !CoversRing(safeArea, ring, pixelsPerUnit);
            if (_text.enabled != isShown)
            {
                _text.enabled = isShown;
                _nextRefreshSec = 0;
            }
            if (!isShown)
            {
                return;
            }
            var position = new Vector2(safeArea.xMax - screenWidth, safeArea.yMin) / pixelsPerUnit + new Vector2(-MARGIN, MARGIN);
            if (_text.rectTransform.anchoredPosition != position)
            {
                _text.rectTransform.anchoredPosition = position;
            }
            var now = Time.unscaledTime;
            if (now < _nextRefreshSec)
            {
                return;
            }
            _nextRefreshSec = now + REFRESH_SEC;
            SystemLimits.Refresh();
            using var text = ZString.CreateStringBuilder(true);
            text.Append((int)Math.Round(frames!.FrameRates.AverageFPS));
            text.Append(" · 1% ");
            if (frames.FrameRates.TryGetOnePercentLowFPS(out var low))
            {
                text.Append((int)Math.Round(low));
            }
            else
            {
                text.Append("--");
            }
            if (SystemLimits.IsLowPower)
            {
                text.Append(" · ");
                text.Append(_lowPower);
            }
            if (SystemLimits.IsHot)
            {
                text.Append(" · ");
                text.Append(_hot);
            }
            var characters = text.AsArraySegment();
            _text.SetCharArray(characters.Array, characters.Offset, characters.Count);
        }
    }
}

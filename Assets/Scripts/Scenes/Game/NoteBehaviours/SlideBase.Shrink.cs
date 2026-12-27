using System;
using MajdataPlay.Collections;
using UnityEngine;

#nullable enable
namespace MajdataPlay.Scenes.Game.Notes.Behaviours
{
    // Arrows that were traced shrink across their direction and fade, instead of vanishing at once. Only the picture
    // changes. The arrows vanish in their order, so the ones that shrink are always next to each other.
    internal abstract partial class SlideBase
    {
        /// <summary>How long an arrow shrinks, in seconds of the song.</summary>
        const float SHRINK_SEC = 0.15f;

        /// <summary>The song time when each arrow was traced; null when the arrows vanish at once.</summary>
        float[]? _tracedSec;
        /// <summary>The first arrow that is not gone yet.</summary>
        int _shrinkFrom;
        /// <summary>The first arrow that was not traced yet.</summary>
        int _shrinkTo;
        /// <summary>The opacity of the track.</summary>
        float _barAlpha = 1;

        /// <summary>Whether arrows shrink. This goes on for a moment after the end of the slide.</summary>
        internal bool IsShrinking => _shrinkFrom < _shrinkTo;

        private protected override bool HasVisualsAfterEnd => IsShrinking;

        /// <summary>Prepares the shrinking while the song is loaded.</summary>
        protected void InitShrinking()
        {
            if (MajEnv.UserSettings?.Display.SlideShrinkAnimation == true)
            {
                _tracedSec = new float[SlideBarRenderers.Count];
            }
        }

        /// <summary>Lets all arrows before an index shrink that do not yet.</summary>
        void StartShrinking(int endIndex)
        {
            var now = ThisFrameSec;
            for (; _shrinkTo < endIndex; _shrinkTo++)
            {
                _tracedSec![_shrinkTo] = now;
            }
        }

        /// <summary>Follows a guide star that can also go back, so arrows can appear again.</summary>
        /// <param name="endIndex">The first arrow that is shown in full.</param>
        /// <returns>Whether the arrows shrink; false when they vanish at once.</returns>
        protected bool ShrinkBehindGuide(int endIndex)
        {
            if (_tracedSec is null)
            {
                return false;
            }
            for (; _shrinkTo > endIndex; _shrinkTo--)
            {
                var renderer = SlideBarRenderers[_shrinkTo - 1];
                renderer.enabled = !IsSlideNoTrack && _barAlpha > 0;
                renderer.color = new Color(1, 1, 1, _barAlpha);
            }
            _shrinkFrom = Math.Min(_shrinkFrom, _shrinkTo);
            StartShrinking(endIndex);
            return true;
        }

        /// <summary>Draws the arrows that shrink. This comes after the sizes and colors of the chart, which it multiplies.</summary>
        internal void ShrinkBars()
        {
            if (!IsShrinking)
            {
                return;
            }
            // While the song plays again after a pause, what was traced before stays gone.
            var now = GamePause.IsReplaying ? float.PositiveInfinity : ThisFrameSec;
            for (; _shrinkFrom < _shrinkTo && now - _tracedSec![_shrinkFrom] >= SHRINK_SEC; _shrinkFrom++)
            {
                SlideBarRenderers[_shrinkFrom].enabled = false;
                SlideBarRenderers[_shrinkFrom].color = new Color(1, 1, 1, _barAlpha);
            }
            for (var i = _shrinkFrom; i < _shrinkTo; i++)
            {
                var size = Mathf.Clamp01(1 - (now - _tracedSec![i]) / SHRINK_SEC);
                // The arrows of a fan are drawn at an angle, so they shrink to their middle.
                ApplyAlphaScale(SlideBarTransforms[i], this is WifiDrop ? size : 1, size);
                SlideBarRenderers[i].color = new Color(1, 1, 1, _barAlpha * Mathf.Sqrt(size));
            }
        }

        /// <summary>Draws a frame of a slide that has ended while its last arrows shrink.</summary>
        internal void UpdateAfterEnd()
        {
            RestoreAlphaVisualScales();
            ApplyAlphaVisuals();
            ShrinkBars();
        }
    }
}

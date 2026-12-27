#nullable enable
using System.Collections.Generic;
using UnityEngine;

namespace MajdataPlay
{
    /// <summary>
    /// Arranges the 1080x450 sub display of a scene as a column that is as high as the main display.
    /// </summary>
    internal sealed class SubDisplayColumn
    {
        /// <summary>
        /// The parts of the sub displays of all scenes. Parts that a scene does not have are skipped.
        /// </summary>
        private static readonly Part[] s_parts =
        {
            // Every scene
            new("BG", 0f, 0f, 1f, 1080f, 460f, isUpright: true),
            new("OverlayBG", 0f, 0f, 1f, 1080f, 460f, isUpright: true),
            new("RuntimeInfoDisplayer", 0f, -515f, 0.66f),
            // Song list
            new("UserInfo", 0f, 485f, 0.8f),
            new("OnlineScoreRankDisplayer", 0f, 290f, 0.97f),
            new("MajRadar", 0f, -5f, 2.3f),
            new("ChartVisualDisplayer", 0f, -315f, 1f, 450f, 200f),
            new("HINT", 0f, -450f, 1.2f),
            // Game
            // Its wide picture is hidden; the same one of Canvas_Background is behind it.
            new("Static", 0f, 0f, 1f, 1f, 1f),
            new("Static/ChartInfo", 12f, 435f, 0.7f),
            new("Static/ChartAnalyzer", 0f, -420f, 0.42f),
            new("Static/Indicators", 0f, 0f, 1f),
            new("Static/Indicators/Pause", -180f, -270f, 1f),
            new("Dynamic/ObjectRate", 22f, 310f, 1.2f),
            new("Dynamic/JudgmentDetail", 0f, 110f, 1.5f),
            new("Dynamic/FastLateDetail", 0f, -120f, 1.5f),
            new("Dynamic/XXLB Container", 0f, -270f, 1f),
            new("Dynamic/Time", 0f, -366.2f, 0.42f),
            // Result
            new("NoteResult", 0f, 325f, 0.53f, stretch: 1.4f, childScale: 1.7f),
            new("FastLate", 0f, 25f, 1.8f),
            new("NoteDiffGraph", 0f, -200f, 0.59f)
        };

        /// <summary>
        /// The sub display.
        /// </summary>
        private readonly RectTransform _root;

        /// <summary>
        /// The moved objects with their original positions, sizes and scales.
        /// </summary>
        private readonly List<(RectTransform Transform, Vector2 Position, Vector2 Size, Vector3 Scale)> _originals = new();

        /// <summary>
        /// Arranges a sub display as a column.
        /// </summary>
        /// <param name="root">The sub display.</param>
        internal SubDisplayColumn(RectTransform root)
        {
            _root = root;
            _originals.Add((root, root.anchoredPosition, root.sizeDelta, root.localScale));
            root.sizeDelta = ScreenPosCanvasLayout.ColumnSize;
            foreach (var part in s_parts)
            {
                if (root.Find(part.Path) is not RectTransform transform)
                {
                    continue;
                }
                _originals.Add((transform, transform.anchoredPosition, transform.sizeDelta, transform.localScale));
                if (part.Size != Vector2.zero)
                {
                    transform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, part.Size.x);
                    transform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, part.Size.y);
                }
                transform.localScale = new Vector3(part.Scale, part.Scale * part.Stretch, 1f);
                if (part.IsUpright)
                {
                    transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                }
                transform.localPosition = new Vector3(part.Position.x, part.Position.y, transform.localPosition.z);
                if (part.ChildScale == 1f && part.Stretch == 1f)
                {
                    continue;
                }
                foreach (RectTransform child in transform)
                {
                    _originals.Add((child, child.anchoredPosition, child.sizeDelta, child.localScale));
                    child.localScale = Vector3.Scale(child.localScale, new Vector3(part.ChildScale, part.ChildScale / part.Stretch, 1f));
                }
            }
        }

        /// <summary>
        /// Restores the 1080x450 arrangement. The position and scale of the sub display itself are left to the layout.
        /// </summary>
        internal void Restore()
        {
            foreach (var (transform, position, size, scale) in _originals)
            {
                if (transform == null)
                {
                    continue;
                }
                transform.sizeDelta = size;
                if (transform != _root)
                {
                    transform.localScale = scale;
                    transform.localRotation = Quaternion.identity;
                    transform.anchoredPosition = position;
                }
            }
        }

        /// <summary>
        /// The place of one object in the column, relative to its center.
        /// </summary>
        private readonly struct Part
        {
            /// <summary>
            /// The path of the object below the sub display.
            /// </summary>
            public readonly string Path;

            /// <summary>
            /// The position of its pivot.
            /// </summary>
            public readonly Vector2 Position;

            /// <summary>
            /// Its uniform scale.
            /// </summary>
            public readonly float Scale;

            /// <summary>
            /// Its size before scaling, or zero to keep the size.
            /// </summary>
            public readonly Vector2 Size;

            /// <summary>
            /// Whether it is turned by 90 degrees, so that a wide picture fills the column without distortion.
            /// </summary>
            public readonly bool IsUpright;

            /// <summary>
            /// The additional scale of its children, which are not stretched.
            /// </summary>
            public readonly float ChildScale;

            /// <summary>
            /// How much higher its picture is drawn, which uses the height of the column.
            /// </summary>
            public readonly float Stretch;

            /// <summary>
            /// Initializes a new instance of the <see cref="Part"/> struct.
            /// </summary>
            /// <param name="path">The path of the object below the sub display.</param>
            /// <param name="x">The horizontal position of its pivot.</param>
            /// <param name="y">The vertical position of its pivot.</param>
            /// <param name="scale">Its uniform scale.</param>
            /// <param name="width">Its width before scaling, or zero to keep the size.</param>
            /// <param name="height">Its height before scaling, or zero to keep the size.</param>
            /// <param name="isUpright">Whether it is turned by 90 degrees.</param>
            /// <param name="childScale">The additional scale of its children.</param>
            /// <param name="stretch">How much higher its picture is drawn.</param>
            public Part(string path, float x, float y, float scale, float width = 0f, float height = 0f,
                        bool isUpright = false, float childScale = 1f, float stretch = 1f)
            {
                Path = path;
                Position = new Vector2(x, y);
                Scale = scale;
                Size = new Vector2(width, height);
                IsUpright = isUpright;
                ChildScale = childScale;
                Stretch = stretch;
            }
        }
    }
}

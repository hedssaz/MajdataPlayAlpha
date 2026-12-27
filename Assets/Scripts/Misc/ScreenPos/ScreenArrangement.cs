#nullable enable
namespace MajdataPlay
{
    /// <summary>
    /// Specifies where the main display (the circle) and the sub display (the information panel) are on the screen.
    /// </summary>
    public enum ScreenArrangement
    {
        /// <summary>
        /// The 1080x1920 layout of the arcade cabinet: the panel above the circle with a gap between them.
        /// </summary>
        Cabinet,

        /// <summary>
        /// The panel directly above the circle, both as large as the screen allows. For portrait screens shorter than 16:9.
        /// </summary>
        Stacked,

        /// <summary>
        /// The circle alone, centered and as high as the screen.
        /// </summary>
        Circle,

        /// <summary>
        /// The circle as high as the screen with the panel as a column to its right.
        /// </summary>
        CircleAndColumn
    }
}

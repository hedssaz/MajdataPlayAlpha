#nullable enable
using System;
using MajdataPlay;
using UnityEngine;

/// <summary>
/// Validates the screen position canvas layout calculated for GlobalCanvas and applied to every scene canvas.
/// </summary>
internal static class Program
{
    /// <summary>
    /// The tolerance used when comparing layout values.
    /// </summary>
    const float Tolerance = 0.01f;

    /// <summary>
    /// The reference resolution of CanvasTemplate.
    /// </summary>
    static readonly Vector2 s_referenceResolution = new Vector2(1080f, 1920f);

    /// <summary>
    /// The number of assertions that have passed.
    /// </summary>
    static int s_assertions;

    /// <summary>
    /// Runs every validation and prints a summary line.
    /// </summary>
    /// <returns>0 when every check passes.</returns>
    /// <exception cref="InvalidOperationException">Thrown when a check fails.</exception>
    static int Main()
    {
        VerifyDisabledTransformMatchesTemplate();
        VerifyDefaultTransformMatchesTemplate();
        VerifyMainScaleAnchorsAtScreenCenter();
        VerifyTallScreenCoversGaps();
        VerifyWideScreenKeepsVerticalLayout();
        VerifySubDisplayTransform();
        VerifyCollapsedCovers();
        VerifyNonPositiveMainScaleIsIgnored();
        VerifyAnchoredPositionConversion();
        VerifyCoverPivotPosition();
        VerifyInputEquality();
        VerifyArrangementSelection();
        VerifyStacked();
        VerifyLandscape();
        s_assertions += CornerUpdaterValidation.Run();
        Console.WriteLine($"SCREEN_POS_LAYOUT_VALIDATION_PASSED ({s_assertions} assertions)");
        return 0;
    }

    /// <summary>
    /// Screens of 16:9 and taller keep the cabinet layout; shorter ones stack the displays or place them side by side.
    /// </summary>
    static void VerifyArrangementSelection()
    {
        Check(ScreenPosCanvasLayout.SelectArrangement(1080, 1920, true) == ScreenArrangement.Cabinet, "selection: 16:9 portrait");
        Check(ScreenPosCanvasLayout.SelectArrangement(1206, 2622, true) == ScreenArrangement.Cabinet, "selection: phone in portrait");
        Check(ScreenPosCanvasLayout.SelectArrangement(1640, 2360, true) == ScreenArrangement.Stacked, "selection: tablet in portrait");
        Check(ScreenPosCanvasLayout.SelectArrangement(1000, 1000, true) == ScreenArrangement.Stacked, "selection: square window");
        Check(ScreenPosCanvasLayout.SelectArrangement(2360, 1640, false) == ScreenArrangement.Circle, "selection: tablet in landscape");
        Check(ScreenPosCanvasLayout.SelectArrangement(2622, 1206, true) == ScreenArrangement.CircleAndColumn, "selection: phone in landscape with the column");
    }

    /// <summary>
    /// On a short portrait screen both displays take the full width as far as the height allows, without overlapping.
    /// </summary>
    static void VerifyStacked()
    {
        var air = Arrange(1640, 2360, ScreenArrangement.Stacked, new Rect(0f, 40f, 1640f, 2320f));
        CheckFloat(1640f / air.CanvasSize.x, 1640f / 1080f, "stacked iPad Air: full width");
        CheckFloat(air.SubDisplayPosition.y + 225f, air.CanvasSize.y, "stacked iPad Air: sub display at the top");
        CheckFloat(air.SubDisplayPosition.y - 225f - (air.MainDisplayPosition.y + 540f), 8f, "stacked iPad Air: gap");
        CheckFloat(air.MainDisplayPosition.y - 540f, air.CanvasSize.y - 1538f, "stacked iPad Air: the rest is below the circle");
        CheckFloat(air.SubDisplayScale, 1f, "stacked iPad Air: sub display scale");

        var pro = Arrange(2048, 2732, ScreenArrangement.Stacked, new Rect(0f, 40f, 2048f, 2692f));
        CheckFloat(pro.CanvasSize.y, 1538f, "stacked 4:3: the height limits the scale");
        CheckFloat(pro.MainDisplayPosition.y, 540f, "stacked 4:3: circle at the bottom");

        var tall = Arrange(1080, 1800, ScreenArrangement.Stacked, new Rect(0f, 40f, 1080f, 1760f));
        CheckFloat(tall.MainDisplayPosition.y, 580f, "stacked 5:3: circle above the safe area edge");

        var moved = ScreenPosCanvasLayout.Calculate(new ScreenPosCanvasLayoutInput(1640, 2360, s_referenceResolution, true, 0.9f, 1f, -0.5f, 0.8f, ScreenArrangement.Stacked));
        CheckFloat(moved.MainDisplayPosition.y, 567f, "stacked: main offset");
        CheckFloat(moved.SubDisplayPosition.y, moved.CanvasSize.y - 275f, "stacked: sub offset");
    }

    /// <summary>
    /// On a wide screen the circle takes the whole height. The column fits between it and the safe area edge.
    /// </summary>
    static void VerifyLandscape()
    {
        var alone = Arrange(2360, 1640, ScreenArrangement.Circle, new Rect(0f, 40f, 2360f, 1600f));
        CheckFloat(alone.CanvasSize.y, 1080f, "circle: full height");
        CheckVector(alone.MainDisplayPosition, 0f, 540f, "circle: centered");
        Check(alone.SubDisplayPosition.x - 540f > alone.CanvasSize.x / 2f, "circle: sub display outside the screen");

        VerifyColumn(2360, 1640, new Rect(0f, 40f, 2360f, 1600f), 0.999f);
        VerifyColumn(2732, 2048, new Rect(0f, 40f, 2732f, 2008f), 0.75f);
        VerifyColumn(2266, 1488, default, 1f);
        VerifyColumn(2622, 1206, new Rect(186f, 63f, 2250f, 1143f), 0.99f);
        VerifyColumn(1200, 1000, default, 0.4f);

        var scaled = ScreenPosCanvasLayout.Calculate(new ScreenPosCanvasLayoutInput(1440, 1080, s_referenceResolution, true, 0.25f, 0.5f, 0f, 1f, ScreenArrangement.Circle));
        CheckVector(scaled.CanvasSize, 2880f, 2160f, "circle: half scale doubles the canvas");
        CheckVector(scaled.MainDisplayPosition, 270f, 1080f, "circle: scale keeps the center and the offset moves it sideways");
        CheckFloat(scaled.SubCoverBottom.height, 540f, "circle: the space below is covered");
    }

    /// <summary>
    /// Checks the layout with a column on one screen.
    /// </summary>
    /// <param name="width">The screen width in pixels.</param>
    /// <param name="height">The screen height in pixels.</param>
    /// <param name="safeArea">The safe area in pixels.</param>
    /// <param name="minScale">The smallest acceptable scale of the column.</param>
    static void VerifyColumn(int width, int height, Rect safeArea, float minScale)
    {
        var name = $"column {width}x{height}";
        var layout = Arrange(width, height, ScreenArrangement.CircleAndColumn, safeArea);
        var pixels = height / 1080f;
        var safeLeft = (safeArea.width > 0f ? safeArea.xMin : 0f) - (width / 2f);
        var safeRight = (safeArea.width > 0f ? safeArea.xMax : width) - (width / 2f);
        var halfColumn = 230f * layout.SubDisplayScale;
        CheckFloat(layout.CanvasSize.y, 1080f, name + ": circle height");
        Check((layout.MainDisplayPosition.x - 540f) * pixels > safeLeft - 0.1f, name + ": circle inside the safe area");
        Check(layout.MainDisplayPosition.x < 0.01f, name + ": circle not right of the center");
        Check(layout.SubDisplayPosition.x - halfColumn >= layout.MainDisplayPosition.x + 540f + 13.9f, name + ": column beside the circle");
        Check((layout.SubDisplayPosition.x + halfColumn) * pixels < safeRight + 0.1f, name + ": column inside the safe area");
        Check(layout.SubDisplayScale >= minScale && layout.SubDisplayScale <= 1f, name + $": column scale {layout.SubDisplayScale}");
    }

    /// <summary>
    /// Calculates an arrangement with default settings.
    /// </summary>
    /// <param name="width">The screen width in pixels.</param>
    /// <param name="height">The screen height in pixels.</param>
    /// <param name="arrangement">The arrangement.</param>
    /// <param name="safeArea">The safe area in pixels.</param>
    /// <returns>The layout.</returns>
    static ScreenPosCanvasLayout Arrange(int width, int height, ScreenArrangement arrangement, Rect safeArea)
    {
        var isStacked = arrangement == ScreenArrangement.Stacked;
        return ScreenPosCanvasLayout.Calculate(new ScreenPosCanvasLayoutInput(width, height, s_referenceResolution, true,
            isStacked ? 1f : 0f, 1f, 0f, 1f, arrangement, safeArea));
    }

    /// <summary>
    /// A disabled transform reproduces the positions serialized in CanvasTemplate.
    /// </summary>
    static void VerifyDisabledTransformMatchesTemplate()
    {
        var layout = Calculate(1080, 1920, false, 0f, 2f, 3f, 4f);
        CheckVector(layout.ReferenceResolution, 1080f, 1920f, "disabled: reference resolution is unchanged");
        CheckVector(layout.CanvasSize, 1080f, 1920f, "disabled: canvas size");
        CheckFloat(layout.ScreenCenterY, 960f, "disabled: screen center");
        CheckVector(layout.MainDisplayPosition, 0f, 540f, "disabled: Main_Display at its template position");
        CheckVector(layout.SubDisplayPosition, 0f, 1695f, "disabled: Sub_Display at 735 above the canvas center");
        CheckFloat(layout.SubDisplayScale, 1f, "disabled: Sub_Display scale ignores settings");
        // Sub_Cover in CanvasTemplate: anchoredPosition.y 1275, height 390, width 1080.
        CheckRect(layout.SubCover, -540f, 1080f, 1080f, 390f, "disabled: Sub_Cover matches the template");
        CheckRect(layout.SubCoverBottom, -540f, 0f, 1080f, 0f, "disabled: Sub_Cover_Bottom matches the template");
        CheckRect(layout.SubCoverTop, -540f, 1920f, 1080f, 0f, "disabled: Sub_Cover_Top is empty on a 9:16 screen");
    }

    /// <summary>
    /// The default enabled settings produce the same layout as the template.
    /// </summary>
    static void VerifyDefaultTransformMatchesTemplate()
    {
        var layout = Calculate(1080, 1920, true, 1f, 1f, 0f, 1f);
        CheckVector(layout.ReferenceResolution, 1080f, 1920f, "default: reference resolution");
        CheckVector(layout.MainDisplayPosition, 0f, 540f, "default: offset 1 places Main_Display at 540");
        CheckVector(layout.SubDisplayPosition, 0f, 1695f, "default: Sub_Display position");
        CheckRect(layout.SubCover, -540f, 1080f, 1080f, 390f, "default: Sub_Cover");
    }

    /// <summary>
    /// Scaling the main display keeps its distance to the screen center proportional.
    /// </summary>
    static void VerifyMainScaleAnchorsAtScreenCenter()
    {
        var layout = Calculate(1080, 1920, true, 1f, 0.5f, 0f, 1f);
        CheckVector(layout.ReferenceResolution, 2160f, 3840f, "scale 0.5: reference resolution doubles");
        CheckVector(layout.CanvasSize, 2160f, 3840f, "scale 0.5: canvas size doubles");
        CheckVector(layout.MainDisplayPosition, 0f, 1500f, "scale 0.5: Main_Display position");
        // On screen the canvas is drawn at half size: 1500 * 0.5 = 960 - (960 - 540) * 0.5.
        CheckFloat(layout.MainDisplayPosition.y * 0.5f, 960f - (420f * 0.5f), "scale 0.5: Main_Display keeps its distance to the screen center");
        CheckVector(layout.SubDisplayPosition, 0f, 2655f, "scale 0.5: Sub_Display follows the canvas center");
        CheckRect(layout.SubCover, -540f, 2040f, 1080f, 390f, "scale 0.5: Sub_Cover");
        CheckRect(layout.SubCoverBottom, -540f, 0f, 1080f, 960f, "scale 0.5: Sub_Cover_Bottom");
        CheckRect(layout.SubCoverTop, -540f, 2880f, 1080f, 960f, "scale 0.5: Sub_Cover_Top");
    }

    /// <summary>
    /// On screens taller than 9:16 the covers fill the extra height around the displays.
    /// </summary>
    static void VerifyTallScreenCoversGaps()
    {
        var layout = Calculate(1080, 2400, false, 0f, 1f, 0f, 1f);
        CheckVector(layout.CanvasSize, 1080f, 2400f, "tall: canvas size");
        CheckFloat(layout.ScreenCenterY, 1200f, "tall: screen center");
        CheckVector(layout.SubDisplayPosition, 0f, 1935f, "tall: Sub_Display follows the canvas center");
        CheckRect(layout.SubCover, -540f, 1080f, 1080f, 630f, "tall: Sub_Cover reaches the Sub_Display");
        CheckRect(layout.SubCoverTop, -540f, 2160f, 1080f, 240f, "tall: Sub_Cover_Top fills the top gap");
    }

    /// <summary>
    /// On wide screens the expand mode keeps the vertical layout and widens the canvas.
    /// </summary>
    static void VerifyWideScreenKeepsVerticalLayout()
    {
        var layout = Calculate(1920, 1080, true, 1f, 1f, 0f, 1f);
        CheckVector(layout.CanvasSize, 1920f / 0.5625f, 1920f, "wide: canvas size");
        CheckVector(layout.MainDisplayPosition, 0f, 540f, "wide: Main_Display position");
        CheckRect(layout.SubCover, -540f, 1080f, 1080f, 390f, "wide: covers keep the main display width");
    }

    /// <summary>
    /// The sub display offset and scale move and resize the sub display and its covers.
    /// </summary>
    static void VerifySubDisplayTransform()
    {
        var layout = Calculate(1080, 1920, true, 1f, 1f, 1f, 0.8f);
        CheckVector(layout.SubDisplayPosition, 0f, 1795f, "sub: offset 1 moves Sub_Display by 100");
        CheckFloat(layout.SubDisplayScale, 0.8f, "sub: scale is forwarded");
        CheckRect(layout.SubCover, -540f, 1080f, 1080f, 535f, "sub: Sub_Cover ends at the scaled Sub_Display");
        CheckRect(layout.SubCoverTop, -540f, 1975f, 1080f, 0f, "sub: Sub_Cover_Top collapses when Sub_Display leaves the canvas");
    }

    /// <summary>
    /// Covers never get a negative size.
    /// </summary>
    static void VerifyCollapsedCovers()
    {
        var layout = Calculate(1080, 1920, true, 3f, 1f, -10f, 1f);
        CheckVector(layout.MainDisplayPosition, 0f, 0f, "collapsed: offset 3 moves Main_Display to the bottom edge");
        CheckRect(layout.SubCoverBottom, -540f, 0f, 1080f, 0f, "collapsed: Sub_Cover_Bottom is empty below the canvas");
        CheckRect(layout.SubCover, -540f, 540f, 1080f, 0f, "collapsed: Sub_Cover is empty when the displays overlap");
    }

    /// <summary>
    /// A non-positive main display scale behaves like no scale.
    /// </summary>
    static void VerifyNonPositiveMainScaleIsIgnored()
    {
        var layout = Calculate(1080, 1920, true, 0.5f, 0f, 0f, 1f);
        CheckVector(layout.ReferenceResolution, 1080f, 1920f, "scale 0: reference resolution is unchanged");
        CheckVector(layout.MainDisplayPosition, 0f, 675f, "scale 0: only the offset is applied");
    }

    /// <summary>
    /// Layout positions convert to anchored positions for the anchors used by CanvasTemplate and for stretched anchors.
    /// </summary>
    static void VerifyAnchoredPositionConversion()
    {
        var canvasSize = new Vector2(1080f, 1920f);
        var half = new Vector2(0.5f, 0.5f);
        var bottomCenter = new Vector2(0.5f, 0f);
        var bottomLeft = new Vector2(0f, 0f);
        var topRight = new Vector2(1f, 1f);

        var main = ScreenPosCanvasLayout.ToAnchoredPosition(new Vector2(0f, 540f), bottomCenter, bottomCenter, half, canvasSize);
        CheckVector(main, 0f, 540f, "anchors: bottom-center anchors keep the layout position");

        var sub = ScreenPosCanvasLayout.ToAnchoredPosition(new Vector2(0f, 1695f), half, half, half, canvasSize);
        CheckVector(sub, 0f, 735f, "anchors: center anchors are relative to the canvas center");

        var stretched = ScreenPosCanvasLayout.ToAnchoredPosition(new Vector2(0f, 1695f), bottomLeft, topRight, half, canvasSize);
        CheckVector(stretched, 0f, 735f, "anchors: stretched anchors use the pivot-interpolated reference");

        var corner = ScreenPosCanvasLayout.ToAnchoredPosition(new Vector2(-540f, 0f), bottomLeft, bottomLeft, bottomLeft, canvasSize);
        CheckVector(corner, 0f, 0f, "anchors: bottom-left anchors are relative to the canvas corner");
    }

    /// <summary>
    /// The cover pivot position respects the pivot and mirrors it for negative scales.
    /// </summary>
    static void VerifyCoverPivotPosition()
    {
        var area = Rect.MinMaxRect(-540f, 1080f, 540f, 1470f);
        var centered = ScreenPosCanvasLayout.GetCoverPivotPosition(area, new Vector2(0.5f, 0.5f), new Vector2(1f, 1f));
        CheckVector(centered, 0f, 1275f, "cover: centered pivot is the area center");

        var mirrored = ScreenPosCanvasLayout.GetCoverPivotPosition(area, new Vector2(0.25f, 0f), new Vector2(-1f, 1f));
        CheckVector(mirrored, 270f, 1080f, "cover: negative x scale mirrors the pivot");
    }

    /// <summary>
    /// Inputs compare by value so the provider only recalculates on change.
    /// </summary>
    static void VerifyInputEquality()
    {
        var a = CreateInput(1080, 1920, true, 1f, 1f, 0f, 1f);
        var b = CreateInput(1080, 1920, true, 1f, 1f, 0f, 1f);
        var c = CreateInput(1080, 1920, true, 1f, 1f, 0f, 0.9f);
        var d = CreateInput(1080, 2400, true, 1f, 1f, 0f, 1f);
        Check(a.Equals(b) && a.GetHashCode() == b.GetHashCode(), "input: identical inputs are equal");
        Check(!a.Equals(c), "input: a changed sub display scale is detected");
        Check(!a.Equals(d), "input: a changed screen size is detected");
        Check(!a.Equals((object)"other"), "input: other types are not equal");
    }

    /// <summary>
    /// Calculates a layout for the CanvasTemplate reference resolution.
    /// </summary>
    /// <param name="screenWidth">The screen width in pixels.</param>
    /// <param name="screenHeight">The screen height in pixels.</param>
    /// <param name="isTransformEnabled">Whether the display transform is enabled.</param>
    /// <param name="mainOffset">The main display offset.</param>
    /// <param name="mainScale">The main display scale.</param>
    /// <param name="subOffset">The sub display offset.</param>
    /// <param name="subScale">The sub display scale.</param>
    /// <returns>The calculated layout.</returns>
    static ScreenPosCanvasLayout Calculate(int screenWidth,
                                           int screenHeight,
                                           bool isTransformEnabled,
                                           float mainOffset,
                                           float mainScale,
                                           float subOffset,
                                           float subScale)
    {
        var input = CreateInput(screenWidth, screenHeight, isTransformEnabled, mainOffset, mainScale, subOffset, subScale);
        return ScreenPosCanvasLayout.Calculate(input);
    }

    /// <summary>
    /// Creates a layout input for the CanvasTemplate reference resolution.
    /// </summary>
    /// <param name="screenWidth">The screen width in pixels.</param>
    /// <param name="screenHeight">The screen height in pixels.</param>
    /// <param name="isTransformEnabled">Whether the display transform is enabled.</param>
    /// <param name="mainOffset">The main display offset.</param>
    /// <param name="mainScale">The main display scale.</param>
    /// <param name="subOffset">The sub display offset.</param>
    /// <param name="subScale">The sub display scale.</param>
    /// <returns>The layout input.</returns>
    static ScreenPosCanvasLayoutInput CreateInput(int screenWidth,
                                                  int screenHeight,
                                                  bool isTransformEnabled,
                                                  float mainOffset,
                                                  float mainScale,
                                                  float subOffset,
                                                  float subScale)
    {
        return new ScreenPosCanvasLayoutInput(
            screenWidth,
            screenHeight,
            s_referenceResolution,
            isTransformEnabled,
            mainOffset,
            mainScale,
            subOffset,
            subScale);
    }

    /// <summary>
    /// Fails when a condition is false.
    /// </summary>
    /// <param name="condition">The condition that must hold.</param>
    /// <param name="message">The description of the check.</param>
    /// <exception cref="InvalidOperationException">Thrown when <paramref name="condition"/> is false.</exception>
    static void Check(bool condition, string message)
    {
        s_assertions++;
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    /// <summary>
    /// Fails when a value differs from the expected value.
    /// </summary>
    /// <param name="actual">The actual value.</param>
    /// <param name="expected">The expected value.</param>
    /// <param name="message">The description of the check.</param>
    /// <exception cref="InvalidOperationException">Thrown when the values differ.</exception>
    static void CheckFloat(float actual, float expected, string message)
    {
        Check(MathF.Abs(actual - expected) <= Tolerance, $"{message}: expected {expected}, got {actual}");
    }

    /// <summary>
    /// Fails when a vector differs from the expected components.
    /// </summary>
    /// <param name="actual">The actual vector.</param>
    /// <param name="x">The expected x component.</param>
    /// <param name="y">The expected y component.</param>
    /// <param name="message">The description of the check.</param>
    /// <exception cref="InvalidOperationException">Thrown when a component differs.</exception>
    static void CheckVector(Vector2 actual, float x, float y, string message)
    {
        var matches = MathF.Abs(actual.x - x) <= Tolerance && MathF.Abs(actual.y - y) <= Tolerance;
        Check(matches, $"{message}: expected ({x}, {y}), got {actual}");
    }

    /// <summary>
    /// Fails when a rectangle differs from the expected edges and size.
    /// </summary>
    /// <param name="actual">The actual rectangle.</param>
    /// <param name="x">The expected left edge.</param>
    /// <param name="y">The expected bottom edge.</param>
    /// <param name="width">The expected width.</param>
    /// <param name="height">The expected height.</param>
    /// <param name="message">The description of the check.</param>
    /// <exception cref="InvalidOperationException">Thrown when a value differs.</exception>
    static void CheckRect(Rect actual, float x, float y, float width, float height, string message)
    {
        var matches = MathF.Abs(actual.xMin - x) <= Tolerance &&
                      MathF.Abs(actual.yMin - y) <= Tolerance &&
                      MathF.Abs(actual.width - width) <= Tolerance &&
                      MathF.Abs(actual.height - height) <= Tolerance;
        Check(matches, $"{message}: expected (x:{x}, y:{y}, width:{width}, height:{height}), got {actual}");
    }
}

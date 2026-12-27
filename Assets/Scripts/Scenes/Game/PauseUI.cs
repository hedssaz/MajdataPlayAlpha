using MajdataPlay.Alpha;
using MajdataPlay.Databases;
using MajdataPlay.IO;
using MajdataPlay.Settings;
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;
#nullable enable
namespace MajdataPlay.Scenes.Game
{
    /// <summary>
    /// Shows the pause button, the pause menu and the countdown, and reads the touches on them.
    /// </summary>
    /// <remarks>
    /// On a wide screen the button is in the top left corner. A tall screen has the sub display there, so the button is in
    /// the free space of the sub display above the mascot, far from the ring.
    /// </remarks>
    internal sealed class PauseUI : MonoBehaviour
    {
        /// <summary>The width or height, whichever is smaller, of the screen in units of the canvas.</summary>
        const float SCREEN_UNITS = 1080;
        const float BUTTON_SIZE = 100;
        const float BUTTON_MIN_CENTIMETER = 0.9f;
        const float BUTTON_MARGIN = 22;
        /// <summary>A wide screen has free space beside the ring.</summary>
        const float WIDE_SCREEN_ASPECT = 1.2f;
        /// <summary>The size of the sub display in the units of its canvas.</summary>
        const float SUB_DISPLAY_WIDTH = 1080, SUB_DISPLAY_HEIGHT = 450;
        /// <summary>The center and size of the button on the sub display, from its lower left corner.</summary>
        const float SUB_DISPLAY_BUTTON_X = 738, SUB_DISPLAY_BUTTON_Y = 379, SUB_DISPLAY_BUTTON_SIZE = 84;

        /// <summary>The size of the main display in the units of its canvas.</summary>
        const float MAIN_DISPLAY_SIZE = 1080;
        /// <summary>
        /// The notice in the upper left corner of the frame around the ring (1080Circle_Rev.png): its text, and the picture
        /// below it. Both areas are outside the ring.
        /// </summary>
        static readonly Rect[] NOTICE_AREAS = { new(0, 0, 330, 38), new(0, 38, 62, 72) };

        const float HOLD_SEC = 0.6f;
        const float DOUBLE_TAP_SEC = 0.4f;

        const float MENU_WIDTH = 620;
        const float MENU_ROW_HEIGHT = 104;
        const float MENU_ROW_GAP = 18;

        static readonly Color PANEL_COLOR = new(0.10f, 0.11f, 0.16f, 0.96f);
        static readonly Color ROW_COLOR = new(1, 1, 1, 0.10f);
        static readonly Color ACCENT_COLOR = new(0.36f, 0.66f, 1f, 1f);
        static readonly Color PRESSED_COLOR = new(1, 1, 1, 0.28f);
        static readonly Color NOTE_COLOR = new(1, 1, 1, 0.62f);

        GamePlayManager _game = null!;
        GameOptions _options = null!;

        Canvas _canvas = null!;
        RectTransform _root = null!;
        RectTransform _button = null!;
        Image _progress = null!;
        TextMeshProUGUI _countdown = null!;
        FrameRateLabel _frameRate = null!;
        /// <summary>Hides the notice of the frame where the button is in the same place.</summary>
        RectTransform _noticeCover = null!;
        RectTransform? _menu;
        RectTransform? _menuPanel;
        /// <summary>The sub display with the information about the play.</summary>
        RectTransform? _subDisplay;
        RectTransform? _mainDisplay;
        readonly Vector3[] _corners = new Vector3[4];
        readonly List<MenuButton> _menuButtons = new();
        readonly List<UnityEngine.Object> _ownedAssets = new();
        Sprite _circle = null!, _ring = null!, _rounded = null!;

        int? _pointerOnButton;
        float _pressedSec;
        float _lastTapSec = float.NegativeInfinity;

        /// <summary>Gets where the button is, in pixels. Empty while it is hidden.</summary>
        internal Rect ButtonArea { get; private set; }

        sealed class MenuButton
        {
            internal RectTransform Transform = null!;
            internal Image Background = null!;
            internal Color Color;
            internal Action OnClick = null!;
            internal int? Pointer;
        }

        internal void Init(GamePlayManager game, GameOptions options)
        {
            _game = game;
            _options = options;

            _circle = CreateSprite(64, (x, y) => 31 - MathF.Sqrt(x * x + y * y));
            _ring = CreateSprite(128, (x, y) =>
            {
                var radius = MathF.Sqrt(x * x + y * y);
                return MathF.Min(63 - radius, radius - 54);
            });
            _rounded = CreateSprite(64, (x, y) =>
            {
                const float corner = 20;
                var dx = MathF.Max(MathF.Abs(x) - (31 - corner), 0);
                var dy = MathF.Max(MathF.Abs(y) - (31 - corner), 0);
                return corner - MathF.Sqrt(dx * dx + dy * dy);
            }, border: 24);

            var canvasObject = new GameObject("Pause", typeof(RectTransform), typeof(Canvas));
            canvasObject.transform.SetParent(transform, false);
            _canvas = canvasObject.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            // Above the captions of charts.
            _canvas.sortingOrder = 32765;
            _root = (RectTransform)canvasObject.transform;

            foreach (var canvas in FindObjectsByType<ScreenPosCanvasLayoutApplier>(FindObjectsSortMode.None))
            {
                if (canvas.transform.Find("Sub_Display") is RectTransform display && display.Find("Dynamic") != null)
                {
                    _subDisplay = display;
                }
            }

            _mainDisplay = AlphaScreenRenderFeature.FindMainDisplay();

            _frameRate = new FrameRateLabel(CreateText(_root, string.Empty, FrameRateLabel.FONT_SIZE, TextAlignmentOptions.BottomRight));
            CreateNoticeCover();
            CreateButton();
            _countdown = CreateText(_root, string.Empty, 260, TextAlignmentOptions.Center);
            _countdown.fontStyle = FontStyles.Bold;
            _countdown.outlineWidth = 0.2f;
            _countdown.outlineColor = Color.black;
            Place(_countdown.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(400, 400));
            UpdateLayout();
            ShowButton();
        }

        void OnDestroy()
        {
            InputManager.GameplayExcludedArea = default;
            foreach (var asset in _ownedAssets)
            {
                Destroy(asset);
            }
        }

        #region States

        /// <summary>Shows the pause button only.</summary>
        internal void ShowButton()
        {
            CloseMenu();
            _countdown.gameObject.SetActive(false);
            _button.gameObject.SetActive(_options.PauseButton);
            ResetPress();
            UpdateLayout();
        }

        /// <summary>Shows the menu.</summary>
        internal void ShowMenu()
        {
            _button.gameObject.SetActive(false);
            _countdown.gameObject.SetActive(false);

            var menu = OpenMenu(MENU_WIDTH, "MAJTEXT_PAUSE_TITLE".i18n());
            AddRow(menu, "MAJTEXT_PAUSE_RESUME".i18n(), _game.Resume, isMain: true);
            AddRow(menu, "MAJTEXT_PAUSE_RETRY".i18n(), _game.RetryFromPause);
            AddRow(menu, "MAJTEXT_PAUSE_EXIT".i18n(), _game.ExitFromPause);
            FinishMenu(menu, "MAJTEXT_PAUSE_SCORE_NOTE".i18n());
        }

        /// <summary>Shows the remaining count before the play continues.</summary>
        internal void ShowCountdown(int count)
        {
            CloseMenu();
            _countdown.gameObject.SetActive(true);
            _countdown.text = count.ToString();
            _button.gameObject.SetActive(_options.PauseButton);
            UpdateLayout();
        }

        /// <summary>Shows that the song runs but nothing is judged yet.</summary>
        internal void ShowReplay()
        {
            _countdown.gameObject.SetActive(false);
        }

        /// <summary>Hides everything because the play is given up.</summary>
        internal void Hide()
        {
            CloseMenu();
            _countdown.gameObject.SetActive(false);
            _button.gameObject.SetActive(false);
            UpdateLayout();
        }

        #endregion

        #region Input

        /// <summary>Reads the pointers. The game calls it every frame after the input was updated.</summary>
        internal void OnUpdate()
        {
            UpdateLayout();
            var touches = Touch.activeTouches;
            for (var i = 0; i < touches.Count; i++)
            {
                var touch = touches[i];
                if (touch.valid)
                {
                    if (touch.phase == UnityEngine.InputSystem.TouchPhase.Canceled)
                    {
                        CancelPointer(touch.touchId);
                        continue;
                    }
                    UpdatePointer(touch.touchId, touch.screenPosition, touch.began, touch.ended);
                }
            }
            var mouse = Mouse.current;
            if (mouse != null && touches.Count == 0)
            {
                var button = mouse.leftButton;
                if (button.isPressed || button.wasReleasedThisFrame)
                {
                    UpdatePointer(int.MinValue, mouse.position.value, button.wasPressedThisFrame, button.wasReleasedThisFrame);
                }
            }
            UpdateHold();
        }

        /// <summary>Forgets a touch that the system took over.</summary>
        void CancelPointer(int id)
        {
            if (_pointerOnButton == id)
            {
                ResetPress();
            }
            foreach (var button in _menuButtons)
            {
                if (button.Pointer == id)
                {
                    button.Pointer = null;
                    button.Background.color = button.Color;
                }
            }
        }

        void UpdatePointer(int id, Vector2 position, bool began, bool ended)
        {
            if (_menu != null)
            {
                UpdateMenuPointer(id, position, began, ended);
                return;
            }
            if (began && _pointerOnButton is null && ButtonArea.Contains(position))
            {
                _pointerOnButton = id;
                _pressedSec = 0;
                return;
            }
            if (_pointerOnButton != id)
            {
                return;
            }
            var isInside = ButtonArea.Contains(position);
            if (!isInside)
            {
                ResetPress();
            }
            else if (ended)
            {
                ResetPress();
                OnButtonTapped();
            }
        }

        void OnButtonTapped()
        {
            switch (CurrentTrigger)
            {
                case PauseTriggerOption.Tap:
                    _game.Pause();
                    break;
                case PauseTriggerOption.DoubleTap:
                    var now = Time.unscaledTime;
                    if (now - _lastTapSec <= DOUBLE_TAP_SEC)
                    {
                        _lastTapSec = float.NegativeInfinity;
                        _game.Pause();
                    }
                    else
                    {
                        _lastTapSec = now;
                    }
                    break;
            }
        }

        void UpdateHold()
        {
            if (_pointerOnButton is null || CurrentTrigger != PauseTriggerOption.Hold)
            {
                return;
            }
            _pressedSec += Time.unscaledDeltaTime;
            _progress.fillAmount = Mathf.Clamp01(_pressedSec / HOLD_SEC);
            if (_pressedSec >= HOLD_SEC)
            {
                ResetPress();
                _game.Pause();
            }
        }

        void ResetPress()
        {
            _pointerOnButton = null;
            _pressedSec = 0;
            _progress.fillAmount = 0;
        }

        PauseTriggerOption CurrentTrigger => SelectTrigger(_options.PauseTrigger, Screen.width, Screen.height);

        /// <summary>Selects how the button is used on a screen.</summary>
        internal static PauseTriggerOption SelectTrigger(PauseTriggerOption option, int screenWidth, int screenHeight)
        {
            if (option != PauseTriggerOption.Auto)
            {
                return option;
            }
            return IsWideScreen(screenWidth, screenHeight) ? PauseTriggerOption.Tap : PauseTriggerOption.Hold;
        }

        void UpdateMenuPointer(int id, Vector2 position, bool began, bool ended)
        {
            foreach (var button in _menuButtons)
            {
                var isInside = RectTransformUtility.RectangleContainsScreenPoint(button.Transform, position, null);
                if (began && isInside)
                {
                    button.Pointer = id;
                }
                if (button.Pointer != id)
                {
                    continue;
                }
                button.Background.color = isInside && !ended ? Color.Lerp(button.Color, PRESSED_COLOR, 0.5f) : button.Color;
                if (ended)
                {
                    button.Pointer = null;
                    if (isInside)
                    {
                        button.OnClick();
                        return;
                    }
                }
            }
        }

        #endregion

        #region Layout

        void UpdateLayout()
        {
            var width = Screen.width;
            var height = Screen.height;
            if (width <= 0 || height <= 0)
            {
                return;
            }
            var pixelsPerUnit = Mathf.Min(width, height) / SCREEN_UNITS;
            _canvas.scaleFactor = pixelsPerUnit;
            var ring = GetArea(_mainDisplay);
            _frameRate.Update(width, Screen.safeArea, ring, pixelsPerUnit);
            var area = GetButtonArea(width, height, Screen.safeArea, GetArea(_subDisplay), Screen.dpi);
            _button.anchoredPosition = new Vector2(area.xMin, area.yMax - height) / pixelsPerUnit;
            _button.localScale = Vector3.one * (area.width / (BUTTON_SIZE * pixelsPerUnit));

            // The countdown and the menu are in the center of the ring.
            var screen = new Vector2(width, height) / pixelsPerUnit;
            var center = ring.width > 0 ? (ring.center / pixelsPerUnit) - (screen / 2) : Vector2.zero;
            _countdown.rectTransform.anchoredPosition = center;
            if (_menuPanel != null)
            {
                var space = Vector2.Max((screen - _menuPanel.sizeDelta) / 2, Vector2.zero);
                _menuPanel.anchoredPosition = Vector2.Min(Vector2.Max(center, -space), space);
            }

            _noticeCover.gameObject.SetActive(_options.PauseButton && IsOnNotice(area, ring));
            _noticeCover.anchoredPosition = new Vector2(ring.xMin, ring.yMax - height) / pixelsPerUnit;
            _noticeCover.localScale = Vector3.one * (ring.width / (MAIN_DISPLAY_SIZE * pixelsPerUnit));

            ButtonArea = _button.gameObject.activeSelf ? area : default;
            if (ButtonArea.width > 0)
            {
                // The space around the button is not used by the game either, so that a touch beside it does nothing.
                var margin = BUTTON_MARGIN * pixelsPerUnit;
                area.min -= Vector2.one * margin;
                area.max += Vector2.one * margin;
                InputManager.GameplayExcludedArea = area;
            }
            else
            {
                InputManager.GameplayExcludedArea = default;
            }
        }

        /// <summary>Gets where a display of the game is, in pixels. Empty when there is none.</summary>
        Rect GetArea(RectTransform? display)
        {
            if (display == null || !display.gameObject.activeInHierarchy)
            {
                return default;
            }
            var canvas = display.GetComponentInParent<Canvas>().rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            display.GetWorldCorners(_corners);
            var min = RectTransformUtility.WorldToScreenPoint(camera, _corners[0]);
            var max = RectTransformUtility.WorldToScreenPoint(camera, _corners[2]);
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        /// <summary>Calculates the place of the button.</summary>
        /// <param name="width">The screen width in pixels.</param>
        /// <param name="height">The screen height in pixels.</param>
        /// <param name="safeArea">The safe area in pixels.</param>
        /// <param name="subDisplay">The area of the sub display in pixels, or empty.</param>
        /// <param name="dpi">The pixels per inch, or 0 when unknown.</param>
        /// <returns>The area of the button in pixels, from the lower left corner of the screen.</returns>
        internal static Rect GetButtonArea(int width, int height, Rect safeArea, Rect subDisplay, float dpi)
        {
            var minSize = 0f;
#if UNITY_ANDROID || UNITY_IOS
            // Fingers do not become smaller on a small screen.
            minSize = BUTTON_MIN_CENTIMETER / 2.54f * dpi;
#endif
            if (!IsWideScreen(width, height) && subDisplay.width > 0)
            {
                var scale = subDisplay.width / SUB_DISPLAY_WIDTH;
                var center = new Vector2(subDisplay.xMin + (SUB_DISPLAY_BUTTON_X * scale),
                                         subDisplay.yMin + (SUB_DISPLAY_BUTTON_Y * subDisplay.height / SUB_DISPLAY_HEIGHT));
                var extent = Vector2.one * MathF.Max(SUB_DISPLAY_BUTTON_SIZE * scale, minSize);
                var area = new Rect(center - (extent / 2), extent);
                if (area.xMin >= safeArea.xMin && area.xMax <= safeArea.xMax && area.yMin >= safeArea.yMin && area.yMax <= safeArea.yMax)
                {
                    return area;
                }
            }
            var pixelsPerUnit = Mathf.Min(width, height) / SCREEN_UNITS;
            var size = MathF.Max(BUTTON_SIZE * pixelsPerUnit, minSize);
            var margin = BUTTON_MARGIN * pixelsPerUnit;
            return new Rect(safeArea.xMin + margin, safeArea.yMax - margin - size, size, size);
        }

        /// <summary>Checks whether the button would cover the notice of the frame.</summary>
        /// <param name="button">The area of the button in pixels.</param>
        /// <param name="ring">The area of the main display in pixels, or empty.</param>
        internal static bool IsOnNotice(Rect button, Rect ring)
        {
            var scale = ring.width / MAIN_DISPLAY_SIZE;
            foreach (var area in NOTICE_AREAS)
            {
                var size = area.size * scale;
                if (new Rect(ring.xMin + (area.xMin * scale), ring.yMax - (area.yMin * scale) - size.y, size.x, size.y).Overlaps(button))
                {
                    return true;
                }
            }
            return false;
        }

        static bool IsWideScreen(int width, int height) => width >= height * WIDE_SCREEN_ASPECT;

        void CreateNoticeCover()
        {
            _noticeCover = (RectTransform)new GameObject("Notice Cover", typeof(RectTransform)).transform;
            _noticeCover.SetParent(_root, false);
            Place(_noticeCover, new Vector2(0, 1), Vector2.zero, Vector2.zero);
            foreach (var area in NOTICE_AREAS)
            {
                var cover = CreateImage(_noticeCover, null, Color.black);
                Place(cover.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(area.center.x, -area.center.y), area.size);
            }
        }

        void CreateButton()
        {
            var background = CreateImage(_root, _circle, new Color(0, 0, 0, 0.45f));
            _button = background.rectTransform;
            _button.name = "Button";
            _button.anchorMin = _button.anchorMax = _button.pivot = new Vector2(0, 1);
            _button.sizeDelta = Vector2.one * BUTTON_SIZE;
            foreach (var x in new[] { -13f, 13f })
            {
                var bar = CreateImage(_button, null, new Color(1, 1, 1, 0.85f));
                Place(bar.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(x, 0), new Vector2(11, 38));
            }
            // The dark circle is not visible on a black screen.
            Fill(CreateImage(_button, _ring, new Color(1, 1, 1, 0.35f)).rectTransform);
            _progress = CreateImage(_button, _ring, ACCENT_COLOR);
            _progress.type = Image.Type.Filled;
            _progress.fillMethod = Image.FillMethod.Radial360;
            _progress.fillOrigin = (int)Image.Origin360.Top;
            _progress.fillAmount = 0;
            Place(_progress.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one * (BUTTON_SIZE + 18));
        }

        RectTransform OpenMenu(float width, string title)
        {
            CloseMenu();
            var shade = CreateImage(_root, null, new Color(0, 0, 0, 0.55f));
            shade.name = "Menu";
            shade.rectTransform.anchorMin = Vector2.zero;
            shade.rectTransform.anchorMax = Vector2.one;
            shade.rectTransform.offsetMin = shade.rectTransform.offsetMax = Vector2.zero;
            _menu = shade.rectTransform;

            var panel = CreateImage(_menu, _rounded, PANEL_COLOR);
            panel.type = Image.Type.Sliced;
            Place(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(width, 0));
            _menuPanel = panel.rectTransform;

            var text = CreateText(panel.rectTransform, title, 54, TextAlignmentOptions.Center);
            text.fontStyle = FontStyles.Bold;
            AddToPanel(panel.rectTransform, text.rectTransform, 90);
            return panel.rectTransform;
        }

        void CloseMenu()
        {
            if (_menu == null)
            {
                return;
            }
            Destroy(_menu.gameObject);
            _menu = null;
            _menuPanel = null;
            _menuButtons.Clear();
        }

        /// <summary>Adds the note below the rows.</summary>
        void FinishMenu(RectTransform panel, string note)
        {
            var text = CreateText(panel, note, 28, TextAlignmentOptions.Center);
            text.color = NOTE_COLOR;
            text.textWrappingMode = TextWrappingModes.Normal;
            AddToPanel(panel, text.rectTransform, 76);
            panel.sizeDelta += new Vector2(0, MENU_ROW_GAP);
            UpdateLayout();
        }

        void AddRow(RectTransform panel, string label, Action onClick, bool isMain = false)
        {
            var row = CreateImage(panel, _rounded, isMain ? ACCENT_COLOR : ROW_COLOR);
            row.type = Image.Type.Sliced;
            AddToPanel(panel, row.rectTransform, MENU_ROW_HEIGHT);
            var text = CreateText(row.rectTransform, label, 42, TextAlignmentOptions.Center);
            Fill(text.rectTransform);
            AddMenuButton(row, onClick);
        }

        void AddMenuButton(Image background, Action onClick)
        {
            _menuButtons.Add(new MenuButton
            {
                Transform = background.rectTransform,
                Background = background,
                Color = background.color,
                OnClick = onClick
            });
        }

        /// <summary>Puts a row below the others and makes the panel higher.</summary>
        static void AddToPanel(RectTransform panel, RectTransform row, float height)
        {
            var size = panel.sizeDelta;
            row.anchorMin = new Vector2(0, 1);
            row.anchorMax = new Vector2(1, 1);
            row.pivot = new Vector2(0.5f, 1);
            row.anchoredPosition = new Vector2(0, -size.y - MENU_ROW_GAP);
            row.sizeDelta = new Vector2(-2 * MENU_ROW_GAP, height);
            panel.sizeDelta = new Vector2(size.x, size.y + MENU_ROW_GAP + height);
        }

        static void Place(RectTransform transform, Vector2 anchor, Vector2 position, Vector2 size)
        {
            transform.anchorMin = transform.anchorMax = anchor;
            transform.pivot = new Vector2(0.5f, 0.5f);
            transform.anchoredPosition = position;
            transform.sizeDelta = size;
        }

        static void Fill(RectTransform transform)
        {
            transform.anchorMin = Vector2.zero;
            transform.anchorMax = Vector2.one;
            transform.offsetMin = transform.offsetMax = Vector2.zero;
        }

        static Image CreateImage(Transform parent, Sprite? sprite, Color color)
        {
            var image = new GameObject("Image", typeof(RectTransform)).AddComponent<Image>();
            image.transform.SetParent(parent, false);
            image.sprite = sprite!;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        static TextMeshProUGUI CreateText(Transform parent, string content, float size, TextAlignmentOptions alignment)
        {
            var text = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            text.transform.SetParent(parent, false);
            text.font = GameRuntime.Instance.LocalizedFonts.Default;
            text.fontSize = size;
            text.alignment = alignment;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.raycastTarget = false;
            text.text = content;
            return text;
        }

        /// <summary>Draws a white shape.</summary>
        /// <param name="size">The width and height in pixels.</param>
        /// <param name="distance">Gets how far a point, relative to the center, is inside the shape in pixels.</param>
        /// <param name="border">The size of the corners that are not stretched.</param>
        Sprite CreateSprite(int size, Func<float, float, float> distance, float border = 0)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            var center = (size - 1) / 2f;
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var alpha = Mathf.Clamp01(distance(x - center, y - center) + 0.5f);
                    pixels[(y * size) + x] = new Color32(255, 255, 255, (byte)(alpha * 255));
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            var sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100, 0,
                                       SpriteMeshType.FullRect, Vector4.one * border);
            _ownedAssets.Add(texture);
            _ownedAssets.Add(sprite);
            return sprite;
        }

        #endregion
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using MajdataPlay.IO;
using MajdataPlay.Settings;
using NUnit.Framework;
using UnityEngine;

#nullable enable
namespace MajdataPlay.Tests.Game.IO
{
    /// <summary>
    /// Verifies the screen touch geometry of <see cref="ScreenTouchMapper"/> and the pointer aggregation of
    /// <see cref="PointerInputState"/> with an orthographic camera rendering into a fixed-size texture.
    /// </summary>
    public class ScreenTouchMapperTests
    {
        /// <summary>The sensor index whose collider is placed in the scene.</summary>
        private const int MappedSensor = 5;

        /// <summary>The sensor index written directly into the position samples.</summary>
        private const int WrittenSensor = 10;

        /// <summary>The objects created for the fixture.</summary>
        private TestObjects _objects = null!;

        /// <summary>The installed default settings.</summary>
        private SettingsScope _settings = null!;

        /// <summary>The camera used to convert screen positions.</summary>
        private Camera _camera = null!;

        /// <summary>The overrides and switches before the fixture.</summary>
        private (float? Radius, bool OuterAsSensor, bool Enhancement, float Edge, Vector4 SubScreen) _saved;

        /// <summary>Places a mapped collider, initializes the mapper and creates the camera.</summary>
        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            Assert.That(ScreenTouchMapper.IsInitialized, Is.False, "another test left the mapper initialized");
            _objects = new TestObjects();
            _settings = new SettingsScope();
            _saved = (ScreenTouchMapper.Override_TouchSimulationRadius, ScreenTouchMapper.UseOuterTouchAsSensor,
                ScreenTouchMapper.UseGameplayTouchEnhancementFeatures, ScreenTouchMapper.TouchButtonRingEdge, ScreenTouchMapper.SubScreenEdge);
            ScreenTouchMapper.Override_TouchSimulationRadius = 0.1f;
            ScreenTouchMapper.TouchButtonRingEdge = 5.4f;

            var mapped = _objects.Create("MappedSensor");
            mapped.transform.position = new Vector3(1f, 1f, 0f);
            var mappedCollider = mapped.AddComponent<BoxCollider>();
            var unknown = _objects.Create("UnknownSensor");
            unknown.transform.position = new Vector3(-3f, -3f, 0f);
            unknown.AddComponent<BoxCollider>();
            Physics.SyncTransforms();

            ScreenTouchMapper.Init(new Dictionary<int, int> { [mappedCollider.GetInstanceID()] = MappedSensor });
            ScreenTouchMapper.Init(new Dictionary<int, int>());

            var cameraObject = _objects.Create("TouchCamera");
            cameraObject.transform.position = new Vector3(0f, 0f, -10f);
            _camera = cameraObject.AddComponent<Camera>();
            _camera.orthographic = true;
            _camera.orthographicSize = 5.4f;
            _camera.targetTexture = _objects.Track(new RenderTexture(1080, 1080, 0));
            _camera.enabled = false;

            WriteSensorBlock(WrittenSensor, -2f, 1.5f, -1f, 2.5f);
        }

        /// <summary>Disposes the mapper and restores the static configuration.</summary>
        [OneTimeTearDown]
        public void OneTimeTearDown()
        {
            if (_camera != null)
            {
                _camera.targetTexture = null;
            }
            ScreenTouchMapper.Dispose();
            ScreenTouchMapper.Dispose();
            ScreenTouchMapper.Override_TouchSimulationRadius = _saved.Radius;
            ScreenTouchMapper.UseOuterTouchAsSensor = _saved.OuterAsSensor;
            ScreenTouchMapper.UseGameplayTouchEnhancementFeatures = _saved.Enhancement;
            ScreenTouchMapper.TouchButtonRingEdge = _saved.Edge;
            ScreenTouchMapper.SubScreenEdge = _saved.SubScreen;
            _settings.Dispose();
            _objects.Dispose();
        }

        /// <summary>Resets the per-test switches.</summary>
        [SetUp]
        public void SetUp()
        {
            ScreenTouchMapper.UseOuterTouchAsSensor = false;
            ScreenTouchMapper.UseGameplayTouchEnhancementFeatures = false;
            ScreenTouchMapper.SubScreenEdge = Vector4.zero;
        }

        /// <summary>Discards any recorded contacts before the next test.</summary>
        [TearDown]
        public void ClearRadiusFrame()
        {
            TouchRadiusFrame.Begin(TouchRadiusMode.Disable);
            ScreenTouchMapper.HasSideSpace = false;
            ScreenTouchMapper.BeginLimit = ScreenTouchMapper.PictureRadius;
            ScreenTouchMapper.HasTopEdgeGestures = false;
        }

        /// <summary>Checks where a touch may begin beside the picture, and that a rejected one never presses anything.</summary>
        /// <param name="hasSideSpace">Whether the picture stands alone in a wide screen.</param>
        /// <param name="isPlaying">Whether a song is played.</param>
        /// <param name="distance">How far from the centre the touch begins, in the direction of the second key.</param>
        /// <param name="expected">Whether it counts.</param>
        [TestCase(true, false, 5.45f, false)]
        [TestCase(true, false, 8f, false)]
        [TestCase(true, true, 5.45f, true)]
        [TestCase(true, true, 6.5f, true)]
        [TestCase(true, true, 6.6f, false)]
        [TestCase(false, false, 8f, true)]
        public void AddPointer_BesideThePicture(bool hasSideSpace, bool isPlaying, float distance, bool expected)
        {
            ScreenTouchMapper.HasSideSpace = hasSideSpace;
            ScreenTouchMapper.BeginLimit = isPlaying ? ScreenTouchMapper.GameplayBeginLimit : ScreenTouchMapper.PictureRadius;
            var state = new PointerInputState();

            AddFrame(state, ScreenPoint(distance * Mathf.Cos(Mathf.PI / 8), distance * Mathf.Sin(Mathf.PI / 8)));
            Assert.That(IsAnythingOn(state), Is.EqualTo(expected), "begin");

            AddFrame(state, ScreenPoint(-1.5f, 2f));
            Assert.That(state.IsSensorCurrentlyOn(WrittenSensor), Is.EqualTo(expected), "moved onto the picture");

            // Its number can be used by a new touch.
            state.BeginFrame();
            state.EndFrame();
            AddFrame(state, ScreenPoint(-1.5f, 2f));
            Assert.That(state.IsSensorCurrentlyOn(WrittenSensor), Is.True, "next touch");
        }

        /// <summary>Checks that a touch that began on the picture still presses the key of its direction beside it.</summary>
        [Test]
        public void AddPointer_SlidingOut_KeepsTheRing()
        {
            ScreenTouchMapper.HasSideSpace = true;
            var state = new PointerInputState();

            AddFrame(state, ScreenPoint(-1.5f, 2f));
            AddFrame(state, ScreenPoint(8f, 3.3f));

            Assert.That(state.IsButtonCurrentlyOn(1), Is.True);
        }

        /// <summary>Checks that the column beside the picture is never the select button, and belongs to the ring during play only.</summary>
        /// <param name="isPlaying">Whether a song is played.</param>
        [TestCase(false)]
        [TestCase(true)]
        public void AddPointer_SlidingOntoTheColumn(bool isPlaying)
        {
            ScreenTouchMapper.HasSideSpace = true;
            ScreenTouchMapper.BeginLimit = isPlaying ? ScreenTouchMapper.GameplayBeginLimit : ScreenTouchMapper.PictureRadius;
            ScreenTouchMapper.SubScreenEdge = new Vector4(5.54f, 5.4f, 10.14f, -5.4f);
            var state = new PointerInputState();

            AddFrame(state, ScreenPoint(-1.5f, 2f));
            AddFrame(state, ScreenPoint(8f, 3.3f));

            Assert.That(state.IsButtonCurrentlyOn(1), Is.EqualTo(isPlaying));
            Assert.That(state.IsButtonCurrentlyOn((int)ButtonZone.P1), Is.False);
        }

        /// <summary>Checks that a touch at the top edge waits for a short time, and presses nothing when it moves down.</summary>
        [Test]
        public void AddPointer_AtTheTopEdge_WaitsForASystemGesture()
        {
            var target = ScreenPoint(-1.5f, 2f);
            Assume.That(target.y, Is.GreaterThan(Screen.height), "the test position has to be at the top of the test window");
            ScreenTouchMapper.HasSideSpace = true;
            ScreenTouchMapper.HasTopEdgeGestures = true;
            var second = InputClock.Frequency;
            var state = new PointerInputState();

            // A resting finger is late by the waiting time only.
            Assert.That(IsOn(1, target, 0), Is.False);
            Assert.That(IsOn(1, target, second / 20), Is.False);
            Assert.That(IsOn(1, target, second / 8), Is.True);
            Assert.That(state.SensorClickedCount[WrittenSensor], Is.EqualTo(1));
            // A tap counts when the finger leaves.
            Assert.That(IsOn(2, target, second), Is.False);
            Assert.That(IsOn(2, target, second + (second / 20), ended: true), Is.True);
            // A swipe never counts.
            Assert.That(IsOn(3, target, 2 * second), Is.False);
            Assert.That(IsOn(3, ScreenPoint(-1.5f, 1.6f), (2 * second) + (second / 20)), Is.False);
            Assert.That(IsOn(3, target, 3 * second), Is.False);
            Assert.That(IsOn(3, target, (3 * second) + 1, ended: true), Is.False);
            // During play nothing waits.
            ScreenTouchMapper.BeginLimit = ScreenTouchMapper.GameplayBeginLimit;
            Assert.That(IsOn(4, target, 4 * second), Is.True);

            bool IsOn(int id, Vector3 position, long ticks, bool ended = false)
            {
                state.BeginFrame();
                state.AddPointer(id, position, 0f, ended, _camera, 0, ticks);
                state.EndFrame();
                return state.IsSensorCurrentlyOn(WrittenSensor);
            }
        }

        /// <summary>Checks that a touch the system takes over is gone at once and reported when it pressed something.</summary>
        [Test]
        public void CancelPointer_DropsTheTouch()
        {
            var state = new PointerInputState();
            AddFrame(state, ScreenPoint(-1.5f, 2f));
            Assert.That(state.HasCanceledPress, Is.False);

            state.BeginFrame();
            state.CancelPointer(1);
            state.EndFrame();

            Assert.That(IsAnythingOn(state), Is.False);
            Assert.That(state.HasCanceledPress, Is.True);

            ScreenTouchMapper.HasSideSpace = true;
            AddFrame(state, ScreenPoint(8f, 0f));
            state.BeginFrame();
            state.CancelPointer(1);
            state.EndFrame();
            Assert.That(state.HasCanceledPress, Is.False, "it pressed nothing");
        }

        /// <summary>Publishes a frame with one touch.</summary>
        private void AddFrame(PointerInputState state, Vector3 position)
        {
            state.BeginFrame();
            state.AddPointer(1, position, 0f, false, _camera);
            state.EndFrame();
        }

        private static bool IsAnythingOn(PointerInputState state)
        {
            return Enumerable.Range(0, 12).Any(state.IsButtonCurrentlyOn) || Enumerable.Range(0, 34).Any(state.IsSensorCurrentlyOn);
        }

        /// <summary>Checks that simultaneous contacts keep separate positions and final targets.</summary>
        [Test]
        public void RadiusFrame_TracksEachMappedPointerAndClearsOnRelease()
        {
            var state = new PointerInputState();
            TouchRadiusFrame.Begin(TouchRadiusMode.All);
            state.BeginFrame();
            state.AddPointer(1, ScreenPoint(-1.5f, 2f), 0f, false, _camera);
            state.AddPointer(2, ScreenPoint(2.6f, 5.35f), 0f, false, _camera);
            state.AddPointer(3, ScreenPoint(0f, -4f), 0f, true, _camera);
            state.EndFrame();

            var samples = TouchRadiusFrame.Samples;
            Assert.That(samples.Length, Is.EqualTo(3));
            Assert.That(samples[0].Position.x, Is.EqualTo(-1.5f).Within(0.001f));
            Assert.That(samples[0].Position.y, Is.EqualTo(2f).Within(0.001f));
            Assert.That(samples[0].IsSensor && samples[0].B.Hit, Is.True);
            Assert.That(samples[1].IsButton && !samples[1].IsSensor, Is.True);
            Assert.That(samples[2].IsButton || samples[2].IsSensor, Is.False);
            Assert.That(state.SensorClickedCount[WrittenSensor], Is.EqualTo(1));
            Assert.That(state.ButtonClickedCount[0], Is.EqualTo(1));

            TouchRadiusFrame.Begin(TouchRadiusMode.All);
            Assert.That(TouchRadiusFrame.Samples.IsEmpty, Is.True);
            TouchRadiusFrame.Begin(TouchRadiusMode.Disable);
            Map(ScreenPoint(-1.5f, 2f));
            Assert.That(TouchRadiusFrame.Samples.IsEmpty, Is.True);
        }

        /// <summary>Checks that a touch that begins on the pause button never becomes input, and that others are not affected.</summary>
        [Test]
        public void AddPointer_IgnoresTouchesThatBeginInTheExcludedArea()
        {
            var target = ScreenPoint(-1.5f, 2f);
            InputManager.GameplayExcludedArea = new Rect(target.x - 5f, target.y - 5f, 10f, 10f);
            try
            {
                var state = new PointerInputState();
                state.BeginFrame();
                state.AddPointer(1, target, 0f, false, _camera);
                state.EndFrame();
                Assert.That(state.IsSensorCurrentlyOn(WrittenSensor), Is.False);

                // It moves away, and another touch begins outside and moves in.
                state.BeginFrame();
                state.AddPointer(1, ScreenPoint(2.6f, 5.35f), 0f, false, _camera);
                state.AddPointer(2, ScreenPoint(0f, -4f), 0f, false, _camera);
                state.EndFrame();
                Assert.That(state.ButtonClickedCount[0], Is.Zero);
                state.BeginFrame();
                state.AddPointer(2, target, 0f, false, _camera);
                state.EndFrame();
                Assert.That(state.SensorClickedCount[WrittenSensor], Is.EqualTo(1));

                // The first touch ended, so its number can be used by a new touch.
                state.BeginFrame();
                state.AddPointer(1, ScreenPoint(2.6f, 5.35f), 0f, false, _camera);
                state.EndFrame();
                Assert.That(state.ButtonClickedCount[0], Is.EqualTo(1));
            }
            finally
            {
                InputManager.GameplayExcludedArea = default;
            }
        }

        /// <summary>Checks both direct and gesture-based routing from outer buttons to A sensors.</summary>
        [Test]
        public void RadiusFrame_UsesFinalSensorRouting()
        {
            TouchRadiusFrame.Begin(TouchRadiusMode.All);
            ScreenTouchMapper.UseGameplayTouchEnhancementFeatures = true;
            var state = new PointerInputState();
            state.BeginFrame();
            state.AddPointer(5, ScreenPoint(-1.5f, 2f), 0f, false, _camera);
            state.EndFrame();
            TouchRadiusFrame.Begin(TouchRadiusMode.All);
            state.BeginFrame();
            state.AddPointer(5, ScreenPoint(2.6f, 5.35f), 0f, false, _camera);
            state.EndFrame();
            ScreenTouchMapper.UseOuterTouchAsSensor = true;
            Map(ScreenPoint(2.6f, 5.35f));
            foreach (var sample in TouchRadiusFrame.Samples)
            {
                Assert.That(sample.IsButton, Is.False);
                Assert.That(sample.IsSensor && sample.A.Hit, Is.True);
            }
            Assert.That(TouchRadiusFrame.Samples.Length, Is.EqualTo(2));
        }

        /// <summary>Checks the physical radius multiplier, overrides and the mapper's last sampled ring.</summary>
        [Test]
        public void RadiusFrame_UsesAdjustedRadiusAndGroupSteps()
        {
            var touch = _settings.UserSettings.Touch;
            var adjust = touch.TouchRadiusAdjust;
            var extra = ScreenTouchMapper.Override_TouchCAreaExtraRadius;
            try
            {
                touch.TouchRadiusAdjust = 0.5f;
                ScreenTouchMapper.Override_TouchCAreaExtraRadius = 0.2f;
                ScreenTouchMapper.OnPreUpdate();
                TouchRadiusFrame.Begin(TouchRadiusMode.All);
                var state = new PointerInputState();
                state.BeginFrame();
                state.AddPointer(7, ScreenPoint(0f, 0f), 2f, false, _camera);
                state.EndFrame();
                var sample = TouchRadiusFrame.Samples[0];
                Assert.That(sample.Radius, Is.EqualTo(0.2f).Within(0.0001f));
                Assert.That(sample.C.Reach, Is.EqualTo(0.5f), "0.4 rounds up to the fourth 0.125 step");
            }
            finally
            {
                touch.TouchRadiusAdjust = adjust;
                ScreenTouchMapper.Override_TouchCAreaExtraRadius = extra;
                ScreenTouchMapper.OnPreUpdate();
            }
        }

        /// <summary>Changing modes drops old rings without changing the contact's target or base radius.</summary>
        [Test]
        public void RadiusFrame_BaseSkipsAllGroupsAndPreservesRouting()
        {
            TouchRadiusFrame.Begin(TouchRadiusMode.All);
            TouchRadiusFrame.Add(Vector2.left, 0.3f, SensorBit(16), 0f, 0f, 0.25f, 0.2f, 0.1f);
            Assert.That(TouchRadiusFrame.Samples[0].C.Hit, Is.True);

            TouchRadiusFrame.Begin(TouchRadiusMode.Base);
            TouchRadiusFrame.Add(Vector2.left, 0.3f, SensorBit(16), 0f, 0f, 0.25f, 0.2f, 0.1f);
            TouchRadiusFrame.Add(Vector2.right, 0.5f, 1UL, 0f, 0f, 0.25f, 0.2f, 0.1f);
            var samples = TouchRadiusFrame.Samples;
            Assert.That(samples.Length, Is.EqualTo(2));
            Assert.That(samples[0].IsSensor && samples[1].IsButton, Is.True);
            Assert.That(samples[0].Radius, Is.EqualTo(0.3f));
            Assert.That(samples[1].Radius, Is.EqualTo(0.5f));
            foreach (var sample in samples)
            {
                Assert.That(sample.A.Reach + sample.B.Reach + sample.C.Reach + sample.D.Reach + sample.E.Reach, Is.Zero);
            }

            TouchRadiusFrame.Begin(TouchRadiusMode.Disable);
            Assert.That(TouchRadiusFrame.Samples.IsEmpty, Is.True);
        }

        /// <summary>Checks both edges of each physical group, including both halves of C.</summary>
        [Test]
        public void RadiusFrame_IdentifiesAllGroupsOnEveryPointer()
        {
            TouchRadiusFrame.Begin(TouchRadiusMode.All);
            for (var i = 0; i < 34; i++)
            {
                TouchRadiusFrame.Add(Vector2.zero, 0.5f, SensorBit(i), 0f, 0.1f, 0.25f, 0.2f, 0.4f);
                var sample = TouchRadiusFrame.Samples[i];
                Assert.That(sample.A.Hit, Is.EqualTo(i < 8));
                Assert.That(sample.B.Hit, Is.EqualTo(i >= 8 && i < 16));
                Assert.That(sample.C.Hit, Is.EqualTo(i == 16 || i == 17));
                Assert.That(sample.D.Hit, Is.EqualTo(i >= 18 && i < 26));
                Assert.That(sample.E.Hit, Is.EqualTo(i >= 26));
                Assert.That(sample.A.Reach, Is.EqualTo(0.5f));
                Assert.That(sample.B.Reach, Is.EqualTo(0.625f));
                Assert.That(sample.C.Reach, Is.EqualTo(0.75f));
                Assert.That(sample.D.Reach, Is.EqualTo(0.75f));
                Assert.That(sample.E.Reach, Is.EqualTo(1f));
            }
        }

        /// <summary>Checks that initialisation allocates the sample grid and the unit circle once.</summary>
        [Test]
        public void Init_AllocatesSamplesAndUnitCircle()
        {
            Assert.That(ScreenTouchMapper.IsInitialized, Is.True);
            Assert.That(ScreenTouchMapper.TouchPanelPositionSamples.Length, Is.EqualTo(1280 * 1280));
            Assert.That(ScreenTouchMapper.UnitCircle.Length, Is.EqualTo(ScreenTouchMapper.TOUCH_ANGLE_SMAPLE_COUNT));
            var first = ScreenTouchMapper.UnitCircle[0];
            Assert.That(first.x, Is.EqualTo(0f).Within(1e-5f));
            Assert.That(first.y, Is.EqualTo(1f).Within(1e-5f));
        }

        /// <summary>Checks that the collider raycasts recorded the mapped sensor at the collider position only.</summary>
        [Test]
        public void Init_RecordsMappedColliders()
        {
            var samples = ScreenTouchMapper.TouchPanelPositionSamples;

            Assert.That(samples[Index(1f, 1f)] & SensorBit(MappedSensor), Is.EqualTo(SensorBit(MappedSensor)));
            Assert.That(samples[Index(-1f, 1f)] & SensorBit(MappedSensor), Is.EqualTo(0UL));
            Assert.That(samples[Index(-3f, -3f)], Is.EqualTo(0UL), "unknown colliders are not recorded");
        }

        /// <summary>Checks that a touch inside the play area reports the sensor under it.</summary>
        [Test]
        public void PositionToSensorState_PlayArea_ReportsSensors()
        {
            var result = Map(ScreenPoint(-1.5f, 2f));

            Assert.That(result.Sensors[WrittenSensor], Is.True);
            Assert.That(result.Buttons, Is.All.False);
            Assert.That(result.Raw & SensorBit(WrittenSensor), Is.EqualTo(SensorBit(WrittenSensor)));
            Assert.That(result.SensorOnly, Is.False);
        }

        /// <summary>Checks that a touch beyond the ring edge presses the outer button at its angle.</summary>
        [Test]
        public void PositionToSensorState_OuterRing_PressesButtons()
        {
            var result = Map(ScreenPoint(2.6f, 5.35f));

            Assert.That(result.Buttons[0], Is.True);
            Assert.That(result.Raw & 1UL, Is.EqualTo(1UL));
            Assert.That(result.Sensors, Is.All.False);
        }

        /// <summary>Checks that the outer ring maps to the outer sensors when it is used as a sensor ring.</summary>
        [Test]
        public void PositionToSensorState_OuterRingAsSensor_ReportsOuterSensors()
        {
            ScreenTouchMapper.UseOuterTouchAsSensor = true;

            var diagonal = Map(ScreenPoint(5.3f, 5.3f));
            var button = Map(ScreenPoint(2.6f, 5.35f));

            Assert.That(diagonal.Sensors[(int)SensorArea.D2 + 1], Is.True, "D2 uses the slot after C1/C2");
            Assert.That(diagonal.Raw & (1UL << 63), Is.EqualTo(1UL << 63));
            Assert.That(button.Sensors[0], Is.True, "the A1 button area is reported as sensor A1");
            Assert.That(button.Buttons[0], Is.False);
        }

        /// <summary>Checks that the secondary screen rectangle presses the P1 select button.</summary>
        [Test]
        public void PositionToSensorState_SubScreen_PressesSelect()
        {
            ScreenTouchMapper.SubScreenEdge = new Vector4(-1f, -3f, 1f, -5f);

            var result = Map(ScreenPoint(0f, -4f));

            Assert.That(result.Buttons[9], Is.True);
            Assert.That(result.Raw & (1UL << 9), Is.EqualTo(1UL << 9));
        }

        /// <summary>Checks that touching the secondary screen beside the ring does not press the ring behind it.</summary>
        [Test]
        public void PositionToSensorState_SubScreenBesideRing_PressesSelectOnly()
        {
            ScreenTouchMapper.SubScreenEdge = new Vector4(5f, 5.4f, 9f, 3.4f);

            var result = Map(ScreenPoint(5.3f, 5.3f));

            Assert.That(result.Buttons[9], Is.True);
            Assert.That(result.Buttons.AsSpan(0, 8).ToArray(), Is.All.False);
            Assert.That(result.Raw & 0xFFFUL, Is.EqualTo(1UL << 9));
        }

        /// <summary>
        /// Checks that a touch reports the sensor whose area is drawn there. The canvas places the area by the layout and the
        /// mapper reads it through the camera, so both must agree for every screen and every display setting.
        /// </summary>
        /// <param name="width">The screen width.</param>
        /// <param name="height">The screen height.</param>
        /// <param name="offset">The main display offset.</param>
        /// <param name="scale">The main display scale.</param>
        /// <param name="arrangement">The arrangement of the displays.</param>
        [TestCase(1640, 2360, 0f, 1f, ScreenArrangement.Stacked)]
        [TestCase(2048, 2732, 0.2f, 0.9f, ScreenArrangement.Stacked)]
        [TestCase(2360, 1640, 0f, 1f, ScreenArrangement.Circle)]
        [TestCase(2732, 2048, 0.2f, 0.8f, ScreenArrangement.Circle)]
        [TestCase(2360, 1640, 0f, 1f, ScreenArrangement.CircleAndColumn)]
        [TestCase(2622, 1206, -0.3f, 0.9f, ScreenArrangement.CircleAndColumn)]
        public void PositionToSensorState_FittedDisplays_MatchCanvas(int width, int height, float offset, float scale, ScreenArrangement arrangement)
        {
            var safeArea = new Rect(0.05f * width, 0.04f * height, 0.9f * width, 0.96f * height);
            var layout = ScreenPosCanvasLayout.Calculate(new ScreenPosCanvasLayoutInput(width, height, new Vector2(1080f, 1920f),
                true, offset, scale, 0f, 1f, arrangement, safeArea));
            var center = layout.ScreenCenterFromMainDisplay / 100f;
            var camera = _objects.Create("FittedCamera").AddComponent<Camera>();
            camera.transform.position = new Vector3(center.x, center.y, -10f);
            camera.orthographic = true;
            camera.orthographicSize = layout.CanvasSize.y / 200f;
            camera.targetTexture = _objects.Track(new RenderTexture(width, height, 0));
            camera.enabled = false;

            // The written block covers (-2, 1.5) to (-1, 2.5); probe just inside and outside of each edge.
            foreach (var (x, y, expected) in new[]
                     {
                         (-1.5f, 2f, true), (-1.8f, 1.7f, true), (-1.2f, 2.3f, true),
                         (-2.3f, 2f, false), (-0.7f, 2f, false), (-1.5f, 1.2f, false), (-1.5f, 2.8f, false)
                     })
            {
                var canvas = layout.MainDisplayPosition + (new Vector2(x, y) * 100f);
                var pixels = width / layout.CanvasSize.x;
                var screen = new Vector3((canvas.x * pixels) + (width / 2f), canvas.y * pixels, 0f);

                var sensors = Map(screen, camera).Sensors;

                Assert.That(sensors[WrittenSensor], Is.EqualTo(expected), $"{x}, {y}");

                const long pressTicks = 123456789L;
                var state = new PointerInputState();
                state.BeginFrame();
                state.AddPointer(1, screen, 0f, false, camera, pressTicks);
                state.EndFrame();
                Assert.That(state.GetSensorClicks(WrittenSensor).Select(click => click.Ticks),
                    Is.EqualTo(expected ? new[] { pressTicks } : Array.Empty<long>()), $"press time at {x}, {y}");
            }
            camera.targetTexture = null;
        }

        /// <summary>Checks that the gameplay enhancement turns a sensor touch into a sensor-only pointer.</summary>
        [Test]
        public void PositionToSensorState_Enhancement_MarksSensorOnly()
        {
            ScreenTouchMapper.UseGameplayTouchEnhancementFeatures = true;

            var result = Map(ScreenPoint(-1.5f, 2f));

            Assert.That(result.SensorOnly, Is.True);
            Assert.That(result.Sensors[WrittenSensor], Is.True);
            Assert.That(result.Raw & (1UL << 63), Is.EqualTo(1UL << 63));
        }

        /// <summary>Checks that negative screen positions and a missing camera are ignored.</summary>
        [Test]
        public void PositionToSensorState_InvalidInput_IsIgnored()
        {
            var sensors = new bool[35];
            var buttons = new bool[12];
            var raw = 123UL;
            var sensorOnly = false;

            ScreenTouchMapper.PositionToSensorState(sensors, buttons, _camera, new Vector3(-5f, 10f, 0f), 0f, ref raw, ref sensorOnly);
            ScreenTouchMapper.PositionToSensorState(sensors, buttons, null!, ScreenPoint(-1.5f, 2f), 0f, ref raw, ref sensorOnly);

            Assert.That(raw, Is.EqualTo(123UL));
            Assert.That(sensors, Is.All.False);
        }

        /// <summary>Checks that the geometry version changes only when a tuning value changes.</summary>
        [Test]
        public void OnPreUpdate_BumpsVersionOnlyOnChanges()
        {
            ScreenTouchMapper.OnPreUpdate();
            var before = PrivateMember.GetStaticField<ushort>(typeof(ScreenTouchMapper), "_version");

            ScreenTouchMapper.OnPreUpdate();
            var unchanged = PrivateMember.GetStaticField<ushort>(typeof(ScreenTouchMapper), "_version");
            _settings.SystemSettings.Rendering.MainScreenTransform = true;
            _settings.SystemSettings.Rendering.MainScreenOffset = 0.8f;
            ScreenTouchMapper.OnPreUpdate();
            var changed = PrivateMember.GetStaticField<ushort>(typeof(ScreenTouchMapper), "_version");
            _settings.SystemSettings.Rendering.MainScreenTransform = false;
            _settings.SystemSettings.Rendering.MainScreenOffset = 0.5f;
            ScreenTouchMapper.OnPreUpdate();

            Assert.That(unchanged, Is.EqualTo(before));
            Assert.That(changed, Is.EqualTo((ushort)(before + 1)));
            Assert.That(PrivateMember.GetStaticField<float>(typeof(ScreenTouchMapper), "_lastMainScreenOffset"), Is.EqualTo(1f));
            Assert.That(ScreenTouchMapper.FingerRadius, Is.EqualTo(_settings.UserSettings.Touch.TouchSimulationRadius));
        }

        /// <summary>Checks that a pointer is clicked once, held, and removed after it disappears.</summary>
        [Test]
        public void PointerState_ClicksOnceAndForgetsMissingPointers()
        {
            var state = new PointerInputState();

            state.BeginFrame();
            state.AddPointer(7, ScreenPoint(-1.5f, 2f), 0f, false, _camera);
            state.EndFrame();
            Assert.That(state.SensorClickedCount[WrittenSensor], Is.EqualTo(1));
            Assert.That(state.IsSensorCurrentlyOn(WrittenSensor), Is.True);

            state.BeginFrame();
            state.AddPointer(7, ScreenPoint(-1.5f, 2f), 0f, false, _camera);
            state.EndFrame();
            Assert.That(state.SensorClickedCount[WrittenSensor], Is.EqualTo(0), "a held pointer does not click again");

            state.BeginFrame();
            state.EndFrame();
            Assert.That(state.IsSensorCurrentlyOn(WrittenSensor), Is.False);

            state.BeginFrame();
            state.AddPointer(7, ScreenPoint(-1.5f, 2f), 0f, true, _camera);
            state.EndFrame();
            Assert.That(state.SensorClickedCount[WrittenSensor], Is.EqualTo(1), "the forgotten pointer clicks again");
            var states = new bool[35];
            state.ReadTouchPanel(states, new bool[35], new bool[35]);
            Assert.That(states[WrittenSensor], Is.True);
        }

        /// <summary>Checks that outer button pointers count button clicks, or sensor clicks when the ring acts as sensors.</summary>
        [Test]
        public void PointerState_OuterButtons_CountClicks()
        {
            var state = new PointerInputState();
            state.BeginFrame();
            state.AddPointer(1, ScreenPoint(2.6f, 5.35f), 0f, true, _camera);
            state.EndFrame();
            var buttons = new bool[12];
            state.ReadButtons(buttons, new bool[12], new bool[12]);
            Assert.That(state.ButtonClickedCount[0], Is.EqualTo(1));
            Assert.That(buttons[0], Is.True);
            Assert.That(state.IsButtonCurrentlyOn(0), Is.True);

            ScreenTouchMapper.UseOuterTouchAsSensor = true;
            var sensorState = new PointerInputState();
            sensorState.BeginFrame();
            sensorState.AddPointer(2, ScreenPoint(2.6f, 5.35f), 0f, true, _camera);
            sensorState.EndFrame();
            Assert.That(sensorState.SensorClickedCount[0], Is.EqualTo(1));
            Assert.That(sensorState.ButtonClickedCount[0], Is.EqualTo(0));
        }

        /// <summary>Checks that the earliest press of several pointers on one sensor reaches the frame snapshot.</summary>
        [Test]
        public void PointerState_KeepsTheEarliestPressTimePerSensor()
        {
            var state = new PointerInputState();
            state.BeginFrame();
            state.AddPointer(1, ScreenPoint(-1.5f, 2f), 0f, false, _camera, 5000);
            state.AddPointer(2, ScreenPoint(-1.5f, 2f), 0f, false, _camera, 4000);
            state.EndFrame();

            var press = new long[35];
            var release = new long[35];
            state.ReadTouchPanelEdgeTicks(press, release);
            Assert.That(press[WrittenSensor], Is.EqualTo(4000));
            var clicks = state.GetSensorClicks(WrittenSensor);
            Assert.That(clicks.Count, Is.EqualTo(2));
            Assert.That(clicks[0].PointerId, Is.EqualTo(2));
            Assert.That(clicks[0].Ticks, Is.EqualTo(4000));
            Assert.That(clicks[1].PointerId, Is.EqualTo(1));
            Assert.That(clicks[1].Ticks, Is.EqualTo(5000));

            state.BeginFrame();
            state.AddPointer(1, ScreenPoint(-1.5f, 2f), 0f, false, _camera, 5000);
            state.AddPointer(2, ScreenPoint(-1.5f, 2f), 0f, false, _camera, 4000);
            state.AddPointer(3, ScreenPoint(-1.5f, 2f), 0f, false, _camera, 6000);
            state.AddPointer(4, ScreenPoint(-1.5f, 2f), 0f, false, _camera, 0);
            state.EndFrame();
            state.ReadTouchPanelEdgeTicks(press, release);
            Assert.That(press[WrittenSensor], Is.Zero, "the aggregate sensor stayed on");
            clicks = state.GetSensorClicks(WrittenSensor);
            Assert.That(clicks.Count, Is.EqualTo(2), "only the two new contacts click");
            Assert.That(clicks[0].Ticks, Is.EqualTo(6000));
            Assert.That(clicks[1].Ticks, Is.Zero, "an undated click still has a consumable entry");
        }

        /// <summary>Checks that gameplay receives every new contact while UI sees one aggregate press.</summary>
        [Test]
        public void InputManager_SameZonePointersPublishIndividualClicksAndOneUiPress()
        {
            using var scope = new InputManagerScope();
            var screen = GameDeviceManager.ScreenTouchPanel;
            var mouse = GameDeviceManager.MouseTouchPanel;
            var originalScreenState = PrivateMember.GetField<PointerInputState>(screen, "_state");
            var originalMouseState = PrivateMember.GetField<PointerInputState>(mouse, "_state");
            var devices = PrivateMember.GetStaticField<List<IGameDevice>>(typeof(GameDeviceManager), "_devices");
            var registeredDevices = devices.ToArray();
            var state = new PointerInputState();
            var position = ScreenPoint(-1.5f, 2f);
            var area = (SensorArea)WrittenSensor;
            var notifications = new List<InputEventArgs>();
            InputManager.BindSensor((_, args) => notifications.Add(args), area);

            try
            {
                // Keep the scripted snapshots stable while InputManager runs its real merge and publication path.
                devices.Clear();
                PrivateMember.SetField(screen, "_state", state);
                PrivateMember.SetField(mouse, "_state", new PointerInputState());
                state.BeginFrame();
                state.AddPointer(1, position, 0f, false, _camera, 5000);
                state.AddPointer(2, position, 0f, false, _camera, 4000);
                state.EndFrame();

                InputManager.OnPreUpdate();

                var firstFrame = InputManager.ClicksInThisFrame;
                Assert.That(firstFrame.GetSensorClicks(WrittenSensor), Is.EqualTo(new[] { 4000L, 5000L }));
                Assert.That(InputManager.IsSensorPressedInThisFrame(area), Is.True);
                Assert.That(notifications, Has.Count.EqualTo(1));
                Assert.That(notifications[0].IsDown, Is.True);

                state.BeginFrame();
                state.AddPointer(1, position, 0f, false, _camera, 5000);
                state.AddPointer(2, position, 0f, false, _camera, 4000);
                state.AddPointer(3, position, 0f, false, _camera, 6000);
                state.EndFrame();

                InputManager.OnPreUpdate();

                Assert.That(firstFrame.GetSensorClicks(WrittenSensor), Is.Empty);
                Assert.That(InputManager.ClicksInThisFrame.GetSensorClicks(WrittenSensor), Is.EqualTo(new[] { 6000L }));
                Assert.That(InputManager.GetSensorState(area).IsPressed, Is.True);
                Assert.That(InputManager.IsSensorPressedInThisFrame(area), Is.False);
                Assert.That(notifications, Has.Count.EqualTo(1));
            }
            finally
            {
                PrivateMember.SetField(screen, "_state", originalScreenState);
                PrivateMember.SetField(mouse, "_state", originalMouseState);
                devices.Clear();
                devices.AddRange(registeredDevices);
            }
        }

        /// <summary>Verifies that center clicks retain the old count while deduplicating by contact identity.</summary>
        [Test]
        public void MergeCenterClicks_KeepsDistinctContactsWithinTheLargerHalfCount()
        {
            var screenC1 = new[] { new PointerInputState.Click(1, 100), new PointerInputState.Click(2, 300) };
            var screenC2 = new[] { new PointerInputState.Click(1, 100), new PointerInputState.Click(3, 200) };
            var noClicks = Array.Empty<PointerInputState.Click>();
            var ticks = new List<long>();

            InputManager.MergeCenterClicks(screenC1, screenC2, noClicks, noClicks, ticks);
            Assert.That(ticks, Is.EqualTo(new long[] { 100, 200 }), "the contact shared by C1 and C2 clicks only once");

            screenC1[1] = new PointerInputState.Click(2, 100);
            InputManager.MergeCenterClicks(screenC1, screenC2, noClicks, noClicks, ticks);
            Assert.That(ticks, Is.EqualTo(new long[] { 100, 100 }), "distinct contacts can have equal timestamps");
        }

        /// <summary>Verifies that center merging keeps undated clicks and uses device-local contact identities.</summary>
        [Test]
        public void MergeCenterClicks_KeepsUnknownTimesAndDifferentDevices()
        {
            var screenC1 = new[] { new PointerInputState.Click(1, 100), new PointerInputState.Click(2, 0) };
            var mouseC2 = new[] { new PointerInputState.Click(1, 150) };
            var noClicks = Array.Empty<PointerInputState.Click>();
            var ticks = new List<long>();

            InputManager.MergeCenterClicks(screenC1, noClicks, noClicks, mouseC2, ticks);
            Assert.That(ticks, Is.EqualTo(new long[] { 100, 150 }), "screen and mouse contacts have independent identities");

            InputManager.MergeCenterClicks(screenC1, noClicks, noClicks, noClicks, ticks);
            Assert.That(ticks, Is.EqualTo(new long[] { 100, 0 }), "an undated event retains its place in the click count");
        }

        /// <summary>Converts a world position on the touch plane to a screen position of the test camera.</summary>
        /// <param name="x">The world x coordinate.</param>
        /// <param name="y">The world y coordinate.</param>
        /// <returns>The screen position.</returns>
        private static Vector3 ScreenPoint(float x, float y)
        {
            return new Vector3(540f + (x * 100f), 540f + (y * 100f), 0f);
        }

        /// <summary>Maps one screen position with no touch radius.</summary>
        /// <param name="position">The screen position.</param>
        /// <param name="camera">The camera that shows the play area, or <see langword="null"/> for the square one of this fixture.</param>
        /// <returns>The sensor and button states, the raw position data and the sensor-only flag.</returns>
        private (bool[] Sensors, bool[] Buttons, ulong Raw, bool SensorOnly) Map(Vector3 position, Camera? camera = null)
        {
            var sensors = new bool[35];
            var buttons = new bool[12];
            var raw = 0UL;
            var sensorOnly = false;
            ScreenTouchMapper.PositionToSensorState(sensors, buttons, camera != null ? camera : _camera, position, 0f, ref raw, ref sensorOnly);
            return (sensors, buttons, raw, sensorOnly);
        }

        /// <summary>Gets the position data bit of a sensor.</summary>
        /// <param name="sensor">The sensor index.</param>
        /// <returns>The bit mask.</returns>
        private static ulong SensorBit(int sensor)
        {
            return 1UL << (sensor + 12);
        }

        /// <summary>Gets the sample index of a world position.</summary>
        /// <param name="x">The world x coordinate.</param>
        /// <param name="y">The world y coordinate.</param>
        /// <returns>The index into the position samples.</returns>
        private static int Index(float x, float y)
        {
            return (((int)(x * 100) + 540) * 1280) + (int)(y * 100) + 540;
        }

        /// <summary>Marks a rectangle of the position samples with a sensor bit.</summary>
        /// <param name="sensor">The sensor index.</param>
        /// <param name="left">The left world coordinate.</param>
        /// <param name="bottom">The bottom world coordinate.</param>
        /// <param name="right">The right world coordinate.</param>
        /// <param name="top">The top world coordinate.</param>
        private static void WriteSensorBlock(int sensor, float left, float bottom, float right, float top)
        {
            var samples = ScreenTouchMapper.TouchPanelPositionSamples;
            var writable = MemoryMarshal.CreateSpan(ref MemoryMarshal.GetReference(samples), samples.Length);
            for (var x = (int)(left * 100); x <= (int)(right * 100); x++)
            {
                for (var y = (int)(bottom * 100); y <= (int)(top * 100); y++)
                {
                    writable[((x + 540) * 1280) + y + 540] |= SensorBit(sensor);
                }
            }
        }
    }
}

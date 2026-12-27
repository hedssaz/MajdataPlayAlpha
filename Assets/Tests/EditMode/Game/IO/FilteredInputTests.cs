using System.Collections.Generic;
using System.Linq;
using MajdataPlay.Alpha;
using MajdataPlay.IO;
using MajdataPlay.Scenes.Game;
using MajdataPlay.Tests.Game.Notes.PlayMode.Support;
using NUnit.Framework;
using UnityEngine;

#nullable enable
namespace MajdataPlay.Tests.Game.IO
{
    /// <summary>Covers presses while a chart filter moves the judge areas away from the areas of the device.</summary>
    public class FilteredInputTests
    {
        /// <summary>The slot of A1 on the device.</summary>
        private const int A1 = (int)SensorArea.A1;

        /// <summary>The slot of A8 on the device, where a rotation by 45 degrees puts the A1 of the chart.</summary>
        private const int A8 = (int)SensorArea.A8;

        /// <summary>The installed default settings.</summary>
        private SettingsScope _settings = null!;

        /// <summary>The installed fake devices.</summary>
        private InputManagerScope _scope = null!;

        /// <summary>The Unity objects created by the current test.</summary>
        private TestObjects _objects = null!;

        /// <summary>The clock of the chart.</summary>
        private FakeNoteController _controller = null!;

        /// <summary>The note controller before the test.</summary>
        private INoteController? _originalController;

        /// <summary>The camera before the test.</summary>
        private Camera _originalCamera = null!;

        /// <summary>Activates a chart that rotates the ring by 45 degrees after half a second.</summary>
        [SetUp]
        public void SetUp()
        {
            _settings = new SettingsScope();
            _scope = new InputManagerScope();
            _objects = new TestObjects();
            MajEnv.UserSettings.Game.FilterJudgement = true;
            _originalController = Majdata<INoteController>.Instance;
            _originalCamera = SceneSwitcher.MainCamera;
            _controller = new FakeNoteController { ThisFrameSec = 0 };
            Majdata<INoteController>.Instance = _controller;
            var camera = _objects.Create("Camera").AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 5.4f;
            camera.aspect = 1;
            camera.transform.position = new Vector3(0, 0, -10);
            SceneSwitcher.MainCamera = camera;
            AlphaSimaiParser.Activate(AlphaSimaiParser.ParseChart("", "", "(120){4}1,<ROTATE*(True,45)>2,,,E"));
        }

        /// <summary>Restores the global state.</summary>
        [TearDown]
        public void TearDown()
        {
            AlphaSimaiParser.Clear();
            Majdata<INoteController>.Instance = _originalController;
            SceneSwitcher.MainCamera = _originalCamera;
            // One frame without a chart puts the areas back.
            InputManager.OnPreUpdate();
            _objects.Dispose();
            _scope.Dispose();
            _settings.Dispose();
        }

        /// <summary>Checks that a press reaches the moved area with the time at which it happened.</summary>
        [Test]
        public void PressOnAMovedArea_KeepsItsTime()
        {
            RunFrame(1f);
            _scope.Device.Sensors[A8] = true;
            _scope.Device.SensorPressTicks[A8] = 1200;
            _scope.Device.Buttons[A8] = true;
            _scope.Device.ButtonPressTicks[A8] = 1300;
            RunFrame(1.1f);

            Assert.That(InputManager.ClicksInThisFrame.GetSensorClicks(A1), Is.EqualTo(new[] { 1200L }));
            Assert.That(InputManager.ClicksInThisFrame.GetButtonClicks(A1), Is.EqualTo(new[] { 1300L }));
            Assert.That(InputManager.ClicksInThisFrame.GetSensorClicks(A8), Is.Empty);
            Assert.That(InputManager.ClicksInThisFrame.GetButtonClicks(A8), Is.Empty);

            _scope.Device.SensorPressTicks[A8] = 0;
            _scope.Device.ButtonPressTicks[A8] = 0;
            RunFrame(1.2f);
            Assert.That(InputManager.ClicksInThisFrame.GetSensorClicks(A1), Is.Empty, "held");
            Assert.That(InputManager.ClicksInThisFrame.GetButtonClicks(A1), Is.Empty, "held");
        }

        /// <summary>
        /// Checks that an area which moves onto a held finger is pressed in that frame. No press happened then, so the click
        /// has no time and is judged at the time of the frame.
        /// </summary>
        [Test]
        public void AreaMovingOntoAHeldContact_IsPressedWithoutATime()
        {
            _scope.Device.Sensors[A8] = true;
            _scope.Device.SensorPressTicks[A8] = 1200;
            RunFrame(0.1f);
            Assert.That(InputManager.ClicksInThisFrame.GetSensorClicks(A8), Is.EqualTo(new[] { 1200L }));

            _scope.Device.SensorPressTicks[A8] = 0;
            RunFrame(1f);
            Assert.That(InputManager.ClicksInThisFrame.GetSensorClicks(A1), Is.EqualTo(new[] { 0L }));
            Assert.That(InputManager.ClicksInThisFrame.GetSensorClicks(A8), Is.Empty);
        }

        /// <summary>Checks that nothing is moved while the option is off.</summary>
        [Test]
        public void OptionOff_KeepsTheAreasOfTheDevice()
        {
            MajEnv.UserSettings.Game.FilterJudgement = false;
            _scope.Device.Sensors[A8] = true;
            _scope.Device.SensorPressTicks[A8] = 1200;
            RunFrame(1f);

            Assert.That(InputManager.ClicksInThisFrame.GetSensorClicks(A8), Is.EqualTo(new[] { 1200L }));
            Assert.That(InputManager.ClicksInThisFrame.GetSensorClicks(A1), Is.Empty);
        }

        /// <summary>Checks how the clicks of two overlapping areas are combined.</summary>
        /// <param name="first">The clicks of the first area.</param>
        /// <param name="second">The clicks of the second area.</param>
        /// <param name="expected">The combined clicks.</param>
        [TestCase("5", "5", "5", TestName = "One finger on both areas")]
        [TestCase("5", "7", "5", TestName = "A finger on each area")]
        [TestCase("5,7", "5", "5,7", TestName = "Two fingers, one of them on both areas")]
        [TestCase("5,5", "5", "5,5", TestName = "Two fingers at the same time")]
        [TestCase("", "7,9", "7,9", TestName = "Second area only")]
        [TestCase("5,0", "7", "5,7", TestName = "A press without a time comes last")]
        public void MergeClicks_KeepsTheTimes(string first, string second, string expected)
        {
            static List<long> Parse(string text) =>
                text.Split(',', System.StringSplitOptions.RemoveEmptyEntries).Select(long.Parse).ToList();

            var clicks = Parse(first);
            AlphaJudgementTransform.MergeClicks(clicks, Parse(second));

            Assert.That(clicks, Is.EqualTo(Parse(expected)));
        }

        /// <summary>Reads the input of a frame.</summary>
        /// <param name="seconds">The chart time.</param>
        private void RunFrame(float seconds)
        {
            _controller.ThisFrameSec = seconds;
            InputManager.OnPreUpdate();
        }
    }
}

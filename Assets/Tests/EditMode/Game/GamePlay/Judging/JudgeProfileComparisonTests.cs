using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using MajdataPlay.IO;
using MajdataPlay.Scenes.Game;
using MajdataPlay.Scenes.Game.Judging;
using MajdataPlay.Tests.Game.IO;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using Random = System.Random;
using static MajdataPlay.Tests.Game.GamePlay.Judging.FingerSimulation;

#nullable enable
namespace MajdataPlay.Tests.Game.GamePlay.Judging
{
    /// <summary>Compares the arcade and the mobile profile with fingers of normal size on the real touch areas.</summary>
    public sealed partial class JudgeProfileComparisonTests
    {
        /// <summary>The touch areas of the game, read by the class that reads the touchscreen.</summary>
        sealed class RealAreas : IAreas
        {
            readonly PointerInputState _state = new();
            readonly AreaMap _map = new();
            readonly Camera _camera;

            public RealAreas(Camera camera) => _camera = camera;
            public void BeginFrame() => _state.BeginFrame();
            public void EndFrame() => _state.EndFrame();

            public (ulong Direct, ulong Entered) Read(int finger, Vector2 position, bool isEnded, long ticks)
            {
                // Touches have no depth.
                _state.AddPointer(finger, (Vector2)_camera.WorldToScreenPoint(position * JudgeProfiles.Ring), 0, isEnded, _camera, ticks);
                var contact = _state.Contacts[_state.Contacts.Count - 1];
                Assert.That(Vector2.Distance(contact.Position / JudgeProfiles.Ring, position), Is.LessThan(.001f));
                return (ToZones(contact.Areas), ToZones(contact.ClickedAreas));
            }

            ulong ToZones(ulong areas) => NoteZone.FromAreas(PointerContact.GetButtons(areas), PointerContact.GetSensors(areas), _map);
        }

        TestObjects _objects = null!;
        SettingsScope _settings = null!;
        Camera _camera = null!;
        (float?[] Radii, bool OuterAsSensor, bool Enhancement, float Edge, Vector4 SubScreen) _saved;

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            Assert.That(ScreenTouchMapper.IsInitialized, Is.False, "another test left the mapper initialized");
            _objects = new TestObjects();
            _settings = new SettingsScope();
            _saved = (new[]
            {
                ScreenTouchMapper.Override_TouchSimulationRadius, ScreenTouchMapper.Override_TouchAAreaExtraRadius,
                ScreenTouchMapper.Override_TouchBAreaExtraRadius, ScreenTouchMapper.Override_TouchCAreaExtraRadius,
                ScreenTouchMapper.Override_TouchDAreaExtraRadius, ScreenTouchMapper.Override_TouchEAreaExtraRadius
            }, ScreenTouchMapper.UseOuterTouchAsSensor, ScreenTouchMapper.UseGameplayTouchEnhancementFeatures,
                ScreenTouchMapper.TouchButtonRingEdge, ScreenTouchMapper.SubScreenEdge);
            // As the game sets it for a song.
            SetRadii(new float?[6]);
            ScreenTouchMapper.UseOuterTouchAsSensor = false;
            ScreenTouchMapper.UseGameplayTouchEnhancementFeatures = true;
            ScreenTouchMapper.TouchButtonRingEdge = 5.4f;
            ScreenTouchMapper.SubScreenEdge = new Vector4(100, 101, 101, 100);

            var mapping = new Dictionary<int, int>();
            var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Init.unity");
            try
            {
                var panel = scene.GetRootGameObjects().Select(x => x.GetComponentInChildren<DummyTouchPanelRenderer>(true)).First(x => x != null);
                for (var i = 0; i < panel.transform.childCount; i++)
                {
                    var source = panel.transform.GetChild(i);
                    var area = _objects.Create($"Area {i}");
                    area.transform.SetPositionAndRotation(source.position, source.rotation);
                    area.transform.localScale = source.lossyScale;
                    var collider = area.AddComponent<MeshCollider>();
                    collider.sharedMesh = source.GetComponent<MeshCollider>().sharedMesh;
                    mapping[collider.GetInstanceID()] = i;
                }
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
            Assert.That(mapping, Has.Count.EqualTo(34));
            Physics.SyncTransforms();
            ScreenTouchMapper.Init(mapping);

            var cameraObject = _objects.Create("TouchCamera");
            cameraObject.transform.position = new Vector3(0f, 0f, -10f);
            _camera = cameraObject.AddComponent<Camera>();
            _camera.orthographic = true;
            _camera.orthographicSize = 7f;
            _camera.targetTexture = _objects.Track(new RenderTexture(2048, 2048, 0));
            _camera.enabled = false;
        }

        [OneTimeTearDown]
        public void OneTimeTearDown()
        {
            if (_camera != null)
            {
                _camera.targetTexture = null;
            }
            ScreenTouchMapper.Dispose();
            SetRadii(_saved.Radii);
            ScreenTouchMapper.UseOuterTouchAsSensor = _saved.OuterAsSensor;
            ScreenTouchMapper.UseGameplayTouchEnhancementFeatures = _saved.Enhancement;
            ScreenTouchMapper.TouchButtonRingEdge = _saved.Edge;
            ScreenTouchMapper.SubScreenEdge = _saved.SubScreen;
            _settings.Dispose();
            _objects.Dispose();
        }

        static void SetRadii(float?[] radii)
        {
            ScreenTouchMapper.Override_TouchSimulationRadius = radii[0];
            ScreenTouchMapper.Override_TouchAAreaExtraRadius = radii[1];
            ScreenTouchMapper.Override_TouchBAreaExtraRadius = radii[2];
            ScreenTouchMapper.Override_TouchCAreaExtraRadius = radii[3];
            ScreenTouchMapper.Override_TouchDAreaExtraRadius = radii[4];
            ScreenTouchMapper.Override_TouchEAreaExtraRadius = radii[5];
        }

        /// <summary>Gets 0 for Critical, 1 for Perfect, 2 for Great, 3 for Good and 4 for Miss, by the limits of the arcade.</summary>
        static int Grade(Note note)
        {
            if (note.Error is not { } error)
            {
                return 4;
            }
            var frames = Math.Abs(error) * 60 - .001f;
            if (NoteZone.IsTouch(note.Zone))
            {
                return error <= 0 || frames <= 9 ? 0 : frames <= 12 ? 1 : frames <= 15 ? 2 : 3;
            }
            return frames <= 1 ? 0 : frames <= 3 ? 1 : frames <= 6 ? 2 : 3;
        }

        [Test]
        public void Neighbors_AreThoseOfTheNoteLoader()
        {
            for (var i = 0; i < WideTouchAreas.SensorCount; i++)
            {
                var expected = 0UL;
                foreach (var area in NoteLoader.GetTouchNeighbors((SensorArea)i))
                {
                    expected |= NoteZone.Bit(NoteZone.FromTouch(area));
                }
                Assert.That(Neighbors[i], Is.EqualTo(expected), $"{(SensorArea)i}");
            }
        }

        /// <summary>Plays groups of touches and quick runs with one to three fingers.</summary>
        [Test]
        public void TouchGroups_AreEasierThanInTheArcadeProfile([ValueSource(typeof(FingerSimulation), nameof(TouchKinds))] string kind,
                                                               [Values(.08f, .15f, .25f)] float aim)
        {
            var arcadeGrades = new int[5];
            var touchGrades = new int[5];
            var mobileGrades = new int[5];
            for (var seed = 0; seed < 25; seed++)
            {
                var (chart, fingers) = TouchPattern(kind, new Random(seed), aim);
                foreach (var note in PlayedSong.Play(chart, fingers, JudgeProfiles.Arcade, new RealAreas(_camera)))
                {
                    arcadeGrades[Grade(note)]++;
                }
                foreach (var note in PlayedSong.Play(chart, fingers, JudgeProfiles.TouchScreen, new RealAreas(_camera)))
                {
                    touchGrades[Grade(note)]++;
                }
                foreach (var note in PlayedSong.Play(chart, fingers, JudgeProfiles.Mobile, new RealAreas(_camera)))
                {
                    mobileGrades[Grade(note)]++;
                }
            }
            TestContext.WriteLine($"{kind} | aim {aim} | {string.Join(" ", arcadeGrades)} | {string.Join(" ", mobileGrades)}");
            Assert.That(touchGrades, Is.EqualTo(mobileGrades), "touches have the same rules in both");
            Assert.That(mobileGrades[4], Is.LessThanOrEqualTo(arcadeGrades[4]));
            Assert.That(mobileGrades[0], Is.GreaterThanOrEqualTo(arcadeGrades[0]));
            if (!kind.StartsWith("run"))
            {
                Assert.That(mobileGrades[4], Is.LessThan(arcadeGrades.Sum() * .05f));
            }
        }

        [Test]
        public void MobileAreas_ContainTheRealAreas_AndAreLarger()
        {
            var areas = new RealAreas(_camera);
            var random = new Random(1);
            var pressed = (Direct: 0, Wide: 0);
            const int Samples = 4000;
            for (var i = 0; i < Samples; i++)
            {
                var position = new Vector2((float)random.NextDouble() * 2 - 1, (float)random.NextDouble() * 2 - 1);
                areas.BeginFrame();
                var (direct, _) = areas.Read(i, position, true, 1);
                areas.EndFrame();
                var presses = new TouchPresses(JudgeProfiles.Mobile, Neighbors);
                presses.BeginFrame(true);
                presses.AddContact(new TouchContact { Id = i, Position = position, HasBegun = true, Direct = direct, DirectEntered = direct }, true);
                Assert.That(direct & ~presses.Pressed, Is.Zero);
                pressed.Direct += Count(direct);
                pressed.Wide += Count(presses.Pressed);
            }
            TestContext.WriteLine($"touch areas per finger: arcade {pressed.Direct / (float)Samples:f2}, mobile {pressed.Wide / (float)Samples:f2}");
            Assert.That(pressed.Wide, Is.GreaterThan(pressed.Direct * 1.2f));

            static int Count(ulong zones) =>
                Enumerable.Range(0, WideTouchAreas.SensorCount).Count(x => (zones & NoteZone.Bit(NoteZone.FromTouch((SensorArea)x))) != 0);
        }

        // Limits of the random errors in time (seconds) and in position (ring radii).
        [TestCase("accurate", .04f, .06f, true)]
        [TestCase("normal", .05f, .18f, false)]
        [TestCase("imprecise", .06f, .3f, false)]
        public void Patterns_AreNotJudgedWorseThanInTheArcadeProfile(string name, float timeError, float aimError, bool everyNote)
        {
            var table = new StringBuilder();
            foreach (var group in Patterns().GroupBy(x => x.Name.Substring(0, x.Name.LastIndexOf(' '))))
            {
                var arcadeGrades = new int[5];
                var touchGrades = new int[5];
                var mobileGrades = new int[5];
                var worse = 0;
                foreach (var (pattern, chart) in group)
                {
                    for (var seed = 0; seed < 6; seed++)
                    {
                        var random = new Random(seed);
                        float Spread(float size) => (float)(random.NextDouble() * 2 - 1) * size;
                        var fingers = chart.Select(x => Tap(x.Item2 + Spread(timeError),
                            Center(x.Item1) + new Vector2(Spread(aimError), Spread(aimError)), .05f + (float)random.NextDouble() * .05f)).ToList();
                        var arcade = PlayedSong.Play(chart, fingers, JudgeProfiles.Arcade, new RealAreas(_camera));
                        var touch = PlayedSong.Play(chart, fingers, JudgeProfiles.TouchScreen, new RealAreas(_camera));
                        var mobile = PlayedSong.Play(chart, fingers, JudgeProfiles.Mobile, new RealAreas(_camera));
                        for (var i = 0; i < arcade.Count; i++)
                        {
                            arcadeGrades[Grade(arcade[i])]++;
                            touchGrades[Grade(touch[i])]++;
                            mobileGrades[Grade(mobile[i])]++;
                            if (Grade(touch[i]) > Grade(arcade[i]) || Grade(mobile[i]) > Grade(arcade[i]))
                            {
                                worse++;
                                TestContext.WriteLine($"{pattern} seed {seed} note {i} zone {arcade[i].Zone}: {arcade[i].Error} -> {touch[i].Error}, {mobile[i].Error}");
                            }
                        }
                    }
                }
                table.AppendLine($"{name} | {group.Key} | {string.Join(" ", arcadeGrades)} | {string.Join(" ", touchGrades)} | {string.Join(" ", mobileGrades)} | {worse}");
                Assert.That(touchGrades[4], Is.LessThanOrEqualTo(arcadeGrades[4]), group.Key);
                Assert.That(mobileGrades[4], Is.LessThanOrEqualTo(arcadeGrades[4]), group.Key);
                if (everyNote)
                {
                    Assert.That(worse, Is.Zero, group.Key);
                    if (group.Key == "touches and keys")
                    {
                        Assert.That(mobileGrades[2] + mobileGrades[3], Is.Zero, "a press on a touch does not spoil the tap beside it");
                    }
                }
            }
            TestContext.WriteLine("play | pattern | arcade C P Gr Gd M | touchscreen C P Gr Gd M | mobile C P Gr Gd M | worse\n" + table);
        }
    }
}

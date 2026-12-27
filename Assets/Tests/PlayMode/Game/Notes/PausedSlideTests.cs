#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using MajdataPlay.Buffers;
using MajdataPlay.IO;
using MajdataPlay.Scenes.Game;
using MajdataPlay.Scenes.Game.Buffers;
using MajdataPlay.Scenes.Game.Judging;
using MajdataPlay.Scenes.Game.Notes;
using MajdataPlay.Scenes.Game.Notes.Behaviours;
using MajdataPlay.Scenes.Game.Notes.Slide;
using MajdataPlay.Scenes.Game.Parsing;
using MajdataPlay.Scenes.Game.Utils;
using MajdataPlay.Settings;
using MajdataPlay.Tests.Game.Notes.PlayMode.Support;
using MajSimai;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

#nullable enable
namespace MajdataPlay.Tests.Game.Notes.PlayMode
{
    /// <summary>
    /// Pauses in the middle of slides that simulated fingers trace. The fingers go through the real touch mapper and the
    /// slides are built by the note loader.
    /// </summary>
    public sealed class PausedSlideTests
    {
        const float Frame = 1 / 60f;
        const float ReplaySec = 1.5f;
        const int WifiPrefabIndex = 36;
        const int ExtendSlidePrefabIndex = 42;

        static readonly string[] Shapes =
        {
            "1-5", "1-3", "1>5", "1pp3", "1V35", "1w5", "1-4[8:1]-7", "native 1-3[8:1]-5", "1d-5d", "1dw5d"
        };
        static readonly float[] Lengths = { .3f, .7f, 1.5f };
        static readonly float[] PausePoints = { .1f, .3f, .5f, .7f, .9f };

        /// <summary>What the player does after the menu.</summary>
        public enum Return
        {
            /// <summary>There is no pause.</summary>
            NoPause,
            /// <summary>The fingers follow the star from the start of the replay.</summary>
            FromReplay,
            /// <summary>The fingers follow the star in the last 0.3 s of the replay.</summary>
            Late,
            /// <summary>The fingers come back in the frame where judging continues.</summary>
            AtPause,
            /// <summary>The fingers come back 0.2 s after judging continued.</summary>
            AfterPause,
            /// <summary>The fingers never come back.</summary>
            Never
        }

        GameplayRig _rig = null!;
        NoteLoader _loader = null!;
        Camera _camera = null!;
        PointerInputState _pointers = null!;
        readonly bool[] _wasOn = new bool[33];
        (float?[] Radii, bool OuterAsSensor, bool Enhancement, float Edge, Vector4 SubScreen) _saved;

        IEnumerator Start(JudgeProfileOption profile)
        {
            _rig = new GameplayRig();
            NoteTestEnvironment.SetDeltaTime(Frame);
            yield return null;
            Assume.That(_rig.Runtime, Is.Not.Null, "The runtime database with the slide arrow prefab is required.");
            _rig.SetJudgeProfile(profile);
            SlideDataBuilder.InitializeSlideAreaLookup();
            _loader = _rig.Loader;
            _loader.notes = _rig.NoteManager.gameObject;
            var prefabs = new GameObject[ExtendSlidePrefabIndex + 1];
            prefabs[0] = _rig.CreateSlideTemplate("line3");
            prefabs[WifiPrefabIndex] = NoteTemplates.Wifi(_rig.Templates, _rig.StarTemplate);
            prefabs[ExtendSlidePrefabIndex] = NoteTemplates.ExtendSlide(_rig.Templates, _rig.StarTemplate);
            _loader.slidePrefab = prefabs;
            PrivateMember.SetField(_loader, "_poolManager", _rig.PoolManager);
            ResetLoader();
            SetUpTouchScreen();
        }

        void SetUpTouchScreen()
        {
            _saved = (new[]
            {
                ScreenTouchMapper.Override_TouchSimulationRadius, ScreenTouchMapper.Override_TouchAAreaExtraRadius,
                ScreenTouchMapper.Override_TouchBAreaExtraRadius, ScreenTouchMapper.Override_TouchCAreaExtraRadius,
                ScreenTouchMapper.Override_TouchDAreaExtraRadius, ScreenTouchMapper.Override_TouchEAreaExtraRadius
            }, ScreenTouchMapper.UseOuterTouchAsSensor, ScreenTouchMapper.UseGameplayTouchEnhancementFeatures,
                ScreenTouchMapper.TouchButtonRingEdge, ScreenTouchMapper.SubScreenEdge);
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
                    var area = _rig.Objects.Create($"Area {i}");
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
            Physics.SyncTransforms();
            ScreenTouchMapper.Init(mapping);
            var cameraObject = _rig.Objects.Create("TouchCamera");
            cameraObject.transform.position = new Vector3(0, 0, -10);
            _camera = cameraObject.AddComponent<Camera>();
            _camera.orthographic = true;
            _camera.orthographicSize = 7;
            _camera.targetTexture = _rig.Objects.Track(new RenderTexture(2048, 2048, 0));
            _camera.enabled = false;
            _pointers = new PointerInputState();
            Array.Clear(_wasOn, 0, _wasOn.Length);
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

        [TearDown]
        public void TearDown()
        {
            GamePause.IsReplaying = false;
            GamePause.HoldGraceEndSec = float.NegativeInfinity;
            if (_rig is null)
            {
                return;
            }
            if (_camera != null)
            {
                _camera.targetTexture = null;
                ScreenTouchMapper.Dispose();
                SetRadii(_saved.Radii);
                ScreenTouchMapper.UseOuterTouchAsSensor = _saved.OuterAsSensor;
                ScreenTouchMapper.UseGameplayTouchEnhancementFeatures = _saved.Enhancement;
                ScreenTouchMapper.TouchButtonRingEdge = _saved.Edge;
                ScreenTouchMapper.SubScreenEdge = _saved.SubScreen;
            }
            ResetLoader();
            _rig.Dispose();
            _rig = null!;
        }

        static List<SlideQueueInfo> SlideQueue() => PrivateMember.GetStaticField<List<SlideQueueInfo>>(typeof(NoteLoader), "_slideQueueInfos");

        static void ResetLoader()
        {
            SlideQueue().Clear();
            var noteIndex = PrivateMember.GetStaticField<Dictionary<int, int>>(typeof(NoteLoader), "_noteIndex");
            noteIndex.Clear();
            for (var key = 1; key <= 8; key++)
            {
                noteIndex[key] = 0;
            }
        }

        /// <summary>Builds a slide whose star starts at a time.</summary>
        SlideBase[] CreateSlide(string shape, float start, float length)
        {
            _loader.IsSimaiSlideTranslated = !shape.StartsWith("native ");
            var content = shape.Replace("native ", "") + "[8:1]";
            var slide = new SimaiNote
            {
                Type = SimaiNoteType.Slide, StartPosition = content[0] - '0', RawContent = content, SlideTime = length, SlideStartTime = start
            };
            var timing = new SimaiTimingPoint(start - .5, new[] { slide }, "test");
            var type = typeof(NoteLoader).GetNestedType("FoldedSimaiNote", BindingFlags.NonPublic)!;
            var note = Activator.CreateInstance(type, slide, null, 1)!;
            var eachNotes = new List<NotePoolingInfo?>();
            var count = SlideQueue().Count;
            if (shape.Contains('d'))
            {
                PrivateMember.Invoke(_loader, "CreateAlphaSlide", timing, note, eachNotes, new List<MajdataPlay.Scenes.Game.Notes.Touch.ITouchGroupInfoProvider>());
            }
            else
            {
                PrivateMember.Invoke(_loader, "CreateSlideGroup", timing, note, eachNotes);
            }
            return SlideQueue().Skip(count).Select(x => (SlideBase)x.SlideObject).ToArray();
        }

        void RegisterSlides()
        {
            _rig.SlideUpdater.AddSlideQueueInfos(SlideQueue());
            _rig.SlideUpdater.Init();
            _rig.SlideOKUpdater.Init();
        }

        /// <summary>Gets where the stars of a slide are, or where they will be.</summary>
        static Vector3[] StarsAt(SlideBase[] parts, float start, float length, float now)
        {
            var progress = Mathf.Clamp01((now - start) / length) * parts.Length;
            var part = Mathf.Min((int)progress, parts.Length - 1);
            // The areas between two keys are further inside than the star.
            return PrivateMember.Invoke<Vector3[]>(parts[part], "GetStarPositionsAt", progress - part)
                .Select(x => Vector3.ClampMagnitude((Vector2)x, 4.2f)).ToArray();
        }

        /// <summary>Sets the fingers of the next frame.</summary>
        void SetFingers(IReadOnlyList<Vector3> positions, int firstId)
        {
            _pointers.BeginFrame();
            for (var i = 0; i < positions.Count; i++)
            {
                _pointers.AddPointer(firstId + i, (Vector2)_camera.WorldToScreenPoint((Vector2)positions[i]), 0, false, _camera, 0);
            }
            _pointers.EndFrame();
            for (var i = 0; i < _wasOn.Length; i++)
            {
                var isOn = _pointers.Contacts.Any(x => (PointerContact.GetSensors(x.Areas) & (1UL << i)) != 0);
                _rig.SetSensor((SensorArea)i, _wasOn[i] ? SwitchStatus.On : SwitchStatus.Off, isOn ? SwitchStatus.On : SwitchStatus.Off);
                _wasOn[i] = isOn;
            }
            foreach (var contact in _pointers.Contacts)
            {
                _rig.AddContact(contact);
            }
        }

        static readonly Vector3[] NoFingers = Array.Empty<Vector3>();

        /// <summary>Plays one slide with a pause.</summary>
        /// <param name="lead">How many seconds the fingers are ahead of the star before the pause.</param>
        /// <param name="leadAfter">How many seconds they are ahead of it after the menu.</param>
        /// <param name="lift">How many seconds before the pause the fingers leave the slide, for example to press the button.</param>
        void Play(SlideBase[] parts, float start, float length, float pausePoint, float lead, float leadAfter, float lift, Return after)
        {
            var pausedAt = after == Return.NoPause ? float.PositiveInfinity : start + pausePoint * length;
            var now = start - .7f;
            for (; now < Mathf.Min(pausedAt, start + length + 1.2f); now += Frame)
            {
                SetFingers(now > pausedAt - lift ? NoFingers : Trace(now, start - .15f, lead), 10);
                _rig.Step(now);
            }
            if (after == Return.NoPause)
            {
                return;
            }
            // The pause is in the last frame that was judged.
            pausedAt = now - Frame;
            GamePause.IsReplaying = true;
            for (now = pausedAt - ReplaySec; now < pausedAt; now += Frame)
            {
                var from = after == Return.FromReplay ? start - .15f : after == Return.Late ? pausedAt - .3f : float.PositiveInfinity;
                SetFingers(Trace(now, from, leadAfter), 20);
                _rig.StepReplay(now);
            }
            GamePause.IsReplaying = false;
            GamePause.HoldGraceEndSec = pausedAt + GamePause.HoldGraceSec;
            for (now = pausedAt; now < start + length + 1.2f; now += Frame)
            {
                var from = after == Return.Never ? float.PositiveInfinity : after == Return.AfterPause ? pausedAt + .2f : start - .15f;
                SetFingers(Trace(now, from, leadAfter), 20);
                _rig.Step(now);
            }

            Vector3[] Trace(float seconds, float from, float ahead) =>
                seconds < from || seconds > Mathf.Max(start + length, float.IsInfinity(from) ? 0 : from) + .25f
                    ? NoFingers
                    : StarsAt(parts, start, length, seconds + ahead);
        }

        static JudgeGrade ResultOf(SlideBase[] parts) => PrivateMember.GetField<JudgeGrade>(parts[^1], "JudgeResult");

        /// <summary>Whether the slide ran out of time before all of its areas were traced.</summary>
        static bool IsLost(SlideBase[] parts) => parts[^1].QueueRemaining > 0;

        static int CountArrows(SlideBase slide) =>
            PrivateMember.GetField<IEnumerable<SpriteRenderer>>(slide, "SlideBarRenderers")
                .Count(x => x.enabled && x.gameObject.layer != MajEnv.HIDDEN_LAYER && x.color.a > 0);

        [UnityTest]
        public IEnumerator TracedArrows_StayHiddenInTheReplay([Values("1-5", "1w5")] string shape)
        {
            yield return Start(JudgeProfileOption.TouchScreen);
            var parts = CreateSlide(shape, 3, 1);
            RegisterSlides();
            yield return null;
            var now = 2f;
            for (; now < 2.8f; now += Frame)
            {
                SetFingers(NoFingers, 10);
                _rig.Step(now);
            }
            var all = CountArrows(parts[0]);
            for (; now < 3.6f; now += Frame)
            {
                SetFingers(StarsAt(parts, 3, 1, now), 10);
                _rig.Step(now);
            }
            var left = CountArrows(parts[0]);
            Assert.That(left, Is.LessThan(all).And.GreaterThan(0), $"{parts[0].QueueRemaining} areas, {parts[0].State}, " +
                string.Join(", ", PrivateMember.GetField<IEnumerable<SpriteRenderer>>(parts[0], "SlideBarRenderers").Select(x => $"{x.enabled} {x.gameObject.layer} {x.color.a}")));
            GamePause.IsReplaying = true;
            for (var replay = now - ReplaySec; replay < now; replay += Frame)
            {
                SetFingers(NoFingers, 20);
                _rig.StepReplay(replay);
                Assert.That(CountArrows(parts[0]), Is.LessThanOrEqualTo(left), $"at {replay:F2} s");
            }
            Assert.That(CountArrows(parts[0]), Is.EqualTo(left));
        }

        /// <summary>Checks that the pause itself gives nothing: neither the last area, nor a slide that nobody traces.</summary>
        [UnityTest]
        public IEnumerator Slides_AreNotDoneByAPause([ValueSource(nameof(Shapes))] string shape,
            [Values(JudgeProfileOption.Arcade, JudgeProfileOption.TouchScreen, JudgeProfileOption.Mobile)] JudgeProfileOption profile)
        {
            yield return Start(profile);
            var started = CreateSlide(shape, 3, 1);
            var untouched = CreateSlide(shape, 10, 1);
            var followed = CreateSlide(shape, 17, 1);
            RegisterSlides();
            yield return null;
            Play(started, 3, 1, .5f, 0, 0, 0, Return.Never);
            Assert.That(IsLost(started), Is.True, "started before the pause, then left");
            Play(untouched, 10, 1, .5f, 0, 0, 5, Return.Never);
            Assert.That(untouched[^1].QueueRemaining, Is.EqualTo(PrivateMember.GetField<int>(untouched[^1], "JudgeQueueLength")), "never touched");
            // The star reaches the end during the replay with the fingers on it, but judging continues without them.
            var now = 16.3f;
            for (; now < 18.1f; now += Frame)
            {
                SetFingers(now < 17.5f ? StarsAt(followed, 17, 1, now) : NoFingers, 10);
                _rig.Step(now);
            }
            GamePause.IsReplaying = true;
            for (var replay = now - ReplaySec; replay < now; replay += Frame)
            {
                SetFingers(StarsAt(followed, 17, 1, replay), 20);
                _rig.StepReplay(replay);
            }
            GamePause.IsReplaying = false;
            SetFingers(NoFingers, 20);
            _rig.Step(now);
            Assert.That(followed[^1].QueueRemaining, Is.EqualTo(1), "only the last area is left");
            if (shape.Contains('d'))
            {
                // A new finger does not press the larger area between two keys by itself.
                yield break;
            }
            SetFingers(StarsAt(followed, 17, 1, 19), 30);
            _rig.Step(now + Frame);
            Assert.That(followed[^1].QueueRemaining, Is.Zero);
        }

        /// <summary>Compares slides with a pause to the same slides without one.</summary>
        [UnityTest]
        [Timeout(1800000)]
        public IEnumerator Slides_AreNotLostByAPause([Values(JudgeProfileOption.Arcade, JudgeProfileOption.TouchScreen, JudgeProfileOption.Mobile)] JudgeProfileOption profile)
        {
            var returns = new[] { Return.NoPause, Return.FromReplay, Return.Late, Return.AtPause, Return.AfterPause };
            var lost = new Dictionary<(string Kind, Return After), (int Lost, int Bad, int Count)>();
            var failures = new List<string>();
            foreach (var shape in Shapes)
            {
                yield return Start(profile);
                var plays = new List<(SlideBase[] Parts, float Start, float Length, float Point, float Lead, float LeadAfter, float Lift, Return After)>();
                foreach (var length in Lengths)
                {
                    foreach (var (lead, leadAfter) in new[] { (0, 0), (.1f, -.1f), (-.1f, .1f) })
                    {
                        Add(length, 0, lead, lead, 0, Return.NoPause);
                        foreach (var point in PausePoints)
                        {
                            foreach (var lift in new[] { 0, .2f, .4f })
                            {
                                foreach (var after in returns.Skip(1))
                                {
                                    Add(length, point, lead, leadAfter, lift, after);
                                }
                            }
                        }
                    }
                }
                RegisterSlides();
                yield return null;
                var isDoneWithoutPause = false;
                foreach (var play in plays)
                {
                    Play(play.Parts, play.Start, play.Length, play.Point, play.Lead, play.LeadAfter, play.Lift, play.After);
                    var isLost = IsLost(play.Parts);
                    var isBad = isLost || ResultOf(play.Parts) is JudgeGrade.LateGood or JudgeGrade.FastGood or JudgeGrade.Miss;
                    var kinds = new List<string> { "all", shape, $"{play.Length} s" };
                    if (play.After == Return.NoPause)
                    {
                        isDoneWithoutPause = !isLost;
                    }
                    else
                    {
                        // Without a finger before the end of the replay the slide keeps the progress of the pause.
                        var isTouched = play.After is Return.FromReplay or Return.Late || play.Point * play.Length - play.Lift > .05f;
                        if (isLost && isDoneWithoutPause && isTouched)
                        {
                            failures.Add($"{shape} {play.Length} s, pause at {play.Point:P0}, lead {play.Lead} then {play.LeadAfter}, lifted {play.Lift} s before, {play.After}");
                        }
                        kinds.AddRange(new[] { $"pause at {play.Point:P0}", $"lead {play.Lead} then {play.LeadAfter}", $"lifted {play.Lift} s before" });
                        kinds.Add(isTouched ? "touched before judging continues" : "not touched before judging continues");
                    }
                    foreach (var kind in kinds)
                    {
                        lost.TryGetValue((kind, play.After), out var sum);
                        lost[(kind, play.After)] = (sum.Lost + (isLost ? 1 : 0), sum.Bad + (isBad ? 1 : 0), sum.Count + 1);
                    }
                }
                TearDown();

                void Add(float length, float point, float lead, float leadAfter, float lift, Return after)
                {
                    var start = 3 + plays.Count * 5f;
                    plays.Add((CreateSlide(shape, start, length), start, length, point, lead, leadAfter, lift, after));
                }
            }
            var table = new StringBuilder($"PAUSED {profile}: lost slides, and Good or worse | {string.Join(" | ", returns)}\n");
            foreach (var kind in lost.Keys.Select(x => x.Kind).Distinct())
            {
                table.AppendLine($"{kind} | {string.Join(" | ", returns.Select(x => lost.TryGetValue((kind, x), out var sum) ? $"{sum.Lost} {sum.Bad} of {sum.Count}" : "-"))}");
            }
            TestContext.WriteLine(table);
            Assert.That(failures, Is.Empty, $"{failures.Count}\n" + string.Join("\n", failures.Take(60)));
        }
    }
}
#endif

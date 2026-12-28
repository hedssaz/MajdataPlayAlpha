using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using MajdataPlay.Import;
using MajdataPlay.IO.Storage;
using MajdataPlay.Scenes.Game;
using MajdataPlay.Tests;
using MajdataPlay.Tests.Game.Misc.Support;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;

#nullable enable
namespace MajdataPlay.Tests.Game.Misc.Import
{
    /// <summary>
    /// Covers the archive and directory import layouts of <see cref="ChartImporter"/> with temporary chart roots. The scene
    /// switching driver of the importer is not exercised; the import steps are invoked directly.
    /// </summary>
    public class ChartImporterTests
    {
        /// <summary>The temporary storage for the test.</summary>
        private TemporaryDirectory _temporary = null!;

        /// <summary>The scope restoring the application directories.</summary>
        private MajEnvScope _environment = null!;

        /// <summary>The objects created by the test.</summary>
        private TestObjects _objects = null!;

        /// <summary>The scene switcher instance before the test.</summary>
        private SceneSwitcher? _savedSwitcher;

        /// <summary>The import root before the test.</summary>
        private StorageDirectory? _savedImportRoot;

        /// <summary>The loading text shown by the fake scene switcher.</summary>
        private TextMeshProUGUI _loadingText = null!;

        /// <summary>The chart root of the temporary layout.</summary>
        private StorageDirectory _chartRoot = null!;

        /// <summary>The import collection of the temporary layout.</summary>
        private StorageDirectory _importRoot = null!;

        /// <summary>Creates a temporary layout and a scene switcher that only records loading text.</summary>
        [SetUp]
        public void SetUp()
        {
            _temporary = new TemporaryDirectory();
            _environment = new MajEnvScope();
            _environment.UseTemporaryLayout(_temporary);
            _chartRoot = MajEnv.ChartDirectory;
            _importRoot = _chartRoot.CreateDirectory("Import");
            _objects = new TestObjects();
            _savedSwitcher = Majdata<SceneSwitcher>.Instance;
            _savedImportRoot = PrivateMember.GetStaticField<StorageDirectory?>(typeof(ChartImporter), "s_importRoot");
            var switcher = _objects.Add<SceneSwitcher>();
            _loadingText = _objects.Add<TextMeshProUGUI>("Loading");
            PrivateMember.SetField(switcher, "_loadingText", _loadingText);
            Majdata<SceneSwitcher>.Free();
            Majdata<SceneSwitcher>.Instance = switcher;
            PrivateMember.SetStaticField(typeof(ChartImporter), "s_importRoot", _importRoot);
            DrainQueue();
        }

        /// <summary>Restores the importer, scene switcher and directories.</summary>
        [TearDown]
        public void TearDown()
        {
            DrainQueue();
            PrivateMember.SetStaticField(typeof(ChartImporter), "s_importRoot", _savedImportRoot);
            Majdata<SceneSwitcher>.Free();
            if (_savedSwitcher is not null)
            {
                Majdata<SceneSwitcher>.Instance = _savedSwitcher;
            }
            _objects.Dispose();
            _environment.Dispose();
            _temporary.Dispose();
        }

        /// <summary>Gets the number of queued imports.</summary>
        /// <returns>The queue length.</returns>
        private static int QueueCount()
        {
            var queue = PrivateMember.GetStaticField<ICollection>(typeof(ChartImporter), "s_pendingImportTasks");
            return queue.Count;
        }

        /// <summary>Removes every queued import.</summary>
        private static void DrainQueue()
        {
            var queue = PrivateMember.GetStaticField<object>(typeof(ChartImporter), "s_pendingImportTasks");
            var tryDequeue = queue.GetType().GetMethod("TryDequeue")!;
            var arguments = new object?[] { null };
            while ((bool)tryDequeue.Invoke(queue, arguments)!)
            {
            }
        }

        /// <summary>Invokes a private import step and waits for it.</summary>
        /// <param name="name">The method name.</param>
        /// <param name="arguments">The method arguments.</param>
        /// <returns>The completed step.</returns>
        private static async UniTask InvokeStepAsync(string name, params object?[] arguments)
        {
            var step = (ValueTask)PrivateMember.InvokeStatic(typeof(ChartImporter), name, arguments)!;
            await step;
        }

        /// <summary>Creates a ZIP archive file from name/content pairs.</summary>
        /// <param name="name">The archive file name.</param>
        /// <param name="entries">The entry names and their text contents; null content creates a directory entry.</param>
        /// <returns>The archive entry.</returns>
        private FileSystemEntry CreateArchive(string name, params (string Name, string? Content)[] entries)
        {
            using var memory = new MemoryStream();
            using (var archive = new ZipArchive(memory, ZipArchiveMode.Create, true))
            {
                foreach (var (entryName, content) in entries)
                {
                    var entry = archive.CreateEntry(entryName);
                    if (content is null)
                    {
                        continue;
                    }
                    using var writer = new StreamWriter(entry.Open());
                    writer.Write(content);
                }
            }
            var file = _temporary.Directory.CreateFile(name);
            file.WriteAllBytes(memory.ToArray());
            return FileSystem.GetEntry(file.Location)!;
        }

        /// <summary>Checks that an archive containing one chart at its root is imported into the Import collection.</summary>
        /// <returns>The test coroutine.</returns>
        [UnityTest]
        public IEnumerator ImportArchive_RootChart()
        {
            return UniTask.ToCoroutine(async () =>
            {
                var archive = CreateArchive("Song.zip", ("maidata.txt", ChartFixture.CreateMaidata("Song")), ("track.mp3", "audio"), ("bg.png", "cover"));

                await InvokeStepAsync("ImportArchiveAsync", archive);

                var chart = _importRoot.FindDirectory("Song");
                Assert.That(chart, Is.Not.Null);
                Assert.That(chart!.FindFile("maidata.txt"), Is.Not.Null);
                Assert.That(chart.FindFile("track.mp3")!.ReadAllText(), Is.EqualTo("audio"));
                Assert.That(chart.FindFile("bg.png"), Is.Not.Null);
                Assert.That(MajEnv.TempDirectory.EnumerateEntries(), Is.Empty);
                Assert.That(_loadingText.text, Does.StartWith("Importing..."));
                Assert.That(_temporary.Directory.FindFile("Song.zip"), Is.Not.Null);
            });
        }

        /// <summary>Checks that chart folders directly inside an archive go to the Import collection and grouped charts to a named collection.</summary>
        /// <returns>The test coroutine.</returns>
        [UnityTest]
        public IEnumerator ImportArchive_ChartAndCollectionLayouts()
        {
            return UniTask.ToCoroutine(async () =>
            {
                var archive = CreateArchive("Pack.adx",
                    ("Single/", null),
                    ("Single/maidata.txt", ChartFixture.CreateMaidata("Single")),
                    ("Single/track.ogg", "a"),
                    ("Pack/C1/maidata.txt", ChartFixture.CreateMaidata("C1")),
                    ("Pack/C1/track.mp3", "b"),
                    ("Pack/C2/maidata.txt", ChartFixture.CreateMaidata("C2")),
                    ("Pack/C2/TRACK.WAV", "c"),
                    ("Pack/NotAChart/readme.txt", "d"),
                    ("Empty/readme.txt", "e"),
                    (".hidden/maidata.txt", ChartFixture.CreateMaidata("Hidden")),
                    (".hidden/track.mp3", "f"));

                await InvokeStepAsync("ImportArchiveAsync", archive);

                Assert.That(_importRoot.FindDirectory("Single"), Is.Not.Null);
                var pack = _chartRoot.FindDirectory("Pack");
                Assert.That(pack, Is.Not.Null);
                Assert.That(pack!.FindDirectory("C1"), Is.Not.Null);
                Assert.That(pack.FindDirectory("C2"), Is.Not.Null);
                Assert.That(pack.FindDirectory("NotAChart"), Is.Null);
                Assert.That(_chartRoot.FindDirectory("Empty"), Is.Null);
                Assert.That(_importRoot.FindDirectory(".hidden"), Is.Null);
            });
        }

        /// <summary>Checks that an archive entry escaping the extraction directory aborts the import and leaves no files behind.</summary>
        /// <returns>The test coroutine.</returns>
        [UnityTest]
        public IEnumerator ImportArchive_RejectsTraversal()
        {
            return UniTask.ToCoroutine(async () =>
            {
                var archive = CreateArchive("Evil.zip", ("maidata.txt", ChartFixture.CreateMaidata("Evil")), ("../escaped.txt", "x"));
                var failure = default(Exception);

                try
                {
                    await InvokeStepAsync("ImportArchiveAsync", archive);
                }
                catch (Exception exception)
                {
                    failure = exception;
                }

                Assert.That(failure, Is.InstanceOf<IOException>());
                Assert.That(MajEnv.TempDirectory.EnumerateEntries(), Is.Empty);
                Assert.That(MajEnv.CacheDirectory.FindFile("escaped.txt"), Is.Null);
                Assert.That(_importRoot.EnumerateEntries(), Is.Empty);
            });
        }

        /// <summary>Checks that unsupported or vanished archives are skipped.</summary>
        /// <returns>The test coroutine.</returns>
        [UnityTest]
        public IEnumerator ImportArchive_SkipsUnsupportedAndMissingFiles()
        {
            return UniTask.ToCoroutine(async () =>
            {
                var unsupported = CreateArchive("Song.rar", ("maidata.txt", ChartFixture.CreateMaidata("Song")), ("track.mp3", "a"));
                var vanished = CreateArchive("Gone.zip", ("maidata.txt", ChartFixture.CreateMaidata("Gone")), ("track.mp3", "a"));
                _temporary.Directory.FindFile("Gone.zip")!.Delete();

                await InvokeStepAsync("ImportArchiveAsync", unsupported);
                await InvokeStepAsync("ImportArchiveAsync", vanished);

                Assert.That(_importRoot.EnumerateEntries(), Is.Empty);
                Assert.That(MajEnv.TempDirectory.EnumerateEntries(), Is.Empty);
            });
        }

        /// <summary>Gets the folder of the game with the given name.</summary>
        private static StorageDirectory? GameFolder(string name) => MajEnv.RootDirectory.FindDirectory(name);

        /// <summary>Puts an archive where iOS leaves a shared one.</summary>
        /// <returns>Its path.</returns>
        private string ShareArchive(string name, params (string Name, string? Content)[] entries)
        {
            var archive = CreateArchive(name, entries);
            return FileSystem.File.Move(archive.Location, MajEnv.RootDirectory.CreateDirectory(ChartImporter.QueueDirectoryName).Location, name).Location;
        }

        /// <summary>Imports what is queued.</summary>
        /// <returns>The messages for the player.</returns>
        private static async UniTask<string[]> ImportQueuedAsync()
        {
            var problems = PrivateMember.GetStaticField<List<string>>(typeof(ChartImporter), "s_problems");
            problems.Clear();
            LogAssert.ignoreFailingMessages = true;
            await InvokeStepAsync("ImportPendingAsync");
            LogAssert.ignoreFailingMessages = false;
            Assert.That(MajEnv.TempDirectory.EnumerateEntries(), Is.Empty);
            return problems.ToArray();
        }

        /// <summary>Checks that a shared archive is deleted only after its charts are imported.</summary>
        /// <returns>The test coroutine.</returns>
        [UnityTest]
        public IEnumerator SharedArchive_IsDeletedWhenItIsImported()
        {
            return UniTask.ToCoroutine(async () =>
            {
                var path = ShareArchive("Song.zip", ("maidata.txt", ChartFixture.CreateMaidata("Song")), ("track.mp3", "audio"));
                Assert.That(ChartImporter.AddSharedArchive(path), Is.True);
                Assert.That(ChartImporter.AddSharedArchive(path + "x"), Is.False);
                ChartImporter.QueueInterruptedImports();
                Assert.That(QueueCount(), Is.EqualTo(1), "it was shared in this session");
                Assert.That(File.Exists(path), Is.True);

                Assert.That(await ImportQueuedAsync(), Is.Empty);

                Assert.That(_importRoot.FindDirectory("Song"), Is.Not.Null);
                Assert.That(GameFolder(ChartImporter.QueueDirectoryName), Is.Null);
                Assert.That(GameFolder(ChartImporter.FailedDirectoryName), Is.Null);
            });
        }

        /// <summary>Checks that an unreadable archive stays, is tried once more at the next start and then left to the player.</summary>
        /// <returns>The test coroutine.</returns>
        [UnityTest]
        public IEnumerator SharedArchive_IsKeptAfterAFailure()
        {
            return UniTask.ToCoroutine(async () =>
            {
                var path = ShareArchive("Broken.zip");
                File.WriteAllText(path, "not an archive");
                ChartImporter.AddSharedArchive(path);

                Assert.That(await ImportQueuedAsync(), Is.EqualTo(new[] { "MAJTEXT_IMPORT_FAILED".i18n("Broken.zip"), "MAJTEXT_IMPORT_RETRY".i18n() }));
                Assert.That(File.ReadAllText(path), Is.EqualTo("not an archive"));

                ChartImporter.QueueInterruptedImports();
                Assert.That(QueueCount(), Is.EqualTo(1));
                Assert.That(GameFolder(ChartImporter.FailedDirectoryName)!.FindFile("Broken.zip"), Is.Not.Null, "moved before the try, which may stop the game");
                Assert.That(await ImportQueuedAsync(), Is.EqualTo(new[] { "MAJTEXT_IMPORT_FAILED".i18n("Broken.zip"), "MAJTEXT_IMPORT_KEPT".i18n(ChartImporter.FailedDirectoryName) }));

                ChartImporter.QueueInterruptedImports();
                Assert.That(QueueCount(), Is.Zero, "no third try");
                Assert.That(GameFolder(ChartImporter.FailedDirectoryName)!.FindFile("Broken.zip")!.ReadAllText(), Is.EqualTo("not an archive"));
            });
        }

        /// <summary>Checks that an import that was stopped in the middle is completed at the next start, without second copies.</summary>
        /// <returns>The test coroutine.</returns>
        [UnityTest]
        public IEnumerator SharedArchive_CompletesAnInterruptedImport()
        {
            return UniTask.ToCoroutine(async () =>
            {
                ShareArchive("Pack.zip",
                    ("A/maidata.txt", ChartFixture.CreateMaidata("A")), ("A/track.mp3", "a"),
                    ("B/maidata.txt", ChartFixture.CreateMaidata("B")), ("B/track.mp3", "b"),
                    ("C/maidata.txt", ChartFixture.CreateMaidata("C")), ("C/track.mp3", "c"));
                // The first chart is imported, the second one was being copied. There is another chart named C.
                var first = _importRoot.CreateDirectory("A");
                first.CreateFile("maidata.txt").WriteAllText(ChartFixture.CreateMaidata("A"));
                first.CreateFile("track.mp3").WriteAllText("a");
                _importRoot.CreateDirectory(".importing").CreateFile("maidata.txt").WriteAllText("half");
                _importRoot.CreateDirectory("C").CreateFile("track.mp3").WriteAllText("another one");

                ChartImporter.QueueInterruptedImports();
                Assert.That(await ImportQueuedAsync(), Is.Empty);

                Assert.That(_importRoot.EnumerateEntries().Select(x => x.Name), Is.EquivalentTo(new[] { "A", "B", "C", "C (1)" }));
                Assert.That(_importRoot.FindDirectory("B")!.FindFile("track.mp3")!.ReadAllText(), Is.EqualTo("b"));
                Assert.That(_importRoot.FindDirectory("C")!.FindFile("track.mp3")!.ReadAllText(), Is.EqualTo("another one"));
                Assert.That(GameFolder(ChartImporter.QueueDirectoryName), Is.Null);
                Assert.That(GameFolder(ChartImporter.FailedDirectoryName), Is.Null);
            });
        }

        /// <summary>Checks that an archive without a chart is left to the player at once.</summary>
        /// <returns>The test coroutine.</returns>
        [UnityTest]
        public IEnumerator SharedArchive_WithoutAChartIsKept()
        {
            return UniTask.ToCoroutine(async () =>
            {
                ChartImporter.AddSharedArchive(ShareArchive("Notes.zip", ("readme.txt", "x")));

                Assert.That(await ImportQueuedAsync(), Is.EqualTo(new[] { "MAJTEXT_IMPORT_NO_CHART".i18n("Notes.zip"), "MAJTEXT_IMPORT_KEPT".i18n(ChartImporter.FailedDirectoryName) }));

                Assert.That(GameFolder(ChartImporter.QueueDirectoryName), Is.Null);
                Assert.That(GameFolder(ChartImporter.FailedDirectoryName)!.FindFile("Notes.zip"), Is.Not.Null);
                ChartImporter.QueueInterruptedImports();
                Assert.That(QueueCount(), Is.Zero);
            });
        }

        /// <summary>Checks that a file of the player is never deleted, and a copy of one always.</summary>
        /// <param name="isReadable">Whether the archive can be imported.</param>
        /// <returns>The test coroutine.</returns>
        [UnityTest]
        public IEnumerator Import_KeepsFilesOfThePlayerAndDeletesCopies([Values] bool isReadable)
        {
            return UniTask.ToCoroutine(async () =>
            {
                var paths = new[] { "Own.zip", "Copy.zip" }.Select(name =>
                {
                    var path = CreateArchive(name, ("maidata.txt", ChartFixture.CreateMaidata("Song")), ("track.mp3", "audio")).Location;
                    if (!isReadable)
                    {
                        File.WriteAllText(path, "not an archive");
                    }
                    return path;
                }).ToArray();
                ChartImporter.AddImportTask(paths[0]);
                ChartImporter.AddSharedArchive(paths[1]);

                Assert.That((await ImportQueuedAsync()).Length, Is.EqualTo(isReadable ? 0 : 2));

                Assert.That(File.Exists(paths[0]), Is.True);
                Assert.That(File.Exists(paths[1]), Is.False);
            });
        }

        /// <summary>
        /// Checks that an import ends a pause, because the transition to the next scene never ends while the time stands
        /// still, and that the app losing the focus does not pause the play again.
        /// </summary>
        [Test]
        public void Import_EndsThePauseOfASong()
        {
            var game = _objects.Add<GamePlayManager>();
            var savedGame = Majdata<GamePlayManager>.Instance;
            var savedScene = SceneSwitcher.CurrentScene;
            var timeScale = Time.timeScale;
            try
            {
                Majdata<GamePlayManager>.Free();
                Majdata<GamePlayManager>.Instance = game;
                PrivateMember.SetStaticProperty(typeof(SceneSwitcher), nameof(SceneSwitcher.CurrentScene), MajScenes.Game);
                PrivateMember.SetProperty(game, nameof(GamePlayManager.IsPaused), true);
                Time.timeScale = 0;

                // The switcher of this test can not change the scene.
                var import = (ValueTask)PrivateMember.InvokeStatic(typeof(ChartImporter), "Import")!;
                Assert.That(import.IsFaulted, Is.True);
                Assert.That(import.AsTask().Exception, Is.Not.Null);

                Assert.That(Time.timeScale, Is.EqualTo(1f));
                game.Pause();
                Assert.That(Time.timeScale, Is.EqualTo(1f));
            }
            finally
            {
                Time.timeScale = timeScale;
                PrivateMember.SetStaticProperty(typeof(SceneSwitcher), nameof(SceneSwitcher.CurrentScene), savedScene);
                Majdata<GamePlayManager>.Free();
                if (savedGame != null)
                {
                    Majdata<GamePlayManager>.Instance = savedGame;
                }
            }
        }

        /// <summary>Checks that importing the same chart twice keeps both copies under distinct names.</summary>
        /// <returns>The test coroutine.</returns>
        [UnityTest]
        public IEnumerator ImportDirectory_ChartDirectoryIsCopiedUniquely()
        {
            return UniTask.ToCoroutine(async () =>
            {
                var source = ChartFixture.CreateChart(_temporary.Directory, "Source", "Source");
                var entry = FileSystem.GetEntry(source.Location)!;

                await InvokeStepAsync("ImportDirectoryAsync", entry);
                await InvokeStepAsync("ImportDirectoryAsync", entry);
                await InvokeStepAsync("ImportDirectoryAsync", entry);

                Assert.That(_importRoot.FindDirectory("Source"), Is.Not.Null);
                Assert.That(_importRoot.FindDirectory("Source (1)"), Is.Not.Null);
                Assert.That(_importRoot.FindDirectory("Source (2)")!.FindFile("track.mp3"), Is.Not.Null);
                Assert.That(source.Exists, Is.True);
            });
        }

        /// <summary>Checks that a queued folder holding charts and collections follows the archive layout rules.</summary>
        /// <returns>The test coroutine.</returns>
        [UnityTest]
        public IEnumerator ImportDirectory_ContainerLayout()
        {
            return UniTask.ToCoroutine(async () =>
            {
                var container = _temporary.Directory.CreateDirectory("Container");
                ChartFixture.CreateChart(container, "Loose", "Loose");
                var collection = container.CreateDirectory("Collection");
                ChartFixture.CreateChart(collection, "Inner", "Inner");
                ChartFixture.CreateChart(collection, "NoTrack", "NoTrack", trackName: null);
                ChartFixture.CreateChart(container, ".dot", "Dot");
                _chartRoot.CreateDirectory("Collection").CreateDirectory("Existing");

                await InvokeStepAsync("ImportDirectoryAsync", FileSystem.GetEntry(container.Location)!);

                Assert.That(_importRoot.FindDirectory("Loose"), Is.Not.Null);
                var target = _chartRoot.FindDirectory("Collection")!;
                Assert.That(target.FindDirectory("Inner"), Is.Not.Null);
                Assert.That(target.FindDirectory("Existing"), Is.Not.Null);
                Assert.That(target.FindDirectory("NoTrack"), Is.Null);
                Assert.That(_importRoot.FindDirectory(".dot"), Is.Null);
            });
        }

        /// <summary>Checks the chart directory detection rules.</summary>
        [Test]
        public void IsChartDirectory_RequiresChartAndTrack()
        {
            var complete = ChartFixture.CreateChart(_temporary.Directory, "Complete", "Complete", trackName: "Track.Opus");
            var noTrack = ChartFixture.CreateChart(_temporary.Directory, "NoTrack", "NoTrack", trackName: null);
            var noChart = ChartFixture.CreateChart(_temporary.Directory, "NoChart", "NoChart", withMaidata: false);
            noChart.CreateDirectory("maidata.txt");

            Assert.That(PrivateMember.InvokeStatic<bool>(typeof(ChartImporter), "IsChartDirectory", complete), Is.True);
            Assert.That(PrivateMember.InvokeStatic<bool>(typeof(ChartImporter), "IsChartDirectory", noTrack), Is.False);
            Assert.That(PrivateMember.InvokeStatic<bool>(typeof(ChartImporter), "IsChartDirectory", noChart), Is.False);
        }

        /// <summary>Checks that hidden and dot-prefixed entries are excluded.</summary>
        [Test]
        public void IsExcluded_SkipsHiddenEntries()
        {
            var visible = new FileSystemEntry("C:/x/Visible", "Visible", true);
            var dotted = new FileSystemEntry("C:/x/.git", ".git", true);
            var hidden = new FileSystemEntry("C:/x/Hidden", "Hidden", true, isHidden: true);
            var system = new FileSystemEntry("C:/x/System", "System", true, isSystem: true);

            Assert.That(PrivateMember.InvokeStatic<bool>(typeof(ChartImporter), "IsExcluded", visible), Is.False);
            Assert.That(PrivateMember.InvokeStatic<bool>(typeof(ChartImporter), "IsExcluded", dotted), Is.True);
            Assert.That(PrivateMember.InvokeStatic<bool>(typeof(ChartImporter), "IsExcluded", hidden), Is.True);
            Assert.That(PrivateMember.InvokeStatic<bool>(typeof(ChartImporter), "IsExcluded", system), Is.True);
        }

        /// <summary>Checks that existing paths are queued and missing paths are ignored.</summary>
        [Test]
        public void AddImportTask_QueuesExistingEntries()
        {
            var file = _temporary.WriteText("queued.zip", "x");

            ChartImporter.AddImportTask(file.Location);
            ChartImporter.AddImportTask(Path.Combine(_temporary.Location, "missing.zip"));

            Assert.That(QueueCount(), Is.EqualTo(1));
        }

        /// <summary>Checks that the update hook does not start an import while the empty scene is active or nothing is queued.</summary>
        [Test]
        public void OnUpdate_WaitsForQueueAndScene()
        {
            var savedScene = SceneSwitcher.CurrentScene;
            try
            {
                ChartImporter.OnUpdate();
                Assert.That(PrivateMember.GetStaticField<ValueTask>(typeof(ChartImporter), "s_importTask").IsCompleted, Is.True);

                PrivateMember.SetStaticProperty(typeof(SceneSwitcher), nameof(SceneSwitcher.CurrentScene), MajScenes.Empty);
                ChartImporter.AddImportTask(_temporary.WriteText("queued.zip", "x").Location);
                ChartImporter.OnUpdate();

                Assert.That(QueueCount(), Is.EqualTo(1));
                Assert.That(PrivateMember.GetStaticField<ValueTask>(typeof(ChartImporter), "s_importTask").IsCompleted, Is.True);
            }
            finally
            {
                PrivateMember.SetStaticProperty(typeof(SceneSwitcher), nameof(SceneSwitcher.CurrentScene), savedScene);
            }
        }

        /// <summary>Checks that startup completes immediately when nothing is queued.</summary>
        /// <returns>The test coroutine.</returns>
        [UnityTest]
        public IEnumerator OnStartAsync_WithoutQueue_Completes()
        {
            return UniTask.ToCoroutine(async () =>
            {
                var task = ChartImporter.OnStartAsync();

                Assert.That(task.IsCompleted, Is.True);
                await task;
            });
        }

        /// <summary>Checks that cleanup helpers ignore missing targets.</summary>
        [Test]
        public void CleanupHelpers_IgnoreMissingTargets()
        {
            var missingDirectory = new StorageDirectory(_temporary.Directory.FileSystem, Path.Combine(_temporary.Location, "missing"));
            var existing = _temporary.Directory.CreateDirectory("existing");
            existing.CreateFile("file.txt");
            var file = _temporary.WriteText("delete.txt", "x");

            Assert.DoesNotThrow(() => PrivateMember.InvokeStatic(typeof(ChartImporter), "TryDeleteDirectory", missingDirectory));
            PrivateMember.InvokeStatic(typeof(ChartImporter), "TryDeleteDirectory", existing);
            Assert.DoesNotThrow(() => PrivateMember.InvokeStatic(typeof(ChartImporter), "TryDeleteFile", Path.Combine(_temporary.Location, "missing.txt")));
            PrivateMember.InvokeStatic(typeof(ChartImporter), "TryDeleteFile", file.Location);

            Assert.That(existing.Exists, Is.False);
            Assert.That(file.Exists, Is.False);
        }
    }
}

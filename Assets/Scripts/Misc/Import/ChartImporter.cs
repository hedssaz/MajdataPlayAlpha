#if UNITY_ANDROID && !UNITY_EDITOR
#define ANDROID_RUNTIME
#endif
using Cysharp.Threading.Tasks;
using MajdataPlay.Diagnostics;
using MajdataPlay.IO.Storage;
using MajdataPlay.Scenes.Game;
using MajdataPlay.Utils;
#if UNITY_ANDROID
using MajdataPlay.Platform.Android;
using MajdataPlay.Platform.Android.Runtime;
using MajdataPlay.Platform.Android.Runtime.Bindings.Android.Content;
using JavaUri = MajdataPlay.Platform.Android.Runtime.Bindings.Android.Net.Uri;
using MajdataPlay.Platform.Android.Storage;
#endif
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
#if UNITY_IOS && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif
using System.Threading.Tasks;
using UnityEngine;

#nullable enable
namespace MajdataPlay.Import
{
    internal static class ChartImporter
    {
        /// <summary>Retains the collection handle receiving charts without an explicit collection.</summary>
        private static StorageDirectory s_importRoot = null!;
        private static ValueTask s_importTask = UniTask.CompletedTask;
        private static readonly ConcurrentQueue<PendingImport> s_pendingImportTasks = new ConcurrentQueue<PendingImport>();

        /// <summary>Counts the charts copied by the running import.</summary>
        private static int s_importedCharts = 0;

        /// <summary>Collects the messages about entries of the running import that added no chart.</summary>
        private static readonly List<string> s_problems = new();

        /// <summary>Holds the names of opened files that could not be copied from their owner.</summary>
        private static readonly ConcurrentQueue<string> s_unreadableFiles = new();

        /// <summary>
        /// The folder of the game that holds shared archives until their charts are imported. OpenFileBridge.mm moves them
        /// there. An archive that is still there at the next start was not imported.
        /// </summary>
        internal const string QueueDirectoryName = "ImportQueue";

        /// <summary>The folder of the game for archives that were not imported at the second try either. They stay there for the player.</summary>
        internal const string FailedDirectoryName = "ImportFailed";

        /// <summary>The folder that a chart is copied to before it gets its name, so that an interrupted copy is never taken for a chart.</summary>
        private const string StagingDirectoryName = ".importing";

        /// <summary>Whether the running import tries an archive again, whose charts may be there in part.</summary>
        private static bool s_isRetry = false;

        /// <summary>What happens to a source after its import.</summary>
        private enum SourceUse
        {
            /// <summary>It belongs to the player.</summary>
            Keep,

            /// <summary>It is the only copy that the game knows, so it is deleted when its charts are imported.</summary>
            DeleteWhenImported,

            /// <summary>It is a copy of a file that the player still has.</summary>
            Delete
        }

        /// <summary>Describes one queued import source.</summary>
        private readonly struct PendingImport
        {
            /// <summary>Gets the queued storage entry.</summary>
            public FileSystemEntry Entry { get; }

            /// <summary>Gets what happens to the source after the import.</summary>
            public SourceUse Use { get; }

            /// <summary>Gets whether the source was not imported at an earlier try.</summary>
            public bool IsRetry { get; }

            /// <summary>Initializes one queued import source.</summary>
            /// <param name="entry">The storage entry to import.</param>
            /// <param name="use">What happens to the source after the import.</param>
            /// <param name="isRetry">Whether the source was not imported at an earlier try.</param>
            public PendingImport(FileSystemEntry entry, SourceUse use, bool isRetry = false)
            {
                Entry = entry;
                Use = use;
                IsRetry = isRetry;
            }
        }

#if ANDROID_RUNTIME
        /// <summary>Identifies the launcher shortcut that requested an import.</summary>
        private enum ShortcutImportKind
        {
            /// <summary>No shortcut import is pending.</summary>
            None,

            /// <summary>The user asked to import a chart archive.</summary>
            Archive,

            /// <summary>The user asked to import a chart folder.</summary>
            Folder,
        }

        /// <summary>Matches the archive shortcut action declared in the shortcuts Android Library plug-in manifest.</summary>
        private const string ImportArchiveAction = "net.majdata.majdataplay.action.IMPORT_ARCHIVE";

        /// <summary>Matches the folder shortcut action declared in the shortcuts Android Library plug-in manifest.</summary>
        private const string ImportFolderAction = "net.majdata.majdataplay.action.IMPORT_FOLDER";

        /// <summary>Stores the shortcut import whose picker has not been shown yet.</summary>
        private static ShortcutImportKind s_pendingShortcut = ShortcutImportKind.None;

        /// <summary>Tracks the running shortcut picker so a second picker is never shown concurrently.</summary>
        private static ValueTask s_pickerTask = UniTask.CompletedTask;
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Init()
        {
#if ANDROID_RUNTIME
            AndroidRuntime.OnNewIntent += OnNewIntent;
#endif
        }

        /// <summary>Processes queued imports and any pending startup shortcut.</summary>
        /// <returns>An operation that completes after the startup import flow.</returns>
        public static async ValueTask OnStartAsync()
        {
#if ANDROID_RUNTIME
            var intent = AndroidRuntime.CurrentActivity.GetIntent();
            if (intent != null)
            {
                OnNewIntent(null, intent);
            }
            if (s_pendingShortcut != ShortcutImportKind.None)
            {
                // A launcher shortcut must pick its source before the import can start.
                s_pickerTask = ShowShortcutPickerAsync();
                await s_pickerTask;
            }
#endif
#if UNITY_IOS && !UNITY_EDITOR
            // The file that started the game is usually copied by now; OnUpdate imports it if it has to be downloaded first.
            for (var i = 0; i < 100 && IsCopyingOpenedFiles(); i++)
            {
                await UniTask.Delay(50);
            }
            TakeOpenedFiles();
#endif
            QueueInterruptedImports();
            if (s_pendingImportTasks.Count != 0)
            {
                s_importTask = Import();
                await s_importTask;
            }
        }
        public static void AddImportTask(string tempFilePath)
        {
            var entry = FileSystem.GetEntry(tempFilePath);
            if (entry != null)
            {
                s_pendingImportTasks.Enqueue(new PendingImport(entry, SourceUse.Keep));
            }
        }

        /// <summary>Queues an archive that another app shared with the game.</summary>
        /// <param name="path">The archive in the queue folder, or a copy when the player still has the original.</param>
        /// <returns>False when the file does not exist.</returns>
        internal static bool AddSharedArchive(string path)
        {
            if (FileSystem.GetEntry(path) is not { } entry)
            {
                return false;
            }
            s_pendingImportTasks.Enqueue(new PendingImport(entry, IsIn(entry, QueueDirectoryName) ? SourceUse.DeleteWhenImported : SourceUse.Delete));
            return true;
        }

        /// <summary>Queues the shared archives of an earlier session that were not imported, for one more try.</summary>
        /// <remarks>They are moved out of the queue folder first. So one that stops the game is not tried at every start.</remarks>
        internal static void QueueInterruptedImports()
        {
            try
            {
                if (MajEnv.RootDirectory.FindDirectory(QueueDirectoryName) is not { } queue)
                {
                    return;
                }
                var waiting = s_pendingImportTasks.Where(x => IsIn(x.Entry, QueueDirectoryName)).Select(x => x.Entry.Name).ToHashSet();
                foreach (var entry in queue.EnumerateEntries().ToArray())
                {
                    if (entry.IsDirectory || IsExcluded(entry) || waiting.Contains(entry.Name))
                    {
                        continue;
                    }
                    MajDebug.LogInfo(nameof(ChartImporter), $"Not imported last time, trying again: {entry.Name}");
                    if (FileSystem.GetEntry(MoveToFailed(entry)) is { } moved)
                    {
                        s_pendingImportTasks.Enqueue(new PendingImport(moved, SourceUse.DeleteWhenImported, isRetry: true));
                    }
                }
                DeleteIfEmpty(QueueDirectoryName);
            }
            catch (Exception e)
            {
                MajDebug.LogException(nameof(ChartImporter), e);
            }
        }
#if UNITY_IOS && !UNITY_EDITOR
        /// <summary>Takes the next file that iOS opened with the game, copied into a temporary directory of its own.</summary>
        /// <returns>The path in memory that <see cref="Free"/> releases, or null when no file is waiting.</returns>
        [DllImport("__Internal", EntryPoint = "MajTakeOpenedFile")]
        private static extern IntPtr TakeOpenedFile();

        /// <summary>Gets whether files opened with the game are still being copied.</summary>
        /// <returns><see langword="true"/> while a copy runs.</returns>
        [DllImport("__Internal", EntryPoint = "MajIsCopyingOpenedFiles")]
        [return: MarshalAs(UnmanagedType.I1)]
        private static extern bool IsCopyingOpenedFiles();

        /// <summary>Releases memory allocated by native code.</summary>
        /// <param name="pointer">The memory to release.</param>
        [DllImport("__Internal", EntryPoint = "MajFreeOpenedFile")]
        private static extern void Free(IntPtr pointer);

        /// <summary>Queues the files that iOS opened with the game.</summary>
        private static void TakeOpenedFiles()
        {
            for (var pointer = TakeOpenedFile(); pointer != IntPtr.Zero; pointer = TakeOpenedFile())
            {
                var path = Marshal.PtrToStringUTF8(pointer);
                Free(pointer);
                MajDebug.LogInfo(nameof(ChartImporter), $"Opened file: {path}");
                if (!AddSharedArchive(path))
                {
                    s_unreadableFiles.Enqueue(Path.GetFileName(path));
                }
            }
        }
#endif
        public static void OnUpdate()
        {
#if UNITY_IOS && !UNITY_EDITOR
            TakeOpenedFiles();
#endif
#if ANDROID_RUNTIME
            if (s_pendingShortcut != ShortcutImportKind.None && s_pickerTask.IsCompleted)
            {
                // A shortcut arrived while the player was already running; reuse this instance instead of a new activity.
                s_pickerTask = ShowShortcutPickerAsync();
                return;
            }
#endif
            if (SceneSwitcher.CurrentScene == MajScenes.Empty ||
                (s_pendingImportTasks.Count == 0 && s_unreadableFiles.Count == 0) ||
                !s_importTask.IsCompleted)
            {
                return;
            }
            s_importTask = Import();
        }
        /// <summary>Imports queued local chart archives and chart directories with traversal protection and storage-backed extraction.</summary>
        /// <remarks>
        /// A queued <c>.zip</c> or <c>.adx</c> archive is extracted as a ZIP archive, and a queued directory is walked directly.
        /// Both then follow the same layout rules: <c>&lt;chart&gt;/maidata.txt</c> becomes a chart of the <c>Import</c> collection,
        /// while <c>&lt;collection&gt;/&lt;chart&gt;/maidata.txt</c> becomes a chart of the named collection below <see cref="MajEnv.ChartDirectory"/>.
        /// One more directory around either layout is ignored.
        /// </remarks>
        /// <returns>An operation that completes after importing the queued entries and refreshing the local chart list.</returns>
        private static async ValueTask Import()
        {
            var nextScene = (MajScenes?)MajScenes.List;
            if (SceneSwitcher.CurrentScene == MajScenes.Init)
            {
                await MajInstances.SceneSwitcher.FadeInAsync();
                nextScene = null;
            }
            else
            {
                while (SceneSwitcher.CurrentScene == MajScenes.Title)
                {
                    nextScene = MajScenes.Login;
                    await UniTask.Yield();
                }
                if (Majdata<GamePlayManager>.Instance is { } game && game != null)
                {
                    game.GiveUp();
                }
                await MajInstances.SceneSwitcher.SwitchSceneAsync("Empty", false);
                await UniTask.Delay(300);
            }
            s_importedCharts = 0;
            s_problems.Clear();
            while (s_unreadableFiles.TryDequeue(out var name))
            {
                AddProblem("MAJTEXT_IMPORT_FAILED", name);
            }
            await ImportPendingAsync();
            var progress = new Progress<string>();
            progress.ProgressChanged += (o, e) =>
            {
                MajInstances.SceneSwitcher.SetLoadingText(e);
            };
            var task = SongStorage.RefreshLocal(progress);
            while (!task.IsCompleted)
            {
                await UniTask.Yield();
            }
            if (!task.IsCompletedSuccessfully)
            {
                MajInstances.SceneSwitcher.SetLoadingText("MAJTEXT_ERR_SCAN_CHARTS_FAILED".i18n(), Color.red);
            }
            else if (s_problems.Count != 0)
            {
                var message = string.Join("\n", s_problems);
                if (s_importedCharts != 0)
                {
                    message = "MAJTEXT_IMPORT_DONE".i18n(s_importedCharts) + "\n" + message;
                }
                MajInstances.SceneSwitcher.SetLoadingText(message, Color.red);
                await UniTask.Delay(3000);
            }
            else
            {
                MajInstances.SceneSwitcher.SetLoadingText("MAJTEXT_IMPORT_DONE".i18n(s_importedCharts));
            }
            await UniTask.Delay(3000);
            if (nextScene is MajScenes scene)
            {
                await MajInstances.SceneSwitcher.SwitchSceneAsync(scene.ToString());
            }
        }

        /// <summary>Imports all queued sources.</summary>
        /// <returns>An operation that completes when the queue is empty.</returns>
        private static async ValueTask ImportPendingAsync()
        {
            s_importRoot = MajEnv.ChartDirectory.CreateDirectory(SongStorage.ImportCollectionName);
            while (s_pendingImportTasks.TryDequeue(out var pending))
            {
                var entry = pending.Entry;
                var chartsBefore = s_importedCharts;
                var isRead = false;
                MajDebug.LogDebug("[ChartImporter] Got entry: " + entry.Location);
                s_isRetry = pending.IsRetry;
                try
                {
                    if (entry.IsDirectory)
                    {
                        await ImportDirectoryAsync(entry);
                    }
                    else
                    {
                        await ImportArchiveAsync(entry);
                    }
                    isRead = true;
                    if (s_importedCharts == chartsBefore)
                    {
                        AddProblem("MAJTEXT_IMPORT_NO_CHART", entry.Name);
                    }
                }
                catch (Exception e)
                {
                    // A single unreadable package must not discard the remaining queued entries.
                    MajDebug.LogError($"[ChartImporter] Import FAILED: {entry.Location}\n{e}");
                    AddProblem("MAJTEXT_IMPORT_FAILED", entry.Name);
                }
                finally
                {
                    s_isRetry = false;
                }
                ReleaseSource(pending, isRead, isRead && s_importedCharts != chartsBefore);
            }
        }

        /// <summary>Deletes a source that is no longer needed, or keeps an archive that was not imported and tells the player.</summary>
        /// <param name="pending">The source.</param>
        /// <param name="isRead">Whether it could be read. When it was, another try would find no chart either.</param>
        /// <param name="isImported">Whether all of its charts are imported.</param>
        private static void ReleaseSource(in PendingImport pending, bool isRead, bool isImported)
        {
            var entry = pending.Entry;
            if (pending.Use == SourceUse.Delete || (pending.Use == SourceUse.DeleteWhenImported && isImported))
            {
                TryDeleteFile(entry.Location);
                DeleteIfEmpty(QueueDirectoryName);
                DeleteIfEmpty(FailedDirectoryName);
                return;
            }
            if (isImported)
            {
                return;
            }
            var isQueued = IsIn(entry, QueueDirectoryName);
            if (isQueued && !isRead)
            {
                AddProblem("MAJTEXT_IMPORT_RETRY", entry.Name);
                return;
            }
            if (isQueued)
            {
                try
                {
                    MoveToFailed(entry);
                    DeleteIfEmpty(QueueDirectoryName);
                }
                catch (Exception e)
                {
                    MajDebug.LogException(nameof(ChartImporter), e);
                }
            }
            if (isQueued || pending.IsRetry)
            {
                AddProblem("MAJTEXT_IMPORT_KEPT", FailedDirectoryName);
            }
        }

        /// <summary>Gets whether an entry is directly in one of the folders for shared archives.</summary>
        private static bool IsIn(FileSystemEntry entry, string directoryName)
        {
            // iOS has two paths for the same folder, so only the last part is compared.
            return Path.GetFileName(Path.GetDirectoryName(entry.Location)) == directoryName;
        }

        /// <summary>Moves an archive to the folder where the player finds it.</summary>
        /// <returns>Its new location.</returns>
        /// <exception cref="IOException">The archive could not be moved.</exception>
        private static string MoveToFailed(FileSystemEntry entry)
        {
            var directory = MajEnv.RootDirectory.CreateDirectory(FailedDirectoryName);
            var name = entry.Name;
            for (var i = 1; directory.FindEntry(name) is not null; i++)
            {
                name = $"{Path.GetFileNameWithoutExtension(entry.Name)} ({i}){Path.GetExtension(entry.Name)}";
            }
            return FileSystem.File.Move(entry.Location, directory.Location, name).Location;
        }

        /// <summary>Removes one of the folders for shared archives when nothing is in it.</summary>
        private static void DeleteIfEmpty(string directoryName)
        {
            if (MajEnv.RootDirectory.FindDirectory(directoryName) is { } directory && !directory.EnumerateEntries().Any())
            {
                TryDeleteDirectory(directory);
            }
        }

        /// <summary>Records a message about an entry that added no chart; it is shown when the import ends.</summary>
        /// <param name="key">The localization key, whose text takes the entry's name.</param>
        /// <param name="name">The name of the entry.</param>
        private static void AddProblem(string key, string name)
        {
            s_problems.Add(key.i18n(name));
        }

        /// <summary>Extracts one queued archive into a private temporary directory and imports the chart layout it contains.</summary>
        /// <param name="entry">The queued <c>.zip</c> or <c>.adx</c> archive entry.</param>
        /// <returns>An operation that completes after the archive contents have been imported.</returns>
        /// <remarks>The temporary extraction directory is always removed.</remarks>
        private static async ValueTask ImportArchiveAsync(FileSystemEntry entry)
        {
            var extension = Path.GetExtension(entry.Name).ToLowerInvariant();
            if (extension != ".zip" && extension != ".adx")
            {
                MajDebug.LogError("[ChartImporter] Unsupported extension: " + extension);
                return;
            }
            if (FileSystem.GetEntry(entry.Location) is not { IsDirectory: false })
            {
                MajDebug.LogError("[ChartImporter] File not found: " + entry.Location);
                return;
            }
            var outputDirectory = MajEnv.TempDirectory.CreateDirectory(Guid.NewGuid().ToString());

            try
            {
                await ExtractArchiveAsync(entry, outputDirectory);
                // An archive may hold a single chart, or a collection directory that groups several charts.
                await ImportContainerAsync(outputDirectory, Path.GetFileNameWithoutExtension(entry.Name));
            }
            finally
            {
                TryDeleteDirectory(outputDirectory);
            }
        }

        /// <summary>Imports one queued directory using the same layout rules as an extracted archive.</summary>
        /// <param name="entry">The queued directory entry.</param>
        /// <returns>An operation that completes after the directory contents have been imported.</returns>
        private static async ValueTask ImportDirectoryAsync(FileSystemEntry entry)
        {
            var directory = FileSystem.Directory.Open(entry.Location);
            if (IsChartDirectory(directory))
            {
                // The queued directory is the chart itself instead of a package that contains charts.
                await ImportChartAsync(directory, s_importRoot, entry.Name);
                return;
            }
            await ImportContainerAsync(directory, entry.Name);
        }

        /// <summary>Imports every chart found in an extracted archive root or in a queued directory.</summary>
        /// <param name="container">The directory holding the import layout, which may belong to any storage backend.</param>
        /// <param name="containerName">The chart directory name used when the container itself is a chart.</param>
        /// <returns>An operation that completes after every detected chart has been copied.</returns>
        /// <remarks>
        /// A container chart and an immediate chart child are imported into the <c>Import</c> collection, while charts grouped
        /// one level deeper are imported into the collection named after their parent.
        /// </remarks>
        private static async ValueTask ImportContainerAsync(StorageDirectory container, string containerName)
        {
            if (IsChartDirectory(container))
            {
                await ImportChartAsync(container, s_importRoot, containerName);
                return;
            }
            await ImportChildrenAsync(container, isWrapped: false);
        }

        /// <summary>Imports the charts and collections of a directory that is not a chart itself.</summary>
        /// <param name="container">The directory to inspect.</param>
        /// <param name="isWrapped">Whether the directory was itself found inside the imported one.</param>
        /// <returns>An operation that completes after every detected chart has been copied.</returns>
        private static async ValueTask ImportChildrenAsync(StorageDirectory container, bool isWrapped)
        {
            foreach (var childEntry in container.EnumerateEntries())
            {
                if (!childEntry.IsDirectory || IsExcluded(childEntry))
                {
                    continue;
                }
                var childDirectory = new StorageDirectory(container.FileSystem, childEntry.Location);
                if (IsChartDirectory(childDirectory))
                {
                    await ImportChartAsync(childDirectory, s_importRoot, childEntry.Name);
                    continue;
                }
                var charts = GetChartDirectories(childDirectory);
                if (charts.Count == 0 && !isWrapped)
                {
                    // Archives often hold the parent directory of the collections.
                    await ImportChildrenAsync(childDirectory, isWrapped: true);
                    continue;
                }
                if (charts.Count == 0)
                {
                    MajDebug.LogDebug("[ChartImporter] No chart found in " + childEntry.Location);
                    continue;
                }
                // A named collection is reused when it exists, so a package extends it instead of duplicating it.
                var collectionDirectory = MajEnv.ChartDirectory.CreateDirectory(childEntry.Name);
                foreach (var (chartDirectory, chartName) in charts)
                {
                    await ImportChartAsync(chartDirectory, collectionDirectory, chartName);
                }
            }
        }

        /// <summary>
        /// Copies one chart directory into a collection directory under a name that is still available. A chart that an
        /// earlier try already imported is not copied again.
        /// </summary>
        /// <param name="source">The chart directory to copy.</param>
        /// <param name="destinationRoot">The collection directory receiving the chart through its original backend.</param>
        /// <param name="name">The requested chart directory name.</param>
        /// <returns>An operation that completes after the chart has been copied.</returns>
        private static async ValueTask ImportChartAsync(StorageDirectory source, StorageDirectory destinationRoot, string name)
        {
            MajInstances.SceneSwitcher.SetLoadingText($"Importing...\n{name}");
            if (FindAvailableName(destinationRoot, name, s_isRetry ? source : null) is { } availableName)
            {
                if (destinationRoot.FindDirectory(StagingDirectoryName) is { } interrupted)
                {
                    interrupted.Delete(recursive: true);
                }
                var staging = destinationRoot.CreateDirectory(StagingDirectoryName);
                try
                {
                    StorageDirectoryTransfer.Copy(source, staging);
                    staging.Rename(availableName);
                }
                catch
                {
                    TryDeleteDirectory(staging);
                    throw;
                }
            }
            s_importedCharts++;
            await UniTask.Yield();
        }

        /// <summary>Collects the immediate chart children of a collection directory.</summary>
        /// <param name="collection">The directory that may group several charts.</param>
        /// <returns>The chart directories paired with their authoritative names, or an empty list when none is a chart.</returns>
        private static List<(StorageDirectory Directory, string Name)> GetChartDirectories(StorageDirectory collection)
        {
            var charts = new List<(StorageDirectory Directory, string Name)>();
            foreach (var entry in collection.EnumerateEntries())
            {
                if (!entry.IsDirectory || IsExcluded(entry))
                {
                    continue;
                }
                var directory = new StorageDirectory(collection.FileSystem, entry.Location);
                if (IsChartDirectory(directory))
                {
                    charts.Add((directory, entry.Name));
                }
            }
            return charts;
        }

        /// <summary>Determines whether a directory directly contains a playable chart.</summary>
        /// <param name="directory">The directory to inspect.</param>
        /// <returns>True when the directory holds both the chart definition file and a supported track file.</returns>
        /// <exception cref="DirectoryNotFoundException">The directory does not exist.</exception>
        /// <exception cref="UnauthorizedAccessException">Enumeration was denied.</exception>
        /// <exception cref="IOException">Enumeration failed or the location is not a directory.</exception>
        private static bool IsChartDirectory(StorageDirectory directory)
        {
            var hasChartFile = false;
            var hasTrackFile = false;
            foreach (var entry in directory.EnumerateEntries())
            {
                if (entry.IsDirectory)
                {
                    continue;
                }
                var fileName = entry.Name.ToLowerInvariant();
                if (string.Equals(fileName, SongStorage.ChartFileName, StringComparison.Ordinal))
                {
                    hasChartFile = true;
                }
                else if (Array.IndexOf(SongStorage.SupportedTrackFileNames, fileName) >= 0)
                {
                    hasTrackFile = true;
                }
                if (hasChartFile && hasTrackFile)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Determines whether an entry is ignored while the import layout is inspected.</summary>
        /// <param name="entry">The entry to inspect.</param>
        /// <returns>True for hidden, system and dot-prefixed entries.</returns>
        private static bool IsExcluded(FileSystemEntry entry)
        {
            return entry.IsHidden || entry.IsSystem || entry.Name.StartsWith(".");
        }

        /// <summary>Finds a name for a chart directory that does not collide with an existing directory.</summary>
        /// <param name="root">The existing parent directory and its owning backend.</param>
        /// <param name="name">The requested child directory name.</param>
        /// <param name="chart">The chart to look for among the directories with this name, or null.</param>
        /// <returns>The name, or a <c>name (i)</c> variant when it is occupied. Null when <paramref name="chart"/> is there.</returns>
        /// <exception cref="ArgumentException">The requested child name is invalid.</exception>
        /// <exception cref="DirectoryNotFoundException">The parent directory no longer exists.</exception>
        /// <exception cref="UnauthorizedAccessException">Querying the destination was denied.</exception>
        /// <exception cref="IOException">Querying the destination failed.</exception>
        private static string? FindAvailableName(StorageDirectory root, string name, StorageDirectory? chart)
        {
            var candidateName = name;
            for (var i = 1; root.FindDirectory(candidateName) is { } existing; i++)
            {
                if (chart is not null && HasSameFiles(chart, existing))
                {
                    return null;
                }
                candidateName = $"{name} ({i})";
            }
            return candidateName;
        }

        /// <summary>Compares the names and sizes of the files in two directories.</summary>
        private static bool HasSameFiles(StorageDirectory first, StorageDirectory second)
        {
            return FilesOf(first).SetEquals(FilesOf(second));

            static HashSet<(string Name, long? Length)> FilesOf(StorageDirectory directory) =>
                directory.EnumerateEntries().Select(x => (x.Name, x.IsDirectory ? null : x.Length)).ToHashSet();
        }

        /// <summary>Extracts one archive into a temporary directory while rejecting entries that escape it.</summary>
        /// <param name="entry">The archive entry to read.</param>
        /// <param name="destination">The existing temporary directory receiving the extracted entries through its backend.</param>
        /// <returns>An operation that completes after every archive entry has been extracted.</returns>
        /// <exception cref="FileNotFoundException">The archive no longer exists.</exception>
        /// <exception cref="UnauthorizedAccessException">Reading the archive or writing the destination was denied.</exception>
        /// <exception cref="IOException">An archive entry escapes the destination directory, or extraction failed.</exception>
        private static async ValueTask ExtractArchiveAsync(FileSystemEntry entry, StorageDirectory destination)
        {
            using var archiveStream = FileSystem.File.Open(entry.Location).OpenRead();
            using var archive = new ZipArchive(archiveStream, ZipArchiveMode.Read);
            var archiveEntries = archive.Entries;
            var totalSize = 0L;
            foreach (var archiveEntry in archiveEntries)
            {
                totalSize += archiveEntry.Length;
            }
            var extractedSize = 0L;
            foreach (var archiveEntry in archiveEntries)
            {
                if (string.IsNullOrEmpty(archiveEntry.Name))
                {
                    continue;
                }
                string[] names;
                try
                {
                    // Each entry is walked one child name at a time, so a rooted or traversing entry can never leave the destination.
                    names = FileSystem.Path.Split(archiveEntry.FullName);
                }
                catch (ArgumentException exception)
                {
                    throw new IOException("Zip entry escapes destination: " + archiveEntry.FullName, exception);
                }
                if (names.Length == 0)
                {
                    continue;
                }
                var parent = destination.CreateDirectoryAt(names.AsSpan(0, names.Length - 1));
                var file = FileSystem.File.Create(parent.Location, names[names.Length - 1], overwrite: true);
                using (var entryStream = archiveEntry.Open())
                using (var outputStream = file.OpenWrite())
                {
                    entryStream.CopyTo(outputStream);
                }
                file.SetLastWriteTime(archiveEntry.LastWriteTime.DateTime);
                extractedSize += archiveEntry.Length;
                var percentage = totalSize == 0 ? 100d : extractedSize * 100 / (double)totalSize;
                MajInstances.SceneSwitcher.SetLoadingText($"Extracting...\n{percentage:F2}%");
                await UniTask.Yield();
            }
        }

        /// <summary>Deletes a temporary directory without masking an import failure.</summary>
        /// <param name="directory">The temporary directory to remove.</param>
        private static void TryDeleteDirectory(StorageDirectory directory)
        {
            try
            {
                if (directory.Exists)
                {
                    directory.Delete(recursive: true);
                }
            }
            catch (Exception e)
            {
                MajDebug.LogWarning("[ChartImporter] Failed to clean up " + directory.Location + ": " + e.Message);
            }
        }

        /// <summary>Deletes an imported temporary file without masking an import failure.</summary>
        /// <param name="location">The local path or content URI of the consumed file.</param>
        private static void TryDeleteFile(string location)
        {
            try
            {
                FileSystem.File.Open(location).Delete();
            }
            catch (Exception e)
            {
                MajDebug.LogWarning("[ChartImporter] Failed to delete " + location + ": " + e.Message);
            }
        }

#if ANDROID_RUNTIME
        private static void OnNewIntent(object? sender, Intent? intent)
        {
            if (intent is null)
            {
                return;
            }
            var action = intent.GetAction();
            if (action == ImportArchiveAction)
            {
                // The shortcut only requests the source; the picker itself runs from OnStartAsync/OnUpdate.
                s_pendingShortcut = ShortcutImportKind.Archive;
                return;
            }
            if (action == ImportFolderAction)
            {
                s_pendingShortcut = ShortcutImportKind.Folder;
                return;
            }
            if (action == Intent.ActionSendMultiple)
            {
                using var uriClass = JavaUri.Class;
                using var uris = intent.GetParcelableArrayListExtra(Intent.ExtraStream, uriClass);
                if (uris is null)
                {
                    return;
                }
                var count = uris.Size();
                for (var i = 0; i < count; i++)
                {
                    using var uriReference = uris.Get(i);
                    if (uriReference is null)
                    {
                        continue;
                    }
                    using var uri = uriReference.JavaReference.ToWrapper<JavaUri>(ownsReference: false)
                        ?? throw new InvalidOperationException("The shared item contains no Java URI reference.");
                    var entry = FileSystem.GetEntry(uri.ToString()!);
                    if (entry is null)
                    {
                        MajDebug.LogError(nameof(ChartImporter), $"GetEntry failed for {uri}");
                        continue;
                    }
                    s_pendingImportTasks.Enqueue(new PendingImport(entry, SourceUse.DeleteWhenImported));
                }
            }
            else if (action == Intent.ActionSend)
            {
                var uri = intent.GetDataString();
                var entry = FileSystem.GetEntry(uri!);
                if (entry is null)
                {
                    MajDebug.LogError(nameof(ChartImporter), $"GetEntry failed for {uri}");
                    return;
                }

                s_pendingImportTasks.Enqueue(new PendingImport(entry, SourceUse.DeleteWhenImported));
            }
        }

        /// <summary>Shows the picker requested by a launcher shortcut and queues the selected entry for import.</summary>
        /// <remarks>
        /// At most one picker is shown per shortcut activation. A dismissed picker leaves the queue untouched, and a
        /// provider failure is logged instead of propagating into the player loop.
        /// </remarks>
        private static async ValueTask ShowShortcutPickerAsync()
        {
            var kind = s_pendingShortcut;
            s_pendingShortcut = ShortcutImportKind.None;
            if (kind == ShortcutImportKind.None)
            {
                return;
            }
            try
            {
                // The picker cannot filter by extension, so the archive picker lists every file and the existing
                // extension check in ImportArchiveAsync rejects an unsupported selection.
                string? location;
                if (kind == ShortcutImportKind.Archive)
                {
                    var file = await AndroidStorageAccess.PickFileAsync("*/*", writable: false, persistPermission: false);
                    location = file?.Location;
                }
                else
                {
                    var directory = await AndroidStorageAccess.PickDirectoryAsync(writable: false, persistPermission: false);
                    location = directory?.Location;
                }
                if (location is null)
                {
                    // The user dismissed the picker; there is nothing to import.
                    return;
                }
                var entry = FileSystem.GetEntry(location);
                if (entry is null)
                {
                    MajDebug.LogError(nameof(ChartImporter), $"GetEntry failed for {location}");
                    return;
                }
                // The picked document belongs to its provider and must survive the import.
                s_pendingImportTasks.Enqueue(new PendingImport(entry, SourceUse.Keep));
            }
            catch (Exception e)
            {
                MajDebug.LogError($"[ChartImporter] Shortcut import failed: {e}");
            }
        }
#endif
    }
}

using Database.Models;
using Mtf.Database.Interfaces;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Database.Repositories.InMemory;

/// <summary>
/// Optional file storage for some in-memory tables, so they survive a restart of the application when it runs without a database:
/// the cameras (video servers, cameras, camera permissions and camera functions) and the settings
/// (general options with the window positions, personal options and the display settings).
/// Everything else (users, groups, grids, logs...) stays temporary.
/// The file is rewritten after every change of these tables and read back by <see cref="Load"/> at startup.
/// Credentials are stored exactly as they are kept in memory (encrypted).
/// </summary>
internal static class InMemoryPersistence
{
    private static readonly Type[] PersistedTypes =
    {
        typeof(VideoServer), typeof(Camera), typeof(CameraPermission), typeof(CameraFunction),
        typeof(GeneralOption), typeof(PersonalOption), typeof(Display)
    };

    /// <summary>Camera columns that come from the join with the video server, they are not part of the camera itself.</summary>
    private static readonly HashSet<string> CameraJoinedProperties = new HashSet<string>
    {
        nameof(Camera.ServerDisplayName),
        nameof(Camera.ServerEncryptedUsername),
        nameof(Camera.ServerEncryptedPassword)
    };

    private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
    {
        WriteIndented = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { ExcludeDerivedProperties } }
    };

    private static volatile string filePath;
    private static volatile bool readOnly;

    internal static string DefaultFilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sziltech", "LiveView", "InMemory", "cameras.json");

    internal static bool IsEnabled => filePath != null;

    /// <param name="path">The file that stores the persisted tables.</param>
    /// <param name="readOnly">
    /// True for the applications started by LiveView (CameraApp...): they read the cameras saved by LiveView,
    /// but never write the file, because LiveView owns it and a child would overwrite LiveView's later changes.
    /// </param>
    internal static void Enable(string path, bool readOnly = false)
    {
        filePath = path ?? throw new ArgumentNullException(nameof(path));
        InMemoryPersistence.readOnly = readOnly;
    }

    internal static void Disable()
    {
        filePath = null;
        readOnly = false;
    }

    internal static bool IsPersisted(Type modelType)
    {
        return filePath != null && !readOnly && Array.IndexOf(PersistedTypes, modelType) >= 0;
    }

    /// <summary>Replaces the content of the persisted tables with the stored rows. Does nothing when there is no file.</summary>
    internal static void Load()
    {
        var path = filePath;
        if (path == null || !File.Exists(path))
        {
            return;
        }

        Snapshot snapshot;
        try
        {
            snapshot = JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(path), JsonOptions);
        }
        catch (Exception ex) when (ex is JsonException || ex is IOException || ex is UnauthorizedAccessException)
        {
            Console.Error.WriteLine(ex);
            KeepUnreadableFile(path);
            return;
        }

        if (snapshot == null)
        {
            return;
        }

        lock (InMemoryStore.SyncRoot)
        {
            Fill(snapshot.VideoServers);
            Fill(snapshot.Cameras);
            Fill(snapshot.CameraPermissions);
            Fill(snapshot.CameraFunctions);
            Fill(snapshot.Displays);
            FillWithoutIdentity(snapshot.GeneralOptions);
            FillWithoutIdentity(snapshot.PersonalOptions);

            // Video sources (agents) are not stored, so a camera must not point to one.
            foreach (var camera in InMemoryStore<Camera>.Items)
            {
                camera.VideoSourceId = null;
            }
        }
    }

    /// <summary>Writes the persisted tables to the file. A file error never breaks the application, it is only reported.</summary>
    internal static void Save()
    {
        var path = filePath;
        if (path == null || readOnly)
        {
            return;
        }

        try
        {
            string json;
            lock (InMemoryStore.SyncRoot)
            {
                json = JsonSerializer.Serialize(new Snapshot
                {
                    VideoServers = InMemoryStore<VideoServer>.Items.ToList(),
                    Cameras = InMemoryStore<Camera>.Items.ToList(),
                    CameraPermissions = InMemoryStore<CameraPermission>.Items.ToList(),
                    CameraFunctions = InMemoryStore<CameraFunction>.Items.ToList(),
                    Displays = InMemoryStore<Display>.Items.ToList(),
                    GeneralOptions = InMemoryStore<GeneralOption>.Items.ToList(),
                    PersonalOptions = InMemoryStore<PersonalOption>.Items.ToList()
                }, JsonOptions);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var temporaryPath = path + ".tmp";
            File.WriteAllText(temporaryPath, json);
            if (File.Exists(path))
            {
                File.Replace(temporaryPath, path, null);
            }
            else
            {
                File.Move(temporaryPath, path);
            }
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is NotSupportedException)
        {
            Console.Error.WriteLine(ex);
        }
    }

    private static void Fill<TModel>(List<TModel> rows) where TModel : class, IHasIdentifier<int>
    {
        rows = rows ?? new List<TModel>();
        InMemoryStore<TModel>.Items.Clear();
        InMemoryStore<TModel>.Items.AddRange(rows);
        InMemoryStore<TModel>.LastIdentity = rows.Count == 0 ? 0 : rows.Max(row => row.Id);
    }

    /// <summary>For the tables whose key is given by the application (the option name), there is no identity to continue.</summary>
    private static void FillWithoutIdentity<TModel>(List<TModel> rows) where TModel : class
    {
        InMemoryStore<TModel>.Items.Clear();
        InMemoryStore<TModel>.Items.AddRange(rows ?? new List<TModel>());
    }

    /// <summary>An unreadable file is moved aside, so the next save does not destroy it.</summary>
    private static void KeepUnreadableFile(string path)
    {
        try
        {
            File.Move(path, path + ".corrupt", true);
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            Console.Error.WriteLine(ex);
        }
    }

    /// <summary>Only writable columns are stored: the computed ones (decrypted user names) must never reach the file.</summary>
    private static void ExcludeDerivedProperties(JsonTypeInfo typeInfo)
    {
        if (typeInfo.Kind != JsonTypeInfoKind.Object)
        {
            return;
        }

        for (var i = typeInfo.Properties.Count - 1; i >= 0; i--)
        {
            var property = typeInfo.Properties[i];
            if (property.Set == null || (typeInfo.Type == typeof(Camera) && CameraJoinedProperties.Contains(property.Name)))
            {
                typeInfo.Properties.RemoveAt(i);
            }
        }
    }

    private sealed class Snapshot
    {
        public List<VideoServer> VideoServers { get; set; }

        public List<Camera> Cameras { get; set; }

        public List<CameraPermission> CameraPermissions { get; set; }

        public List<CameraFunction> CameraFunctions { get; set; }

        public List<Display> Displays { get; set; }

        public List<GeneralOption> GeneralOptions { get; set; }

        public List<PersonalOption> PersonalOptions { get; set; }
    }
}

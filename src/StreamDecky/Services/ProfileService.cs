using System.Collections;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using StreamDecky.Helpers;
using StreamDecky.Models;

namespace StreamDecky.Services;

public class ProfileService
{
    private readonly string _appDataFolder;
    private readonly string _legacyProfilePath;
    private readonly string _profilesPath;
    private readonly string _profilesBackupPath;
    private bool _persistenceBlocked;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { IgnoreNulls } }
    };

    // Nothing in a profile is nullable, but a hand-edited or damaged file can say null
    // anywhere. One such value reaching the models makes every start of the app fail.
    private static void IgnoreNulls(JsonTypeInfo typeInfo)
    {
        foreach (JsonPropertyInfo property in typeInfo.Properties)
        {
            if (property.PropertyType.IsValueType || property.Set is not { } setValue)
                continue;

            property.Set = (target, value) =>
            {
                if (value is null)
                    return;

                if (value is IList list)
                {
                    for (int i = list.Count - 1; i >= 0; i--)
                    {
                        if (list[i] is null)
                            list.RemoveAt(i);
                    }
                }

                setValue(target, value);
            };
        }
    }

    public ProfileService(string? appDataFolder = null)
    {
        _appDataFolder = string.IsNullOrWhiteSpace(appDataFolder)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StreamDecky")
            : appDataFolder;

        _legacyProfilePath = Path.Combine(_appDataFolder, "profile.json");
        _profilesPath = Path.Combine(_appDataFolder, "profiles.json");
        _profilesBackupPath = Path.Combine(_appDataFolder, "profiles.backup.json");
    }

    public static DeckProfile DeserializeProfileJson(string json)
    {
        var profile = JsonSerializer.Deserialize<DeckProfile>(json, JsonOptions) ?? new DeckProfile();
        ProfileSchemaMigrator.MigrateProfile(profile);
        return profile;
    }

    public static DeckProfileStore DeserializeStoreJson(string json)
    {
        var store = JsonSerializer.Deserialize<DeckProfileStore>(json, JsonOptions) ?? new DeckProfileStore();
        ProfileSchemaMigrator.MigrateStore(store);
        return store;
    }

    public static string SerializeProfileJson(DeckProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ProfileSchemaMigrator.PrepareProfileForPersistence(profile);
        return JsonSerializer.Serialize(profile, JsonOptions);
    }

    public static string SerializeStoreJson(DeckProfileStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        ProfileSchemaMigrator.PrepareStoreForPersistence(store);
        return JsonSerializer.Serialize(store, JsonOptions);
    }

    public DeckProfile Load()
    {
        return LoadLegacyProfile();
    }

    /// <summary>True when the last <see cref="LoadStore"/> found profiles saved by an earlier run.</summary>
    public bool FoundSavedProfiles { get; private set; }

    public DeckProfileStore LoadStore()
    {
        FoundSavedProfiles = File.Exists(_profilesPath) || File.Exists(_legacyProfilePath);
        if (File.Exists(_profilesPath))
        {
            try
            {
                var json = DurableFile.ReadAllText(_profilesPath);
                int sourceSchemaVersion = ReadSchemaVersion(json);
                var store = DeserializeStoreJson(json);
                PreservePreMigrationBackup(_profilesPath, json, sourceSchemaVersion);
                RefreshStartupBackupIfChanged(json);
                return store;
            }
            catch (Exception ex) when (DurableFile.IsUnavailable(ex))
            {
                _persistenceBlocked = true;
                AppDiagnostics.Warning($"Could not open '{_profilesPath}'. Showing the backup, and saving is blocked to avoid data loss.", ex);
                return ReadBackupStore() ?? CreateStoreFromLegacyProfile();
            }
            catch (Exception ex)
            {
                AppDiagnostics.Warning($"Failed to load '{_profilesPath}'. Trying the backup.", ex);
                // Moving the unreadable file aside also stops the next save from
                // copying it over the backup we are about to restore from.
                CorruptFileQuarantine.MoveAside(_profilesPath);
            }
        }

        var backupStore = TryRestoreStoreFromBackup();
        if (backupStore != null)
            return backupStore;

        var migratedStore = CreateStoreFromLegacyProfile();
        RefreshStartupBackupFromLegacyProfile();
        return migratedStore;
    }

    private void RefreshStartupBackupFromLegacyProfile()
    {
        if (!File.Exists(_legacyProfilePath))
            return;

        try
        {
            RefreshStartupBackupIfChanged(File.ReadAllText(_legacyProfilePath));
        }
        catch (Exception ex)
        {
            AppDiagnostics.Warning($"Failed to read '{_legacyProfilePath}' for the startup backup.", ex);
        }
    }

    private DeckProfileStore? ReadBackupStore()
    {
        if (!File.Exists(_profilesBackupPath))
            return null;

        try
        {
            var json = DurableFile.ReadAllText(_profilesBackupPath);
            // The backup mirrors whichever file was live at startup: a store, or on
            // installs that never migrated, the single legacy profile.
            DeckProfileStore store = IsStoreJson(json)
                ? DeserializeStoreJson(json)
                : WrapLegacyProfileInStore(DeserializeProfileJson(json));
            AppDiagnostics.Info($"Restored the profile store from '{_profilesBackupPath}'.");
            return store;
        }
        catch (Exception ex)
        {
            // Saving would replace a backup that may be the only intact copy.
            if (DurableFile.IsUnavailable(ex))
                _persistenceBlocked = true;

            AppDiagnostics.Warning($"Failed to load the backup '{_profilesBackupPath}'. Falling back to legacy profile store.", ex);
            return null;
        }
    }

    private DeckProfileStore? TryRestoreStoreFromBackup()
    {
        DeckProfileStore? store = ReadBackupStore();
        if (store == null)
            return null;

        // Put the restored data back on disk now. A session that ends without
        // edits never saves, and the next start must not fall through to defaults.
        try
        {
            WriteTextAtomically(_profilesPath, SerializeStoreJson(store));
        }
        catch (Exception ex)
        {
            AppDiagnostics.Warning($"Restored the profile store in memory but could not write it to '{_profilesPath}'.", ex);
        }

        return store;
    }

    private static bool IsStoreJson(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.ValueKind == JsonValueKind.Object
            && document.RootElement.TryGetProperty(nameof(DeckProfileStore.Profiles), out var profiles)
            && profiles.ValueKind == JsonValueKind.Array;
    }

    private void RefreshStartupBackupIfChanged(string sourceJson)
    {
        try
        {
            Directory.CreateDirectory(_appDataFolder);

            if (File.Exists(_profilesBackupPath))
            {
                var backupJson = File.ReadAllText(_profilesBackupPath);
                if (string.Equals(sourceJson, backupJson, StringComparison.Ordinal))
                    return;
            }

            WriteTextAtomically(_profilesBackupPath, sourceJson);
        }
        catch (Exception ex)
        {
            AppDiagnostics.Warning($"Failed to refresh startup backup '{_profilesBackupPath}'.", ex);
        }
    }

    private void BackupCurrentProfilesIfChanged(string nextJson)
    {
        try
        {
            if (!File.Exists(_profilesPath))
                return;

            var currentJson = File.ReadAllText(_profilesPath);
            if (string.Equals(currentJson, nextJson, StringComparison.Ordinal))
                return;

            Directory.CreateDirectory(_appDataFolder);
            WriteTextAtomically(_profilesBackupPath, currentJson);
        }
        catch (Exception ex)
        {
            AppDiagnostics.Warning($"Failed to create profile backup '{_profilesBackupPath}'.", ex);
        }
    }

    private async Task BackupCurrentProfilesIfChangedAsync(string nextJson, CancellationToken cancellationToken)
    {
        try
        {
            if (!File.Exists(_profilesPath))
                return;

            var currentJson = await File.ReadAllTextAsync(_profilesPath, cancellationToken);
            if (string.Equals(currentJson, nextJson, StringComparison.Ordinal))
                return;

            Directory.CreateDirectory(_appDataFolder);
            await WriteTextAtomicallyAsync(_profilesBackupPath, currentJson, cancellationToken);
        }
        catch (Exception ex)
        {
            AppDiagnostics.Warning($"Failed to create async profile backup '{_profilesBackupPath}'.", ex);
        }
    }

    private DeckProfileStore CreateStoreFromLegacyProfile()
    {
        return WrapLegacyProfileInStore(LoadLegacyProfile());
    }

    private static DeckProfileStore WrapLegacyProfileInStore(DeckProfile profile)
    {
        profile.Name = string.IsNullOrWhiteSpace(profile.Name) ? "Standard" : profile.Name;

        var store = new DeckProfileStore
        {
            ActiveProfileId = profile.Id,
            Profiles = new List<DeckProfile> { profile }
        };

        ProfileSchemaMigrator.MigrateStore(store);
        return store;
    }

    private DeckProfile LoadLegacyProfile()
    {
        if (!File.Exists(_legacyProfilePath))
        {
            return CreateDefaultProfile();
        }

        try
        {
            var json = File.ReadAllText(_legacyProfilePath);
            int sourceSchemaVersion = ReadSchemaVersion(json);
            DeckProfile profile = DeserializeProfileJson(json);
            PreservePreMigrationBackup(_legacyProfilePath, json, sourceSchemaVersion);
            return profile;
        }
        catch (Exception ex)
        {
            AppDiagnostics.Warning($"Failed to load legacy profile '{_legacyProfilePath}'. Falling back to default profile.", ex);
            return CreateDefaultProfile();
        }
    }

    private static DeckProfile CreateDefaultProfile()
    {
        var profile = new DeckProfile
        {
            Name = "Standard"
        };
        ProfileSchemaMigrator.PrepareProfileForPersistence(profile);
        return profile;
    }

    private static int ReadSchemaVersion(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        if (document.RootElement.TryGetProperty(nameof(DeckProfile.SchemaVersion), out JsonElement versionElement)
            && versionElement.TryGetInt32(out int version))
        {
            return version <= ProfileSchemaVersion.Unspecified ? ProfileSchemaVersion.Baseline : version;
        }

        return ProfileSchemaVersion.Baseline;
    }

    private void PreservePreMigrationBackup(string sourcePath, string sourceJson, int sourceSchemaVersion)
    {
        if (sourceSchemaVersion >= ProfileSchemaVersion.Current)
            return;

        try
        {
            Directory.CreateDirectory(_appDataFolder);
            string sourceName = Path.GetFileNameWithoutExtension(sourcePath);
            string backupPath = Path.Combine(
                _appDataFolder,
                $"{sourceName}.pre-migration-v{sourceSchemaVersion}.json");
            if (!File.Exists(backupPath))
                WriteTextAtomically(backupPath, sourceJson);
        }
        catch (Exception ex)
        {
            AppDiagnostics.Warning(
                $"Failed to preserve the pre-migration backup for '{sourcePath}'.",
                ex);
        }
    }

    public void Save(DeckProfile profile)
    {
        try
        {
            Directory.CreateDirectory(_appDataFolder);
            var json = Serialize(profile);
            WriteTextAtomically(_legacyProfilePath, json);
        }
        catch (Exception ex)
        {
            AppDiagnostics.Error($"Failed to save legacy profile '{_legacyProfilePath}'.", ex);
            throw;
        }
    }

    private void ThrowIfPersistenceBlocked()
    {
        if (_persistenceBlocked)
        {
            throw new IOException(
                "Your saved profiles could not be opened when StreamDecky started, so changes are not saved. "
                + "Restart StreamDecky to try again.");
        }
    }

    public void SaveStore(DeckProfileStore store)
    {
        try
        {
            ThrowIfPersistenceBlocked();
            store.Initialize();
            Directory.CreateDirectory(_appDataFolder);
            var json = SerializeStore(store);
            BackupCurrentProfilesIfChanged(json);
            WriteTextAtomically(_profilesPath, json);
        }
        catch (Exception ex)
        {
            AppDiagnostics.Error($"Failed to save profile store '{_profilesPath}'.", ex);
            throw;
        }
    }

    public string Serialize(DeckProfile profile)
    {
        return SerializeProfileJson(profile);
    }

    public string SerializeStore(DeckProfileStore store)
    {
        return SerializeStoreJson(store);
    }

    public async Task SaveSerializedAsync(string json, CancellationToken cancellationToken = default)
    {
        try
        {
            Directory.CreateDirectory(_appDataFolder);
            await WriteTextAtomicallyAsync(_legacyProfilePath, json, cancellationToken);
        }
        catch (Exception ex)
        {
            AppDiagnostics.Error($"Failed to save serialized legacy profile '{_legacyProfilePath}'.", ex);
            throw;
        }
    }

    public async Task SaveStoreSerializedAsync(string json, CancellationToken cancellationToken = default)
    {
        try
        {
            ThrowIfPersistenceBlocked();
            Directory.CreateDirectory(_appDataFolder);
            await BackupCurrentProfilesIfChangedAsync(json, cancellationToken);
            await WriteTextAtomicallyAsync(_profilesPath, json, cancellationToken);
        }
        catch (Exception ex)
        {
            AppDiagnostics.Error($"Failed to save serialized profile store '{_profilesPath}'.", ex);
            throw;
        }
    }

    private void WriteTextAtomically(string destinationPath, string content)
    {
        string tempPath = Path.Combine(_appDataFolder, $"{Path.GetFileName(destinationPath)}.{Guid.NewGuid():N}.tmp");
        DurableFile.WriteAllText(tempPath, content);
        ReplaceFile(tempPath, destinationPath);
    }

    private async Task WriteTextAtomicallyAsync(string destinationPath, string content, CancellationToken cancellationToken)
    {
        string tempPath = Path.Combine(_appDataFolder, $"{Path.GetFileName(destinationPath)}.{Guid.NewGuid():N}.tmp");
        await DurableFile.WriteAllTextAsync(tempPath, content, cancellationToken);
        ReplaceFile(tempPath, destinationPath);
    }

    private static void ReplaceFile(string tempPath, string destinationPath)
    {
        string? backupPath = null;

        try
        {
            if (File.Exists(destinationPath))
            {
                backupPath = tempPath + ".bak";
                File.Replace(tempPath, destinationPath, backupPath, ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(tempPath, destinationPath);
            }
        }
        finally
        {
            TryDeleteFile(tempPath);

            if (!string.IsNullOrWhiteSpace(backupPath))
                TryDeleteFile(backupPath);
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // Temporary cleanup failures should not mask the original result.
        }
    }
}

using StreamDecky.Services;
using StreamDecky.SpeedReader;
using StreamDecky.ViewModels;

namespace StreamDecky.Tests;

public sealed class TemporaryDirectory : IDisposable
{
    public TemporaryDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "StreamDecky.Tests", Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    /// <summary>A view model that keeps every file it reads and writes in this directory.</summary>
    public MainViewModel CreateViewModel() => new(
        new ProfileService(Path),
        formDataService: new FormDataService(Path),
        appSettingsService: new AppSettingsService(Path),
        speedReaderStore: new SpeedReaderSettingsStore(Path));

    public void Dispose()
    {
        if (System.IO.Directory.Exists(Path))
            System.IO.Directory.Delete(Path, recursive: true);
    }
}
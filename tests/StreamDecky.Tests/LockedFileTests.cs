using System.IO;
using AwesomeAssertions;
using StreamDecky.Models;
using StreamDecky.Services;
using StreamDecky.SpeedReader;
using Xunit;

namespace StreamDecky.Tests;

/// <summary>A file another program holds open must neither be replaced nor treated as corrupt.</summary>
public sealed class LockedFileTests : IDisposable
{
    private readonly TemporaryDirectory _directory = new();

    public void Dispose() => _directory.Dispose();

    [Fact]
    public void ProfileService_ShouldRefuseToSave_WhenTheProfilesWereLockedAtStart()
    {
        string path = PathOf("profiles.json");
        new ProfileService(_directory.Path).SaveStore(StoreNamed("Mine"));
        string original = File.ReadAllText(path);
        var sut = new ProfileService(_directory.Path);

        DeckProfileStore shown;
        using (Lock(path))
            shown = sut.LoadStore();

        Action save = () => sut.SaveStore(shown);
        save.Should().Throw<IOException>();
        File.ReadAllText(path).Should().Be(original);
        Directory.GetFiles(_directory.Path, "*.corrupt-*").Should().BeEmpty();
    }

    [Fact]
    public async Task ProfileService_ShouldLoadNormally_WhenTheLockIsReleasedInTime()
    {
        string path = PathOf("profiles.json");
        new ProfileService(_directory.Path).SaveStore(StoreNamed("Mine"));
        FileStream lockedFile = Lock(path);
        Task release = Task.Delay(200).ContinueWith(_ => lockedFile.Dispose());

        DeckProfileStore store = new ProfileService(_directory.Path).LoadStore();
        await release;

        store.GetActiveProfile().Name.Should().Be("Mine");
    }

    [Fact]
    public void FormDataService_ShouldKeepTheHistory_WhenTheFileWasLockedAtStart()
    {
        string path = PathOf("form-data.json");
        new FormDataService(_directory.Path).RecordSubmission("profile", new FormSubmission()).Should().BeTrue();
        string original = File.ReadAllText(path);
        var sut = new FormDataService(_directory.Path);

        using (Lock(path))
            sut.GetSubmissions("profile").Should().BeEmpty();

        sut.RecordSubmission("profile", new FormSubmission()).Should().BeFalse();
        File.ReadAllText(path).Should().Be(original);
        Directory.GetFiles(_directory.Path, "*.corrupt-*").Should().BeEmpty();
    }

    [Fact]
    public void AppSettingsService_ShouldKeepTheKeys_WhenTheFileWasLockedAtStart()
    {
        new AppSettingsService(_directory.Path).TrySetDeepSeekApiKey("secret", out _).Should().BeTrue();

        using (Lock(PathOf("app-settings.json")))
        {
            var sut = new AppSettingsService(_directory.Path);
            sut.HasDeepSeekApiKey.Should().BeFalse();
            sut.DeepSeekModel = "another-model";
        }

        new AppSettingsService(_directory.Path).DeepSeekApiKey.Should().Be("secret");
        Directory.GetFiles(_directory.Path, "*.corrupt-*").Should().BeEmpty();
    }

    [Fact]
    public void SpeedReaderSettingsStore_ShouldKeepTheFile_WhenItWasLockedAtStart()
    {
        string path = PathOf("speed-reader.json");
        new SpeedReaderSettingsStore(_directory.Path).Save(new SpeedReaderSettings());
        string original = File.ReadAllText(path);
        var sut = new SpeedReaderSettingsStore(_directory.Path);

        SpeedReaderSettings settings;
        using (Lock(path))
            settings = sut.Load();

        File.WriteAllText(path, original + " ");
        sut.Save(settings);
        File.ReadAllText(path).Should().Be(original + " ");
        Directory.GetFiles(_directory.Path, "*.corrupt-*").Should().BeEmpty();
    }

    private string PathOf(string fileName) => Path.Combine(_directory.Path, fileName);

    private static FileStream Lock(string path) => new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

    private static DeckProfileStore StoreNamed(string name) => new() { Profiles = [new DeckProfile { Name = name }] };
}

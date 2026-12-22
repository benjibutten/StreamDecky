using AwesomeAssertions;
using StreamDecky.Updates;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Xunit;

namespace StreamDecky.Tests;

public sealed class GitHubUpdateServiceTests
{
    [Theory]
    [InlineData("v2026.7.12", 2026, 7, 12)]
    [InlineData("2025.11.3", 2025, 11, 3)]
    public void TryParseVersion_ParsesReleaseTags(string tag, int major, int minor, int build)
    {
        Assert.True(GitHubUpdateService.TryParseVersion(tag, out Version? version));
        Assert.Equal(new Version(major, minor, build), version);
    }

    [Fact]
    public void GetReleaseZipName_IncludesVersion()
    {
        string result = GitHubUpdateService.GetReleaseZipName(new Version(2026, 7, 12));

        Assert.Equal("StreamDecky-2026.7.12-win-x64.zip", result);
    }

    [Fact]
    public void GetReleaseSetupName_IncludesVersion()
    {
        string result = GitHubUpdateService.GetReleaseSetupName(new Version(2026, 7, 12));

        Assert.Equal("StreamDecky-2026.7.12-win-x64-setup.exe", result);
    }

    [Fact]
    public void ParseChecksum_AcceptsStandardSha256File()
    {
        string hash = new('a', 64);

        string result = GitHubUpdateService.ParseChecksum($"{hash}  StreamDecky-2026.7.12-win-x64.zip");

        Assert.Equal(hash.ToUpperInvariant(), result);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-hash")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaz")]
    public void ParseChecksum_RejectsInvalidContent(string value)
    {
        Assert.Throws<InvalidDataException>(() => GitHubUpdateService.ParseChecksum(value));
    }

    [Fact]
    public async Task CheckAsync_UsesStreamDeckyLatestReleaseAndSelectsMatchingAssets()
    {
        const string zipUrl = "https://github.com/benjibutten/StreamDecky/releases/download/v2026.7.12/StreamDecky-2026.7.12-win-x64.zip";
        const string checksumUrl = $"{zipUrl}.sha256";
        string? requestedUrl = null;
        string json = $$"""
            {
              "tag_name": "v2026.7.12",
              "html_url": "https://github.com/benjibutten/StreamDecky/releases/tag/v2026.7.12",
              "assets": [
                { "name": "StreamDecky-2026.7.11-win-x64.zip", "browser_download_url": "https://example.test/wrong.zip" },
                { "name": "StreamDecky-2026.7.12-win-x64.zip", "browser_download_url": "{{zipUrl}}" },
                { "name": "StreamDecky-2026.7.12-win-x64.zip.sha256", "browser_download_url": "{{checksumUrl}}" }
              ]
            }
            """;
        using var client = new HttpClient(new StubHttpMessageHandler(request =>
        {
            requestedUrl = request.RequestUri?.AbsoluteUri;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        }));
        string stateRoot = Path.Combine(Path.GetTempPath(), $"StreamDecky-update-check-test-{Guid.NewGuid():N}");

        try
        {
            var service = new GitHubUpdateService(client, Path.Combine(stateRoot, "state.txt"));
            UpdateInfo? update = await service.CheckAsync(
                new Version(2026, 7, 11),
                force: true,
                installedWithSetup: false);

            Assert.Equal("https://api.github.com/repos/benjibutten/StreamDecky/releases/latest", requestedUrl);
            Assert.NotNull(update);
            Assert.Equal(new Uri(zipUrl), update.DownloadUri);
            Assert.Equal(new Uri(checksumUrl), update.ChecksumUri);
            Assert.False(update.IsInstaller);
        }
        finally
        {
            if (Directory.Exists(stateRoot))
                Directory.Delete(stateRoot, recursive: true);
        }
    }

    [Fact]
    public async Task CheckAsync_SelectsTheInstallerForAnInstalledCopy()
    {
        const string setupUrl = "https://github.com/benjibutten/StreamDecky/releases/download/v2026.7.12/StreamDecky-2026.7.12-win-x64-setup.exe";
        string json = $$"""
            {
              "tag_name": "v2026.7.12",
              "html_url": "https://github.com/benjibutten/StreamDecky/releases/tag/v2026.7.12",
              "assets": [
                { "name": "StreamDecky-2026.7.12-win-x64.zip", "browser_download_url": "https://example.test/update.zip" },
                { "name": "StreamDecky-2026.7.12-win-x64.zip.sha256", "browser_download_url": "https://example.test/update.zip.sha256" },
                { "name": "StreamDecky-2026.7.12-win-x64-setup.exe", "browser_download_url": "{{setupUrl}}" },
                { "name": "StreamDecky-2026.7.12-win-x64-setup.exe.sha256", "browser_download_url": "{{setupUrl}}.sha256" }
              ]
            }
            """;
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        }));
        string stateRoot = Path.Combine(Path.GetTempPath(), $"StreamDecky-update-check-test-{Guid.NewGuid():N}");

        try
        {
            var service = new GitHubUpdateService(client, Path.Combine(stateRoot, "state.txt"));
            UpdateInfo? update = await service.CheckAsync(
                new Version(2026, 7, 11),
                force: true,
                installedWithSetup: true);

            Assert.NotNull(update);
            Assert.True(update.IsInstaller);
            Assert.Equal(new Uri(setupUrl), update.DownloadUri);
            Assert.Equal(new Uri($"{setupUrl}.sha256"), update.ChecksumUri);
        }
        finally
        {
            if (Directory.Exists(stateRoot))
                Directory.Delete(stateRoot, recursive: true);
        }
    }

    [Fact]
    public void GetValidatedWorkDirectory_AcceptsDownloadFoldersInTempAndTheInstallFolderOnly()
    {
        string install = Path.Combine(Path.GetTempPath(), "Somewhere", "StreamDecky");
        string inTemp = Path.Combine(Path.GetTempPath(), "StreamDecky-update-abc");
        string inInstall = Path.Combine(install, "StreamDecky-update-abc");

        Assert.Equal(inTemp, UpdateInstaller.GetValidatedWorkDirectory(inTemp, install));
        Assert.Equal(inInstall, UpdateInstaller.GetValidatedWorkDirectory(inInstall + Path.DirectorySeparatorChar, install));
        Assert.Throws<InvalidOperationException>(() =>
            UpdateInstaller.GetValidatedWorkDirectory(Path.Combine(install, "Music"), install));
        Assert.Throws<InvalidOperationException>(() =>
            UpdateInstaller.GetValidatedWorkDirectory(Path.Combine(install, "sub", "StreamDecky-update-abc"), install));
        Assert.Throws<InvalidOperationException>(() =>
            UpdateInstaller.GetValidatedWorkDirectory(Path.Combine(inTemp, "..", "..", "StreamDecky-update-abc"), install));
    }

    [Fact]
    public async Task OpenVerifiedAsync_ShouldKeepTheFileRunnableButUnchangeable_WhenTheHashMatches()
    {
        using var directory = new TemporaryDirectory();
        string path = Path.Combine(directory.Path, "setup.exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "whoami.exe"), path);
        string hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

        await using (await GitHubUpdateService.OpenVerifiedAsync(path, hash))
        {
            ((Action)(() => File.WriteAllText(path, "swapped"))).Should().Throw<IOException>();
            ((Action)(() => File.Delete(path))).Should().Throw<IOException>();
            ((Action)(() => File.Move(path, path + ".old"))).Should().Throw<IOException>();
            ((Action)(() => Directory.Move(directory.Path, directory.Path + ".old"))).Should().Throw<IOException>();

            using var process = System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo(path) { CreateNoWindow = true, RedirectStandardOutput = true })!;
            await process.StandardOutput.ReadToEndAsync();
            await process.WaitForExitAsync();
            process.ExitCode.Should().Be(0);
        }
    }

    [Fact]
    public async Task OpenVerifiedAsync_ShouldReleaseTheFile_WhenTheHashDiffers()
    {
        using var directory = new TemporaryDirectory();
        string path = Path.Combine(directory.Path, "setup.exe");
        File.WriteAllText(path, "tampered");

        Func<Task> open = () => GitHubUpdateService.OpenVerifiedAsync(path, new string('A', 64));

        await open.Should().ThrowAsync<InvalidDataException>();
        File.Delete(path);
    }

    [Fact]
    public async Task VerifySha256Async_AcceptsMatchAndRejectsMismatch()
    {
        byte[] download = Encoding.UTF8.GetBytes("StreamDecky release archive");
        string expectedHash = Convert.ToHexString(SHA256.HashData(download));

        await GitHubUpdateService.VerifySha256Async(
            new MemoryStream(download),
            expectedHash);
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            GitHubUpdateService.VerifySha256Async(
                new MemoryStream(download),
                new string('0', 64)));
    }

    [Fact]
    public void InstallFiles_UpdatesReleaseFilesAndPreservesOtherFiles()
    {
        string root = Path.Combine(Path.GetTempPath(), $"StreamDecky-update-test-{Guid.NewGuid():N}");
        string staging = Path.Combine(root, "staging");
        string install = Path.Combine(root, "install");
        string backup = Path.Combine(root, "backup");
        try
        {
            Directory.CreateDirectory(staging);
            Directory.CreateDirectory(install);
            File.WriteAllText(Path.Combine(staging, "StreamDecky.exe"), "new version");
            File.WriteAllText(Path.Combine(staging, "NOTICE.txt"), "new notice");
            File.WriteAllText(Path.Combine(install, "StreamDecky.exe"), "old version");
            File.WriteAllText(Path.Combine(install, "user-file.txt"), "keep me");

            UpdateInstaller.InstallFiles(staging, install, backup);

            Assert.Equal("new version", File.ReadAllText(Path.Combine(install, "StreamDecky.exe")));
            Assert.Equal("new notice", File.ReadAllText(Path.Combine(install, "NOTICE.txt")));
            Assert.Equal("keep me", File.ReadAllText(Path.Combine(install, "user-file.txt")));
            Assert.Equal("old version", File.ReadAllText(Path.Combine(backup, "StreamDecky.exe")));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _handler;

        public StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) =>
            _handler = handler;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(_handler(request));
    }
}

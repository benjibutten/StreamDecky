using System.IO;
using AwesomeAssertions;
using StreamDecky.Models;
using StreamDecky.Services;
using StreamDecky.ViewModels;
using Xunit;

namespace StreamDecky.Tests;

public sealed class MainViewModelImportTests : IDisposable
{
    private readonly TemporaryDirectory _directory = new();
    private readonly MainViewModel _sut;

    public MainViewModelImportTests() => _sut = _directory.CreateViewModel();

    public void Dispose()
    {
        _sut.Dispose();
        _directory.Dispose();
    }

    [Theory]
    [InlineData("""{"Name":"Broken","Pages":[{"Buttons":[null]}]}""")]
    [InlineData("""{"Name":"Broken","Pages":[{"Buttons":[{"Title":null,"Steps":null}]}]}""")]
    [InlineData("""{"Name":"Broken","Pages":[{"Buttons":[{"Steps":[null]}]}]}""")]
    [InlineData("""{"Name":"Broken","Pages":[null],"VirtualLayouts":[null],"NotePages":[null]}""")]
    [InlineData("""{"Name":"Broken","QuickTextItems":[null],"QuickTextCategories":[null],"QuickTextActionSteps":[null]}""")]
    [InlineData("""{"Name":"Broken","FormTemplates":[{"Fields":[null],"Counters":[null],"ActionSteps":[null]}]}""")]
    public void ImportProfile_ShouldLeaveAProfileThatLoadsAgain_WhenTheFileContainsNulls(string json)
    {
        _sut.ImportProfileCommand.Execute(ProfileService.DeserializeProfileJson(json));
        _sut.OverlayBackgroundColor = "#123456";
        _sut.Dispose();

        using MainViewModel restarted = _directory.CreateViewModel();

        restarted.ActiveProfileName.Should().Be("Broken");
        restarted.OverlayBackgroundColor.Should().Be("#123456");
        restarted.Buttons.Should().HaveCount(restarted.ButtonSlots);
    }

    [Fact]
    public void ImportProfile_ShouldKeepThePreviousProfile_WhenTheImportedOneCannotBeShown()
    {
        string previousName = _sut.ActiveProfileName;
        var unusable = new DeckProfile { Name = "Unusable", Pages = [new DeckPage { Buttons = [null!] }] };

        Action import = () => _sut.ImportProfileCommand.Execute(unusable);

        import.Should().Throw<Exception>();
        _sut.ActiveProfileName.Should().Be(previousName);
        _sut.ProfileOptions.Should().ContainSingle();

        _sut.Dispose();
        new ProfileService(_directory.Path).LoadStore().Profiles.Should().ContainSingle(profile => profile.Name == previousName);
    }

}

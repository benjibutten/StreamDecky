using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using AwesomeAssertions;
using StreamDecky.Models;

using StreamDecky.ViewModels;
using Xunit;

namespace StreamDecky.Tests;

public sealed class MainViewModelLayoutTests : IDisposable
{
    private readonly TemporaryDirectory _directory = new();
    private readonly MainViewModel _sut;

    public MainViewModelLayoutTests() => _sut = _directory.CreateViewModel();

    public void Dispose()
    {
        _sut.Dispose();
        _directory.Dispose();
    }

    [Fact]
    public void Rows_ShouldBringButtonsBack_WhenTheGridIsShrunkAndEnlarged()
    {
        _sut.AddPageCommand.Execute(null);
        TitleEveryButton();
        _sut.PreviousPageCommand.Execute(null);
        TitleEveryButton();
        string[] titles = [.. _sut.Buttons.Select(button => button.Title)];

        _sut.Rows = 1;
        _sut.Buttons.Should().HaveCount(_sut.Columns);
        _sut.Rows = 3;

        _sut.Buttons.Select(button => button.Title).Should().Equal(titles);
        _sut.NextPageCommand.Execute(null);
        _sut.Buttons.Select(button => button.Title).Should().Equal(titles);
    }

    [Fact]
    public void Rows_ShouldKeepHiddenButtons_WhenTheProfileIsReloaded()
    {
        TitleEveryButton();
        _sut.Rows = 1;
        _sut.Dispose();

        using MainViewModel restarted = _directory.CreateViewModel();
        restarted.Buttons.Should().HaveCount(restarted.Columns);
        restarted.Rows = 3;

        restarted.Buttons.Should().OnlyContain(button => button.IsConfigured);
    }

    [Fact]
    public void DuplicateButton_ShouldDoNothing_WhenOnlyHiddenSlotsAreEmpty()
    {
        _sut.Rows = 1;
        TitleEveryButton();
        _sut.SelectButtonCommand.Execute(_sut.Buttons[0]);

        _sut.DuplicateButtonCommand.Execute(null);

        _sut.Profile.Pages[0].Buttons.Skip(_sut.ButtonSlots).Should().OnlyContain(button => button.Title == string.Empty);
    }

    [Theory]
    [InlineData("add page")]
    [InlineData("add virtual layout")]
    [InlineData("rename page")]
    [InlineData("remove page")]
    [InlineData("add profile")]
    public void TargetLayoutId_ShouldSurvive_WhenTheListOfLayoutsIsRebuilt(string change)
    {
        Exception? failure = null;
        var thread = new Thread(() => failure = Record.Exception(() =>
        {
            _sut.AddPageCommand.Execute(null);
            _sut.AddVirtualLayoutCommand.Execute(null);
            string target = _sut.LayoutTargets[^1].Id;
            _sut.ExitVirtualLayoutCommand.Execute(null);
            ButtonConfig config = _sut.Buttons[0].Config;
            _sut.Buttons[0].ActionType = ActionType.LayoutNavigation;
            _sut.Buttons[0].TargetLayoutId = target;
            _sut.SelectButtonCommand.Execute(_sut.Buttons[0]);
            ComboBox dropdown = CreateTargetDropdown();
            dropdown.SelectedValue.Should().Be(target);

            switch (change)
            {
                case "add page": _sut.AddPageCommand.Execute(null); break;
                case "add virtual layout": _sut.AddVirtualLayoutCommand.Execute(null); break;
                case "rename page": _sut.RenamePageCommand.Execute("Renamed"); break;
                case "remove page": _sut.RemovePageCommand.Execute(null); break;
                case "add profile": _sut.AddProfileCommand.Execute(null); break;
            }

            config.TargetLayoutId.Should().Be(target);
            string[] layoutIds = [.. _sut.Profile.Pages.Concat(_sut.Profile.VirtualLayouts).Select(layout => layout.Id)];
            _sut.LayoutTargets.Select(option => option.Id).Should().Equal(layoutIds);
            if (change == "rename page")
            {
                dropdown.SelectedItem.Should().BeOfType<LayoutTargetOption>().Which.Id.Should().Be(target);
                _sut.LayoutTargets[_sut.CurrentPageIndex].Label.Should().EndWith("Renamed");
            }
        }));
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        failure.Should().BeNull();
    }

    // Bound the way MainWindow.xaml binds its Target Layout dropdown.
    private ComboBox CreateTargetDropdown()
    {
        var dropdown = new ComboBox { DataContext = _sut, SelectedValuePath = nameof(LayoutTargetOption.Id) };
        dropdown.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(MainViewModel.LayoutTargets)));
        dropdown.SetBinding(
            Selector.SelectedValueProperty,
            new Binding("SelectedButton.TargetLayoutId") { Mode = BindingMode.TwoWay });
        return dropdown;
    }

    private void TitleEveryButton()
    {
        foreach (ButtonViewModel button in _sut.Buttons)
            button.Title = $"Button {button.Index}";
    }
}

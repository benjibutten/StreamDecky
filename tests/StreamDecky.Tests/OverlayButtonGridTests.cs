using System.Windows;
using System.Windows.Threading;
using AwesomeAssertions;
using StreamDecky.ViewModels;
using StreamDecky.Views;
using Xunit;

namespace StreamDecky.Tests;

public sealed class OverlayButtonGridTests
{
    [Theory]
    [InlineData(-5000, -5000)]
    [InlineData(5000, 5000)]
    public void ClampButtonGridToBounds_ShouldMoveTheButtonsBack_WhenTheyAreOutsideTheScreen(double x, double y)
    {
        Rect screen = default;
        Rect buttons = default;

        RunWithOverlay((viewModel, sut) =>
        {
            viewModel.GridOffsetX = x;
            viewModel.GridOffsetY = y;

            sut.ClampButtonGridToBounds();

            screen = new Rect(sut.OverlayRoot.RenderSize);
            buttons = sut.ButtonGridContainer
                .TransformToAncestor(sut.OverlayRoot)
                .TransformBounds(new Rect(sut.ButtonGridContainer.RenderSize));
        });

        screen.Width.Should().Be(1920);
        buttons.Width.Should().BeGreaterThan(0);
        buttons.Left.Should().BeGreaterThanOrEqualTo(screen.Left - 0.01);
        buttons.Top.Should().BeGreaterThanOrEqualTo(screen.Top - 0.01);
        buttons.Right.Should().BeLessThanOrEqualTo(screen.Right + 0.01);
        buttons.Bottom.Should().BeLessThanOrEqualTo(screen.Bottom + 0.01);
    }

    [Fact]
    public void ClampButtonGridToBounds_ShouldLeaveThePositionAlone_WhenTheButtonsAreOnTheScreen()
    {
        Point offset = default;

        RunWithOverlay((viewModel, sut) =>
        {
            viewModel.GridOffsetX = -20;
            viewModel.GridOffsetY = 15;

            sut.ClampButtonGridToBounds();

            offset = new Point(viewModel.GridOffsetX, viewModel.GridOffsetY);
        });

        offset.Should().Be(new Point(-20, 15));
    }

    private static void RunWithOverlay(Action<MainViewModel, OverlayWindow> test)
    {
        Exception? failure = null;
        var thread = new Thread(() => failure = Record.Exception(() =>
        {
            using var directory = new TemporaryDirectory();
            using MainViewModel viewModel = directory.CreateViewModel();
            var window = new OverlayWindow(viewModel);
            try
            {
                // A window that is never shown does not lay out its content.
                window.OverlayRoot.Measure(new Size(1920, 1080));
                window.OverlayRoot.Arrange(new Rect(0, 0, 1920, 1080));
                window.Dispatcher.Invoke(() => { }, DispatcherPriority.Loaded);
                window.OverlayRoot.UpdateLayout();

                test(viewModel, window);
            }
            finally
            {
                window.Close();
            }
        }));
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        failure.Should().BeNull();
    }
}

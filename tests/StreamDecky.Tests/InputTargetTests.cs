using AwesomeAssertions;
using StreamDecky.Models;
using StreamDecky.Services;
using Xunit;

namespace StreamDecky.Tests;

public sealed class InputTargetTests
{
    private const uint Game = 1_000_001;
    private const uint Chat = 1_000_002;

    private uint _foreground = Game;
    private volatile bool _overlayOpen;
    private readonly InputTarget _sut;

    public InputTargetTests() => _sut = new InputTarget(Game, () => _foreground, () => _overlayOpen);

    [Fact]
    public void ThrowIfLost_ShouldNotThrow_WhenTheTargetHasFocus()
    {
        _sut.Invoking(sut => sut.ThrowIfLost()).Should().NotThrow();
    }

    [Theory]
    [InlineData(Chat)]
    [InlineData(0u)]
    public void ThrowIfLost_ShouldThrow_WhenAnotherOrNoProgramHasFocus(uint foreground)
    {
        _foreground = foreground;

        _sut.Invoking(sut => sut.ThrowIfLost()).Should().Throw<InputTargetLostException>();
    }

    [Fact]
    public void ThrowIfLost_ShouldThrow_WhenTheTargetWindowWasGoneFromTheStart()
    {
        InputTarget.ForWindow(IntPtr.Zero, () => false).Invoking(sut => sut.ThrowIfLost()).Should().Throw<InputTargetLostException>();
    }

    [Fact]
    public async Task FollowForegroundAsync_ShouldAcceptTheProgramThatHasFocus_WhenTheOverlayIsClosed()
    {
        _foreground = Chat;

        await _sut.FollowForegroundAsync();

        _sut.Invoking(sut => sut.ThrowIfLost()).Should().NotThrow();
    }

    [Fact]
    public async Task FollowForegroundAsync_ShouldNotMakeStreamDeckyATarget_WhenItHasFocus()
    {
        _foreground = (uint)Environment.ProcessId;

        await _sut.FollowForegroundAsync();

        _sut.Invoking(sut => sut.ThrowIfLost()).Should().Throw<InputTargetLostException>();
    }

    [Fact]
    public async Task EnsureFocusedAsync_ShouldWaitForTheOverlayToClose_WhenItOpensOverTheTarget()
    {
        _overlayOpen = true;
        _foreground = (uint)Environment.ProcessId;

        Task focused = _sut.EnsureFocusedAsync();
        await Task.Delay(200);
        focused.IsCompleted.Should().BeFalse();

        _overlayOpen = false;
        _foreground = Game;
        await focused.Awaiting(task => task).Should().NotThrowAsync();
    }

    [Fact]
    public async Task EnsureFocusedAsync_ShouldThrow_WhenAnotherProgramHasFocusAfterTheOverlayCloses()
    {
        _overlayOpen = true;
        Task focused = _sut.EnsureFocusedAsync();

        _foreground = Chat;
        _overlayOpen = false;

        await focused.Awaiting(task => task).Should().ThrowAsync<InputTargetLostException>();
    }

    [Fact]
    public async Task FollowForegroundAsync_ShouldFollowTheProgramBehindTheOverlay_WhenTheOverlayCloses()
    {
        _overlayOpen = true;
        _foreground = (uint)Environment.ProcessId;
        Task followed = _sut.FollowForegroundAsync();

        _foreground = Chat;
        _overlayOpen = false;
        await followed;

        _sut.Invoking(sut => sut.ThrowIfLost()).Should().NotThrow();
    }

    [Fact]
    public async Task ExecuteAsync_ShouldStopAndReportIt_WhenTheTargetIsLost()
    {
        int reported = 0;
        void OnTargetLost() => reported++;
        var button = new ButtonConfig
        {
            // A lone modifier presses no key, should this ever get as far as sending.
            Steps = [new ActionStep { Type = ActionStepType.KeyPress, KeyText = "+" }]
        };
        _foreground = Chat;
        InputActionGate.TargetLost += OnTargetLost;
        try
        {
            await new MultiActionService().ExecuteAsync(button, _sut);
        }
        finally
        {
            InputActionGate.TargetLost -= OnTargetLost;
        }

        reported.Should().Be(1);
    }
}

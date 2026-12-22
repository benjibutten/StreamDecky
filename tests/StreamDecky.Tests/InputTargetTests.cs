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
    private readonly InputTarget _sut;

    public InputTargetTests() => _sut = new InputTarget(Game, () => _foreground);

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
        InputTarget.ForWindow(IntPtr.Zero).Invoking(sut => sut.ThrowIfLost()).Should().Throw<InputTargetLostException>();
    }

    [Fact]
    public void FollowForeground_ShouldAcceptTheProgramThatHasFocus()
    {
        _foreground = Chat;

        _sut.FollowForeground();

        _sut.Invoking(sut => sut.ThrowIfLost()).Should().NotThrow();
    }

    [Fact]
    public void FollowForeground_ShouldNotMakeStreamDeckyATarget_WhenItHasFocus()
    {
        _foreground = (uint)Environment.ProcessId;

        _sut.FollowForeground();

        _sut.Invoking(sut => sut.ThrowIfLost()).Should().Throw<InputTargetLostException>();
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

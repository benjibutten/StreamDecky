using System.Runtime.InteropServices;

namespace StreamDecky.Services;

/// <summary>
/// The program an action's keys are meant for, so that they are never sent to whichever
/// window happens to have focus. One instance belongs to one run of an action.
/// </summary>
public sealed class InputTarget
{
    private static readonly TimeSpan OverlayPollInterval = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan FocusReturnDelay = TimeSpan.FromMilliseconds(500);

    private readonly Func<uint> _getForegroundProcessId;
    private readonly Func<bool> _isOverlayOpen;
    private uint _processId;

    internal InputTarget(uint processId, Func<uint> getForegroundProcessId, Func<bool> isOverlayOpen)
    {
        _processId = processId;
        _getForegroundProcessId = getForegroundProcessId;
        _isOverlayOpen = isOverlayOpen;
    }

    /// <summary>
    /// Targets the program that owns <paramref name="window"/>. When the window no longer
    /// exists, <see cref="ThrowIfLost"/> always throws. <paramref name="isOverlayOpen"/> is
    /// called from background threads.
    /// </summary>
    public static InputTarget ForWindow(IntPtr window, Func<bool> isOverlayOpen) =>
        new(ProcessIdOf(window), () => ProcessIdOf(GetForegroundWindow()), isOverlayOpen);

    /// <summary>
    /// Waits for as long as the overlay is open, and then does the same as
    /// <see cref="ThrowIfLost"/>. An action is thereby paused, not stopped, when the user
    /// opens the overlay before it is done.
    /// </summary>
    public async Task EnsureFocusedAsync()
    {
        await WaitWhileOverlayIsOpenAsync().ConfigureAwait(false);
        ThrowIfLost();
    }

    /// <summary>
    /// Throws <see cref="InputTargetLostException"/> unless the target has focus. StreamDecky
    /// itself is never a valid target: keys sent to the editor would change its buttons.
    /// </summary>
    public void ThrowIfLost()
    {
        if (_processId == 0
            || _processId == (uint)Environment.ProcessId
            || _getForegroundProcessId() != _processId)
        {
            throw new InputTargetLostException();
        }
    }

    /// <summary>
    /// Retargets the program that has focus once the overlay is closed. For use after sending
    /// keys, since they may have opened another program on purpose.
    /// </summary>
    public async Task FollowForegroundAsync()
    {
        await WaitWhileOverlayIsOpenAsync().ConfigureAwait(false);
        _processId = _getForegroundProcessId();
    }

    private async Task WaitWhileOverlayIsOpenAsync()
    {
        // Looped because the overlay can open again before focus is back.
        while (_isOverlayOpen())
        {
            while (_isOverlayOpen())
                await Task.Delay(OverlayPollInterval).ConfigureAwait(false);

            await Task.Delay(FocusReturnDelay).ConfigureAwait(false);
        }
    }

    private static uint ProcessIdOf(IntPtr window)
    {
        _ = GetWindowThreadProcessId(window, out uint processId);
        return processId;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
}

public sealed class InputTargetLostException()
    : Exception("The program that the keys were meant for no longer has focus.");

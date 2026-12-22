using System.Runtime.InteropServices;

namespace StreamDecky.Services;

/// <summary>
/// The program an action's keys are meant for, so that they are never sent to whichever
/// window happens to have focus. One instance belongs to one run of an action.
/// </summary>
public sealed class InputTarget
{
    private readonly Func<uint> _getForegroundProcessId;
    private uint _processId;

    internal InputTarget(uint processId, Func<uint> getForegroundProcessId)
    {
        _processId = processId;
        _getForegroundProcessId = getForegroundProcessId;
    }

    /// <summary>
    /// Targets the program that owns <paramref name="window"/>. When the window no longer
    /// exists, <see cref="ThrowIfLost"/> always throws.
    /// </summary>
    public static InputTarget ForWindow(IntPtr window) =>
        new(ProcessIdOf(window), () => ProcessIdOf(GetForegroundWindow()));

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
    /// Retargets the program that has focus. For use after sending keys, since they may have
    /// opened another program on purpose.
    /// </summary>
    public void FollowForeground() => _processId = _getForegroundProcessId();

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

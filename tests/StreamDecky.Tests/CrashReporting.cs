using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace StreamDecky.Tests;

internal static class CrashReporting
{
    // The test runner starts this process with Windows Error Reporting off, so a crash in
    // native code would leave neither an event nor a dump behind.
    [ModuleInitializer]
    internal static void Enable() => _ = SetErrorMode(0);

    [DllImport("kernel32.dll")]
    private static extern uint SetErrorMode(uint mode);
}

using System.Windows;
using StreamDecky.Helpers;
using StreamDecky.Models;

using Application = System.Windows.Application;
using Clipboard = System.Windows.Clipboard;

namespace StreamDecky.Services;

public class TextInputActionService
{
    public virtual void Execute(ButtonConfig config, InputTarget target, bool useNaturalTyping = false)
    {
        if (string.IsNullOrEmpty(config.Text))
            return;

        switch (config.TextMode)
        {
            case TextMode.PasteFromClipboard:
                ExecutePaste(config.Text, config.PressEnterAfter, target);
                break;
            case TextMode.SimulateTyping:
                ExecuteSimulateTyping(config.Text, config.PressEnterAfter, useNaturalTyping, target);
                break;
        }
    }

    private void ExecutePaste(string text, bool pressEnter, InputTarget target)
    {
        RunDetached(() => InputActionGate.RunAsync(async () =>
        {
            await Task.Delay(500);
            target.ThrowIfLost();
            await Application.Current.Dispatcher.InvokeAsync(() => Clipboard.SetText(text));
            target.ThrowIfLost();
            await InputSimulator.SendPasteAsync();
            if (pressEnter)
            {
                await Task.Delay(50);
                target.ThrowIfLost();
                await InputSimulator.SendEnterAsync();
            }
        }));
    }

    private void ExecuteSimulateTyping(string text, bool pressEnter, bool useNaturalTyping, InputTarget target)
    {
        RunDetached(() => InputActionGate.RunAsync(async () =>
        {
            await Task.Delay(500);
            await InputSimulator.SendTextAsync(text, target, useNaturalCadence: useNaturalTyping);
            if (pressEnter)
            {
                await Task.Delay(50);
                target.ThrowIfLost();
                await InputSimulator.SendEnterAsync();
            }
        }));
    }

    private static void RunDetached(Func<Task> operation)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await operation().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                AppDiagnostics.Warning("Background text input action failed.", ex);
            }
        });
    }
}

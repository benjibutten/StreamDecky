using System.Windows;
using StreamDecky.Helpers;
using StreamDecky.Models;

using Application = System.Windows.Application;
using Clipboard = System.Windows.Clipboard;

namespace StreamDecky.Services;

public class MultiActionService
{
    public const string ClipboardTextToken = "{{clipboardText}}";

    private static readonly string[] ClipboardTextTokens =
    {
        ClipboardTextToken,
        "{{clipboard}}",
        "{{itemText}}",
        "{{text}}"
    };

    public virtual async Task ExecuteAsync(ButtonConfig config, InputTarget target, bool useNaturalTyping = false)
    {
        await InputActionGate.RunAsync(() => ExecuteStepsAsync(config.Steps, itemText: null, useNaturalTyping, target));
    }

    /// <summary>
    /// Executes a list of action steps on behalf of a clipboard item. For TextInput steps with
    /// empty Text, the provided <paramref name="itemText"/> is injected automatically.
    /// </summary>
    public virtual void ExecuteWithItemText(IEnumerable<ActionStep> steps, string itemText, InputTarget target, bool useNaturalTyping = false)
    {
        RunDetached(() => InputActionGate.RunAsync(() => ExecuteStepsAsync(steps, itemText, useNaturalTyping, target)));
    }

    /// <summary>
    /// Synchronous fire-and-forget wrapper for button clicks.
    /// </summary>
    public virtual void ExecuteKeyPress(string keyText, InputTarget target)
    {
        if (string.IsNullOrEmpty(keyText)) return;

        RunDetached(() => InputActionGate.RunAsync(async () =>
        {
            await Task.Delay(500);
            await target.EnsureFocusedAsync();
            await InputSimulator.SendKeyPressAsync(keyText);
        }));
    }

    private static async Task ExecuteStepsAsync(IEnumerable<ActionStep> steps, string? itemText, bool useNaturalTyping, InputTarget target)
    {
        // Longer delay for focus transfer to the target window.
        await Task.Delay(500);
        await target.EnsureFocusedAsync();

        bool keysSent = false;
        foreach (var step in steps)
        {
            if (step.Type == ActionStepType.Delay)
            {
                await Task.Delay(Math.Max(1, step.DelayMs));
                continue;
            }

            // The previous step may have opened the program that this one is for.
            if (keysSent)
                await target.FollowForegroundAsync();
            await target.EnsureFocusedAsync();
            keysSent = true;

            switch (step.Type)
            {
                case ActionStepType.KeyPress:
                    if (!string.IsNullOrEmpty(step.KeyText))
                        await InputSimulator.SendKeyPressAsync(step.KeyText);
                    break;
                case ActionStepType.TextInput:
                    await ExecuteResolvedTextStepAsync(step, itemText, useNaturalTyping, target);
                    break;
            }
        }
    }

    private static async Task ExecuteResolvedTextStepAsync(ActionStep step, string? itemText, bool useNaturalTyping, InputTarget target)
    {
        string resolvedText = ResolveClipboardTextTemplate(step.Text, itemText);
        if (string.IsNullOrEmpty(resolvedText))
            return;

        var effective = new ActionStep
        {
            Type = step.Type,
            KeyText = step.KeyText,
            Text = resolvedText,
            TextMode = step.TextMode,
            PressEnterAfter = step.PressEnterAfter,
            DelayMs = step.DelayMs,
        };

        await ExecuteTextStepAsync(effective, useNaturalTyping, target);
    }

    private static string ResolveClipboardTextTemplate(string template, string? itemText)
    {
        string textValue = itemText ?? string.Empty;
        if (string.IsNullOrEmpty(template))
            return textValue;

        string resolved = template;
        foreach (string token in ClipboardTextTokens)
            resolved = resolved.Replace(token, textValue, StringComparison.Ordinal);

        return resolved;
    }

    private static async Task ExecuteTextStepAsync(ActionStep step, bool useNaturalTyping, InputTarget target)
    {
        if (string.IsNullOrEmpty(step.Text)) return;

        if (step.TextMode == TextMode.PasteFromClipboard)
        {
            bool copied = await Application.Current.Dispatcher.InvokeAsync(() => ClipboardHelper.TrySetText(step.Text));
            if (!copied)
                throw new InvalidOperationException("The clipboard is in use by another application; the multi-action was stopped before pasting.");

            // Not a wait: something copied in the overlay meanwhile would be pasted instead.
            target.ThrowIfLost();
            await InputSimulator.SendPasteAsync();
        }
        else
        {
            await InputSimulator.SendTextAsync(step.Text, target, useNaturalCadence: useNaturalTyping);
        }

        if (step.PressEnterAfter)
        {
            await target.EnsureFocusedAsync();
            await InputSimulator.SendEnterAsync();
        }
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
                AppDiagnostics.Warning("Background multi-action execution failed.", ex);
            }
        });
    }
}

using System.Drawing;
using FlaUI.Core.AutomationElements;
using FlaUI.UIA3;
using WorkBuddyAutoContinue.Models;

namespace WorkBuddyAutoContinue.Services;

internal sealed class ContinuationSender
{
    private readonly LocalizationService _localization;

    public ContinuationSender(LocalizationService localization)
    {
        _localization = localization;
    }

    public SendOutcome Send(UIA3Automation automation, WorkBuddyWindow window, string text)
    {
        if (!WindowActivation.Activate(window.Handle))
        {
            return Fail("send.activateFailed");
        }

        var bounds = WindowActivation.GetBounds(window.Handle);
        AutomationElement? input = null;
        for (var attempt = 0; attempt < 4 && input is null && !bounds.IsEmpty; attempt++)
        {
            if (attempt > 0)
            {
                Thread.Sleep(250);
            }

            input = WorkBuddyAccessibilityReader.FindInput(automation, window.Handle, bounds);
        }

        var before = input is null ? null : WorkBuddyAccessibilityReader.ReadValue(input);
        var canReadInput = input is not null && before is not null;

        if (input is not null)
        {
            FocusInput(input, bounds);
        }
        else
        {
            ClickInputFallback(bounds);
        }

        Thread.Sleep(160);
        if (!WindowActivation.IsForeground(window.Handle))
        {
            return Fail("send.activateFailed");
        }

        var clipboard = NativeInput.CaptureClipboard();
        if (!NativeInput.SetClipboardText(text))
        {
            NativeInput.RestoreClipboard(clipboard);
            return Fail("send.clipboardFailed");
        }

        try
        {
            var hadDraft = canReadInput && HasDraft(before);
            if (hadDraft)
            {
                NativeInput.SendCtrlA();
                Thread.Sleep(70);
                NativeInput.SendBackspace();
                Thread.Sleep(140);
            }
            else if (!canReadInput)
            {
                // Focus could not be confirmed; select-all lets the paste replace any existing draft instead of appending.
                NativeInput.SendCtrlA();
                Thread.Sleep(70);
            }

            NativeInput.SendCtrlV();
            if (canReadInput)
            {
                var expected = Normalize(text);
                if (!WaitFor(() => MatchesValue(input!, expected), 700))
                {
                    NativeInput.SendCtrlA();
                    Thread.Sleep(80);
                    NativeInput.SendCtrlV();
                    if (!WaitFor(() => MatchesValue(input!, expected), 800))
                    {
                        return Fail("send.pasteFailed");
                    }
                }
            }
            else
            {
                Thread.Sleep(280);
            }

            NativeInput.SendEnter();

            if (canReadInput)
            {
                if (WaitFor(() => !HasDraft(WorkBuddyAccessibilityReader.ReadValue(input!)), 450))
                {
                    return new SendOutcome(true, _localization["send.verified"]);
                }

                NativeInput.SendCtrlEnter();
                if (WaitFor(() => !HasDraft(WorkBuddyAccessibilityReader.ReadValue(input!)), 600))
                {
                    return new SendOutcome(true, _localization["send.verified"]);
                }

                return Fail("send.inputNotEmpty");
            }

            Thread.Sleep(380);
            return new SendOutcome(true, _localization["send.unverified"]);
        }
        finally
        {
            Thread.Sleep(80);
            NativeInput.RestoreClipboard(clipboard);
        }
    }

    private static void FocusInput(AutomationElement input, Rectangle bounds)
    {
        try
        {
            input.Focus();
        }
        catch (Exception)
        {
        }

        Thread.Sleep(60);
        var rect = input.BoundingRectangle;
        if (rect.Width > 0 && rect.Height > 0)
        {
            NativeInput.ClickAt(rect.Left + rect.Width / 2, rect.Top + rect.Height / 2);
        }
        else
        {
            ClickInputFallback(bounds);
        }

        Thread.Sleep(120);
    }

    private static void ClickInputFallback(Rectangle bounds)
    {
        if (bounds.IsEmpty)
        {
            return;
        }

        var x = bounds.Left + bounds.Width / 2;
        var y = bounds.Bottom - Math.Clamp((int)(bounds.Height * 0.11), 80, 130);
        NativeInput.ClickAt(x, y);
        Thread.Sleep(150);
    }

    private static bool HasDraft(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        // Chromium prefixes the value with a BOM and newline; strip zero-width marks before deciding whether it is empty.
        var trimmed = value.Replace("\uFEFF", "").Replace("\u200B", "").Trim();
        return trimmed.Length > 0 && !WorkBuddyAccessibilityReader.LooksLikePlaceholder(trimmed);
    }

    private static string Normalize(string value)
    {
        var cleaned = value.Replace("\uFEFF", "").Replace("\u200B", "");
        return string.Join(' ', cleaned.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private static bool MatchesValue(AutomationElement input, string expected)
    {
        var value = WorkBuddyAccessibilityReader.ReadValue(input);
        return value is not null && string.Equals(Normalize(value), expected, StringComparison.Ordinal);
    }

    private static bool WaitFor(Func<bool> condition, int timeoutMilliseconds)
    {
        var deadline = Environment.TickCount64 + timeoutMilliseconds;
        while (true)
        {
            if (condition())
            {
                return true;
            }

            if (Environment.TickCount64 >= deadline)
            {
                return false;
            }

            Thread.Sleep(60);
        }
    }

    private SendOutcome Fail(string detailKey) => new(false, _localization[detailKey]);
}

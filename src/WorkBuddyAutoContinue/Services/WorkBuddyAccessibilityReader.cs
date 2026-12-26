using System.Drawing;
using System.Text.RegularExpressions;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.UIA3;

namespace WorkBuddyAutoContinue.Services;

internal static partial class WorkBuddyAccessibilityReader
{
    public static IReadOnlyList<string> ReadTexts(UIA3Automation automation, IntPtr handle)
    {
        try
        {
            var root = automation.FromHandle(handle);
            var elements = root.FindAllDescendants(condition => condition.ByControlType(ControlType.Text));
            var texts = new List<string>(elements.Length);
            foreach (var element in elements)
            {
                var name = element.Name;
                if (!string.IsNullOrWhiteSpace(name))
                {
                    texts.Add(name);
                }
            }

            return texts;
        }
        catch (Exception)
        {
            // UIA throws COM/timeout exceptions while Chromium rebuilds its tree; an empty read is retried next tick.
            return [];
        }
    }

    public static AutomationElement? FindInput(UIA3Automation automation, IntPtr handle, Rectangle windowBounds)
    {
        try
        {
            var root = automation.FromHandle(handle);
            var candidates = root.FindAllDescendants(condition =>
                condition.ByControlType(ControlType.Edit).Or(condition.ByControlType(ControlType.Document)));

            AutomationElement? best = null;
            var bestScore = double.MinValue;

            foreach (var element in candidates)
            {
                try
                {
                    if (!element.IsEnabled || element.IsOffscreen)
                    {
                        continue;
                    }

                    var rect = element.BoundingRectangle;
                    if (rect.Width < 200 || rect.Height < 18 || rect.Height > windowBounds.Height * 0.5)
                    {
                        continue;
                    }

                    if (rect.Top < windowBounds.Top + windowBounds.Height * 0.25 || rect.Bottom > windowBounds.Bottom + 8)
                    {
                        continue;
                    }

                    var score = rect.Width + (element.ControlType == ControlType.Edit ? 500 : 0);
                    var hint = $"{ReadProperty(() => element.Name)} {ReadProperty(() => element.HelpText)} {ReadProperty(() => element.AutomationId)}";
                    if (InputHintRegex().IsMatch(hint))
                    {
                        score += 10_000;
                    }

                    // Chromium's contenteditable exposes the placeholder as the value; its other properties throw on some editions.
                    var value = ReadValue(element);
                    if (value is not null && (LooksLikePlaceholder(value) || InputHintRegex().IsMatch(value)))
                    {
                        score += 10_000;
                    }

                    if (score > bestScore)
                    {
                        best = element;
                        bestScore = score;
                    }
                }
                catch (Exception)
                {
                }
            }

            return best;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static string? ReadValue(AutomationElement element)
    {
        try
        {
            var pattern = element.Patterns.Value.PatternOrDefault;
            return pattern?.Value.ValueOrDefault;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static bool LooksLikePlaceholder(string? value) =>
        !string.IsNullOrWhiteSpace(value) && PlaceholderRegex().IsMatch(value);

    private static string ReadProperty(Func<string?> read)
    {
        try
        {
            return read() ?? "";
        }
        catch (Exception)
        {
            return "";
        }
    }

    [GeneratedRegex(@"输入消息|今天.*(?:做些什么|帮你)|有什么可以帮你|Type a message|What can I help|Ask anything|Ask a question|Quick Q&A|快速问答", RegexOptions.IgnoreCase)]
    private static partial Regex InputHintRegex();

    [GeneratedRegex(@"^[\s\uFEFF\u200B]*(?:输入消息|今天.*(?:做些什么|帮你)|有什么可以帮你|Type a message|What can I help|Ask anything|Ask a question|Quick Q&A|快速问答)", RegexOptions.IgnoreCase)]
    private static partial Regex PlaceholderRegex();
}

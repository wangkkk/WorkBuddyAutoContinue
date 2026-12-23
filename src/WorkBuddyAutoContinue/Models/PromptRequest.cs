namespace WorkBuddyAutoContinue.Models;

public sealed record PromptRequest(string TitleKey, string MessageKey, object[] Args);

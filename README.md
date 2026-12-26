# WorkBuddy AutoContinue

[简体中文](README.zh-CN.md) | English

An automatic limit-reset and task-continuation tool for WorkBuddy (China) and WorkBuddy AI (International).

When WorkBuddy reaches its usage limit, you normally have to wait for the quota to reset and manually send another message to resume your task. If you're running a long task, that means keeping track of the reset time and coming back to your computer just to continue.

WorkBuddy AutoContinue takes care of that for you. It monitors WorkBuddy windows, detects usage-limit messages, and extracts the reset time. Once the quota is available again, it automatically pastes your predefined continuation prompt into the input box and sends it.

If your computer is asleep, the tool can also use Windows wake timers to wake it up and resume the task at the scheduled time.

The UI is built with Avalonia using the MVVM pattern, with support for both Chinese and English.

## Features

- **Dual-version monitoring:** Monitor both WorkBuddy (China) (`WorkBuddy-app.exe`) and WorkBuddy AI (International) (`WorkBuddyAI-app.exe`) simultaneously, or choose either version individually.
- **Automatic reset-time detection:** Extract the reset time from usage-limit messages and send the continuation prompt after the reset time plus a configurable delay.
- **Multi-round continuation prompts:** Configure multiple prompts in advance. The first limit event uses prompt 1, the second uses prompt 2, and so on. Once the list is exhausted, the last prompt is reused. You can also enable **Always use the first preset** to use the first prompt for every automatic or manual continuation.
- **Scheduled manual continuation:** Choose a date and time on the Monitoring page to schedule a continuation. At the scheduled time, the tool sends the next preset prompt to every currently detected target window. Manual scheduling works alongside automatic monitoring.
- **Ignore automatic triggers after manual continuation:** Configure a time window during which automatic reset notifications are ignored after a manual trigger. This prevents an older notification from triggering another continuation. Disabled by default (`0` hours).
- **Wake from sleep:** Schedule a Windows wake timer so your computer can wake up and send the continuation prompt automatically. The tool can enable the required power-plan setting with one click, or guide you to Windows power settings if that fails.
- **Duplicate prevention:** Each reset time is processed only once, including across application restarts. Per-version cooldowns are also enforced, and expired notifications are never sent late.
- **Resume after restart:** Pending automatic and manual schedules are saved to `state.json`. When you reopen the application, future schedules are restored and monitoring continues.
- **In-app notifications:** The application displays a dialog when a schedule has expired or when the required continuation prompt is empty or missing.
- **Logging:** Logs are written to daily files and can also be viewed in real time within the application.

## Requirements

- Windows 10 / 11 (x64).
- `dist\WorkBuddyAutoContinue.exe` is a self-contained, single-file executable. No separate .NET runtime installation is required.
- The WorkBuddy window must remain open and must not be closed. It may be covered by other windows; once a plan is detected, a minimized window is restored automatically at trigger time and the message is sent. While minimized, however, new limit notices cannot be read, so keep the window open (covered is fine) if you want continued detection.

## Getting Started

1. Run `dist\WorkBuddyAutoContinue.exe`. Monitoring starts automatically by default. You can disable this under **Settings → General**.
2. Open the **Monitoring** page. Make sure your target WorkBuddy window is detected and its status is not **Unable to read text**.
3. Go to **Continuation Prompts** and enter the messages you want to send for the first, second, third, and subsequent limit events. Empty prompts are skipped.
4. Adjust the settings as needed:
   - **Target versions:** Choose which WorkBuddy versions to monitor.
   - **Delay after reset:** How long to wait after the quota resets before sending. Default: 5 seconds.
   - **Cooldown:** Minimum interval between sends for the same version. Default: 120 seconds.
   - **Ignore window after manual trigger:** Ignore automatic notifications whose reset times fall within the configured number of hours after a manual trigger. Default: 0 (disabled).
   - **Wake from sleep:** Enable or disable automatic computer wake-up.
5. If you plan to use wake timers, open **Settings → Wake from Sleep** and click the automatic enable option. Alternatively, follow the instructions to open Windows power settings and enable **Allow wake timers** manually.
6. To schedule a manual continuation, find the **Manual Trigger** card at the bottom of the Monitoring page. Choose a date and time, then click **Set Manual Trigger**. You can cancel it at any time using **Cancel Manual Trigger**. If monitoring is stopped, the application will start it automatically when you create the schedule.

Once configured, you can leave the application running in the background. When WorkBuddy displays a usage-limit message, the tool detects the reset time and starts a countdown. When the time comes, it sends the configured continuation prompt automatically.

## Detection and Limitations

The application uses Windows UI Automation to read accessible text from WorkBuddy windows and identify usage-limit messages in both Chinese and English.

Supported message patterns include:

- Chinese: `您的使用量将在 … 重置`
- English: `Your usage will reset at …`
- English: `Free service will resume at …`

The time parser supports both absolute and relative time expressions:

- Chinese absolute dates: `yyyy-MM-dd HH:mm[:ss]`, interpreted as Beijing time.
- English absolute dates: `dd/MM/yyyy, HH:mm[:ss]`, month-name formats, and others.
- Chinese relative times: `明天 08:00`, `30 分钟后`, and similar expressions.
- English relative times: `in 25 minutes` and similar expressions.

The tool relies on accessible UI text provided by WorkBuddy. It may fail to read the window if WorkBuddy is minimized to the system tray or if the application has just started and its UI has not finished rendering. Minimizing only prevents discovering new limit notices; already detected and saved plans are unaffected, and the window is restored automatically at trigger time.

When this happens, the log records **Unable to read window text**, and no continuation message is sent.

Input detection and message sending also rely on UI Automation:

- The input box is located through the `Edit` control, which works with both WorkBuddy versions.
- After pasting the prompt, the tool reads the input box value to verify that the text was inserted successfully.
- Before sending, it activates the WorkBuddy window and locates the input box.
- If the input box already contains a draft, the tool leaves it untouched and skips the send operation.
- After sending, it checks whether the input box has been cleared. If it has not, the tool retries once using `Ctrl+Enter`.
- In the International version, the home-page input box is located around the middle of the window rather than at the bottom. The tool clicks based on the control's actual position.

## Wake from Sleep

If you want automatic continuation while your computer is asleep, enable the wake timer feature.

The application uses a Windows waitable timer (`SetWaitableTimer` with the resume flag) to wake the computer when the next scheduled trigger is due, then proceeds with the continuation operation.

Windows power settings must also allow wake timers.

- **When plugged in:** Wake timers are usually enabled by default, so the application attempts to enable them automatically.
- **On battery power:** If wake timers are disabled, the application attempts to update the active power plan using `powercfg`. If that fails, it provides a button that takes you to Windows power settings, where you can enable **Allow wake timers** manually.

The computer must also have an active logged-in session after waking up. A locked screen is fine, but the feature cannot work if the computer is shut down or enters a state where the previous session cannot be restored.

## Duplicate Prevention

Automatic continuation involves several moving parts: periodic detection, scheduled execution, application restarts, and UI interaction. When manual triggers and automatic detection run together, duplicate sends need to be prevented.

The application uses the following safeguards:

| Rule | Description |
| --- | --- |
| One trigger per reset time | Uses `version + reset time (minute)` as the unique key and stores processed records in `state.json`. Records survive application restarts and are retained for 7 days, up to 300 entries. |
| Per-version cooldown | The same version cannot send again within the default 120-second cooldown. This can be configured from 30 to 3600 seconds. |
| No late sends | If a notification is first detected after its reset time has already passed, it is marked as processed and a dialog is displayed. No continuation message is sent. The same rule applies to expired schedules found after a restart. |
| Restore pending schedules | Pending automatic and manual schedules are saved in `state.json` and restored when the application starts again. Closing the application normally does not discard pending schedules. |
| Draft protection | If the WorkBuddy input box already contains text, the send operation is skipped and the reason is recorded in the log. |
| Ignore window after manual trigger | Automatic notifications whose reset times fall within the next N hours after a manual trigger can be ignored. Already queued automatic schedules within that window can also be removed. Set N to 0 to disable this feature. Manual triggers are explicit user actions and are not subject to the per-version cooldown. |

### Additional Notes on Manual Triggers

Manual schedules have a few specific behaviors:

- When the scheduled time arrives, the application sends the next preset prompt once to every currently detected target-version window.
- If at least one window successfully receives the prompt, the continuation is counted as successful and the prompt sequence advances. If all sends fail, the counter is not advanced.
- Manual schedules are stored in `state.json` and survive application restarts.
- If a manual schedule becomes due while monitoring is paused, it is canceled when monitoring resumes or the application restarts and discovers that the scheduled time has passed. It will not be sent late.
- After a successful manual send, the corresponding version's last-send timestamp is updated. This prevents an automatic notification that becomes due shortly afterward from triggering another send during the cooldown period.
- If a manual trigger and an automatic reset notification are due at exactly the same time, only one continuation is sent.

## Data Directory

Application data is stored in:

`%LOCALAPPDATA%\WorkBuddyAutoContinue\`

| File | Description |
| --- | --- |
| `settings.json` | UI settings and continuation prompts. Changes are saved automatically. |
| `state.json` | Successful send count, last-send timestamps for each version, processed limit notifications, and pending automatic and manual schedules. |
| `logs\yyyy-MM-dd.log` | Daily application logs. |

The log format is fixed:

```text
[14:56:58] [Monitoring] Monitoring started · Targets: WorkBuddy (China) + International
[14:56:58] [Monitoring] Window detected: WorkBuddy (China)
[14:56:59] [Monitoring] Unable to read window text: WorkBuddy (the window may be minimized)
```

Log categories include:

`Monitoring` / `Rate Limit` / `Schedule` / `Wake` / `Send` / `Settings` / `Error`

The Chinese interface displays the corresponding Chinese category names.

## Building from Source

The .NET 10 SDK is required.

Run the tests:

```powershell
dotnet test tests\WorkBuddyAutoContinue.Tests\WorkBuddyAutoContinue.Tests.csproj
```

Publish a self-contained, single-file Windows x64 executable:

```powershell
dotnet publish src\WorkBuddyAutoContinue\WorkBuddyAutoContinue.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o dist
```

## Project Structure

```text
src/WorkBuddyAutoContinue/
  Assets/            Icons and i18n resources (zh-CN.json / en-US.json, embedded)
  Models/            Settings, state, snapshots, and notification records
  Services/          Window discovery, UIA reading, input sending, rate-limit parsing,
                     wake timers, and state management (automatic + manual schedules)
  ViewModels/        ViewModels for the four pages and the main window
  Views/             Main window and Monitoring / Prompts / Settings / Logs pages
  Styles/            Theme colors, fonts, and control styles
tests/WorkBuddyAutoContinue.Tests/
  RateLimitDetectorTests    Rate-limit message and time parsing
  AutoContinueServiceTests  Triggers, deduplication, rotation, cooldown, and wake scheduling
  WakeTimerPolicyTests      Power policy output parsing
  ScreenshotSmokeTests     Headless rendering screenshots for all four pages
```

## Troubleshooting

**The window list is empty or shows "Unable to read text"**

Make sure the WorkBuddy main window has not been minimized to the system tray. Restore it and click **Rescan**. If you cannot keep it open, minimize it only after the limit notice has been detected; the window is restored automatically at trigger time. If the problem persists, try restarting WorkBuddy.

**Nothing was sent at the scheduled time**

Open the **Logs** page and check the entries around the scheduled time. The `Send` category records why an operation was skipped, including:

- The cooldown period has not expired.
- The input box already contains a draft.
- The target window is missing or has been closed.
- The continuation prompt is empty.
- The send operation could not be verified.

The application also displays a dialog when a prompt is empty or a schedule has expired.

**The date picker still shows Chinese month names in the English interface**

When you switch languages, the application also updates the system locale settings and rebuilds the current page. Month names and date ordering should follow the selected language.

**The computer does not wake up from sleep**

Check the status under **Settings → Wake from Sleep**. Windows may disable wake timers by default when running on battery power. Enable them manually or connect your computer to AC power.

**The reset time cannot be parsed**

Check the original message recorded under the `Rate Limit` log category. The application saves the detected text, which can be used to identify and add support for additional message formats.
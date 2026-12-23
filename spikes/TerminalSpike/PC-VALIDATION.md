# TS-SPIKE-001: owner PC validation

Use a current checkout of draft PR #51 on a Windows 10/11 PC if a local
compatibility run is desired. This kit runs the
same **headless** ConPTY assertions as GitHub Actions, records local versions,
and provides a disposable WPF renderer candidate for manual testing. It does
not contain an authentication test. Do not mark the spike Done from the script
or visual build alone.

## Run the existing probe

Install the .NET 10 SDK and PowerShell 7. In PowerShell 7, from the repository
root:

```powershell
git fetch origin
git switch feature/TS-SPIKE-001
git pull --ff-only origin feature/TS-SPIKE-001
git rev-parse --short HEAD
pwsh -NoProfile -File .\spikes\TerminalSpike\Run-On-My-PC.ps1
```

Close any earlier visual probe window before pulling and reopen it after the
update. Record the short Git revision with results; an already checked-out
branch does not update from `git fetch` alone.

The script writes a timestamped text file under
`spikes/TerminalSpike/local-results/`, which Git ignores. A successful run exits
zero and prints `=pass` for each assertion. The log contains generated markers,
versions and process IDs only. Review it before sharing in case the local
environment added unexpected output. Report the Git revision and the full
failure text if it fails. Do not add real tenant names, credentials or tokens.

## Desktop evidence still needed

The draft PR also contains a disposable WPF renderer candidate at
`spikes/TerminalVisualSpike/`. Run it on the PC with:

```powershell
dotnet run --project spikes/TerminalVisualSpike/TerminalVisualSpike.csproj --configuration Release
```

This launches a local PowerShell 7 shell in a WPF window with a WebView2/xterm.js
renderer. Use generated test text and local commands only. Do not enter tenant
credentials or run customer commands. A green Actions build of this project
established the WebView2 bridge, generated input, resize and cleanup on a
hosted runner. It does not establish the following user-facing behavior;
observe and record each row on the interactive PC:

Suggested local commands to type **inside the visual window**:

```powershell
$PSVersionTable.PSVersion
$PID
Get-Module PSReadLine
Write-Output 'TS_UNICODE_漢字_🙂'
Write-Output "`e[31mTS_RED`e[0m"
$answer = Read-Host 'TS_PROMPT'; Write-Output "Answer length: $($answer.Length)"
$Host.UI.RawUI.WindowSize.Width
Start-Sleep -Seconds 30
```

For `Start-Sleep`, press Ctrl+C after it starts, then type
`Write-Output 'TS_AFTER_CTRL_C'`. Run a second visual window to compare `$PID`,
close the first, and verify the second still responds. Close a window during a
long sleep and check Task Manager for a surviving child `pwsh.exe` process with
the recorded PID.

| Check | Evidence to record |
| --- | --- |
| Text and VT rendering | Prompt, syntax colors, Unicode, wide characters, cursor movement and scrollback display correctly; record screenshots with no private data |
| Keyboard and focus | Type, paste, select, tab navigation, PSReadLine editing/history, Ctrl+C and focus return after a dialog |
| Resize and display | Resize window and terminal; test normal and high DPI; record text columns and any clipping |
| Accessibility | Test keyboard-only use and screen reader output for terminal and status controls |
| Two sessions and shutdown | Hosted tests confirmed distinct shell PIDs, continued use of a second process, and child exit on WPF window close. On the PC, check window close during a long-running command and focus between two visual windows. |
| Native authentication | A separate cancellation-only Windows credential dialog focus check is available below. Actual tenant sign-in remains deferred until an approved disposable account and test plan are available; then verify MFA/Conditional Access and no credentials in logs. |

For each row, record Windows build, .NET SDK/runtime, PowerShell version,
renderer name/version/licence, pass/fail, steps, and an issue or screenshot link.
Keep personal or tenant identifiers out of the public PR. Return the redacted
results to issue #11 so the spike report and ADR-010 proposal can be updated.

For a quick Narrator check on Windows, press **Win+Ctrl+Enter**, focus the
terminal, type `Write-Output 'TS_A11Y'`, and note whether the prompt, typed
command and output are announced. Press **Win+Ctrl+Enter** again to stop
Narrator. The disposable renderer enables xterm.js `screenReaderMode`, but
this needs an observed result before it counts as accessible.

## Native dialog appearance and focus, without sign-in

The visual candidate has no tenant authentication integration. The following
standalone command opens the Windows credential dialog from its local PowerShell
process. It tests only dialog appearance, Cancel and focus return; it is not an
Entra sign-in, MFA or Conditional Access test. Use the current branch and type
this **inside the visual terminal** from the repository root:

```powershell
& .\spikes\TerminalSpike\Show-Windows-Credential-Dialog.ps1
```

Do not enter a username or password. Confirm that a separate Windows dialog
appears and that its message says to cancel. Press **Esc** or click **Cancel**.
The terminal should print `native_dialog_cancel=pass`. Then click the terminal
if necessary and type `Write-Output 'TS_FOCUS_RETURN'`; report whether you had
to click before typing and whether the output appeared. Record only pass/fail
and the focus observation. Do not share screenshots containing account names.
The helper discards and clears any unexpected output credential buffer; it
does not use it to authenticate. A dialog that does not appear or a non-Cancel
result is a failed check.

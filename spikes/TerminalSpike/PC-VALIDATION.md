# TS-SPIKE-001: owner PC validation

Use a current checkout of draft PR #51 on a Windows 10/11 PC. This kit runs the
same **headless** ConPTY assertions as GitHub Actions and records local versions.
It does not contain a WPF terminal renderer or an authentication test. Do not
mark the spike Done from this script alone.

## Run the existing probe

Install the .NET 10 SDK and PowerShell 7. In PowerShell 7, from the repository
root:

```powershell
git fetch origin
git switch feature/TS-SPIKE-001
pwsh -NoProfile -File .\spikes\TerminalSpike\Run-On-My-PC.ps1
```

The script writes a timestamped text file under
`spikes/TerminalSpike/local-results/`, which Git ignores. A successful run exits
zero and prints `=pass` for each assertion. The log contains generated markers,
versions and process IDs only. Review it before sharing in case the local
environment added unexpected output. Report the Git revision and the full
failure text if it fails. Do not add real tenant names, credentials or tokens.

## Desktop evidence still needed

The current PR has no visual terminal host, so its console probe cannot answer
the following questions. A disposable WPF host and a renderer candidate must be
prepared and reviewed before running this part on the PC:

| Check | Evidence to record |
| --- | --- |
| Text and VT rendering | Prompt, syntax colors, Unicode, wide characters, cursor movement and scrollback display correctly; record screenshots with no private data |
| Keyboard and focus | Type, paste, select, tab navigation, PSReadLine editing/history, Ctrl+C and focus return after a dialog |
| Resize and display | Resize window and terminal; test normal and high DPI; record text columns and any clipping |
| Accessibility | Test keyboard-only use and screen reader output for terminal and status controls |
| Two sessions and shutdown | Confirm distinct shell PIDs, no cross-tab input, one tab survives closing the other, and no orphaned process remains after closing the window during a long command |
| Native authentication | With an explicitly approved disposable test account only, verify native sign-in, MFA/Conditional Access, cancellation, focus return and no credentials in logs |

For each row, record Windows build, .NET SDK/runtime, PowerShell version,
renderer name/version/licence, pass/fail, steps, and an issue or screenshot link.
Keep personal or tenant identifiers out of the public PR. Return the redacted
results to issue #11 so the spike report and ADR-010 proposal can be updated.

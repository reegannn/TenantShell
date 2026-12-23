# TS-SPIKE-001 disposable WPF renderer candidate

This is an isolated visual test harness for the terminal spike, **not** a
TenantShell application feature or an accepted renderer architecture. It hosts
the existing ConPTY PowerShell process in a WPF WebView2 control using xterm.js.
It has no tenant, customer, managed-command or credential handling. Do not use
real customer sessions or secrets in it.

On the owner's Windows 10/11 PC, install the .NET 10 SDK, PowerShell 7 and the
Microsoft Edge WebView2 Runtime. From the PR #51 checkout:

```powershell
dotnet run --project spikes/TerminalVisualSpike/TerminalVisualSpike.csproj --configuration Release
```

If PowerShell 7 was installed through WindowsApps and the visual probe cannot
locate `pwsh.exe`, run this in the same PowerShell 7 window before `dotnet run`:

```powershell
$env:TS_SPIKE_PWSH_PATH = Join-Path $PSHOME 'pwsh.exe'
```

The local renderer HTML and JavaScript are bundled in `Assets/`; it does not
load a CDN. The WebView2 user-data folder is created under the local temporary
directory as `TenantShell-TerminalVisualSpike-WebView2`. Delete that folder
after testing if desired. Closing the window disposes the ConPTY process.
The disposable xterm.js instance enables `screenReaderMode` so a screen reader
can be tested; this setting alone does not prove usability.

`Run-Visual-Smoke.ps1` is an optional automated smoke test. After building the
project, it launches the window, checks a generated PowerShell marker reached
the xterm.js buffer, resizes the WPF window and checks child process cleanup.
It writes a log under the ignored `local-results/` directory. The smoke test
can also be dispatched in the `Terminal spike probe` Actions workflow. Hosted
[run 51288700343](https://github.com/reegannn/TenantShell/actions/runs/51288700343)
passed the bridge, resize and cleanup assertions. A pass does not prove visual
fidelity, human keyboard or screen reader usability.
The [window-close lifecycle run](https://github.com/reegannn/TenantShell/actions/runs/51289215274)
also confirmed that the PowerShell child PID exited when the WPF window closed.

Follow [`../TerminalSpike/PC-VALIDATION.md`](../TerminalSpike/PC-VALIDATION.md)
and report pass/fail and sanitized screenshots. A green Windows Actions build
only proves compilation; the visual behavior must be assessed on the owner's
interactive desktop. Native authentication still requires a separately
approved disposable test account and an explicit test plan.
The [cancellation-only Windows credential dialog probe](../TerminalSpike/PC-VALIDATION.md#native-dialog-appearance-and-focus-without-sign-in)
can check whether a native dialog appears over this visual candidate and focus
returns after Cancel. It does not test TenantShell sign-in or any tenant flow.

## Candidate dependencies

| Component | Version | Licence and role |
| --- | --- | --- |
| Windows ConPTY | Windows OS API | Pseudoconsole and process I/O; no extra package |
| `@xterm/xterm` | 6.0.0 | MIT; bundled renderer JS and CSS |
| `@xterm/addon-fit` | 0.11.0 | MIT; bundled resize support |
| `Microsoft.Web.WebView2` SDK | 1.0.4402.50 | BSD 3-Clause package licence; WPF host bridge |
| Microsoft Edge WebView2 Runtime | Installed on test PC | Separate Microsoft runtime terms and support lifecycle must be reviewed before adopting this design |

The xterm licence notices are bundled beside their assets. Versions were
read from npm and NuGet package metadata on 2026-12-23. This table records a
test candidate, not an approval for production use.

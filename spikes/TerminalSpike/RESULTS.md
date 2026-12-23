# TS-SPIKE-001: terminal probe evidence

Status: **blocked pending owner PC validation**. This disposable probe does not validate the proposed
terminal architecture or satisfy issue #11's acceptance criteria.

## Environment and evidence

- GitHub hosted `windows-2025-vs2026` runner, Windows Server 2025, OS build
  10.0.26100, .NET SDK 10.0.405, and PowerShell 7.6.11 installed at
  `C:\Program Files\PowerShell\7\pwsh.exe`.
- [First successful process creation, but missing terminal output](https://github.com/reegannn/TenantShell/actions/runs/51211280210): `cmd.exe` printed `TS_BOOT` in the Actions job log while the ConPTY output pipe captured only startup/title control sequences. The child exited with code 0.
- [Detached child experiment](https://github.com/reegannn/TenantShell/actions/runs/51211580634): `cmd.exe` exited with code 1; the ConPTY output pipe captured zero bytes. This does not prove a ConPTY limitation, since the launch conditions changed.
- [Parent console experiment](https://github.com/reegannn/TenantShell/actions/runs/51212189801): the probe had no parent console (`GetConsoleWindow` was null) both before and after the attempted detach. `TS_BOOT` still appeared in the Actions log, the ConPTY pipe captured only startup/title control sequences, and the child exited with code 0.
- [Standard handle isolation experiment](https://github.com/reegannn/TenantShell/actions/runs/51212448795): clearing the runner's standard handles only for `CreateProcessW` kept `cmd.exe` alive and delivered `TS_BOOT` through the ConPTY output pipe (187 bytes captured). The first assertion still failed because the output used VT cursor movement rather than a literal CRLF after the marker. This provides initial evidence that the handle inheritance, not the ConPTY API itself, caused the missing output.
- [Partial PowerShell behavior run](https://github.com/reegannn/TenantShell/actions/runs/51212689799): control shell, interactive input/output, distinct PowerShell process IDs, PSReadLine loading and Unicode output passed. The next assertion rejected a valid ANSI reset sequence (`ESC[m` rather than `ESC[0m`); prompt, resize, Ctrl+C and cleanup were not reached in this run.
- [ANSI formatting follow-up](https://github.com/reegannn/TenantShell/actions/runs/51212933980): the same checks passed. The captured stream included `ESC[31m`, a line movement, `TS_RED`, and `ESC[m`; the assertion was still too strict about adjacency. It has been relaxed to permit a short VT layout sequence between the color code and output text.
- [Prompt and resize run](https://github.com/reegannn/TenantShell/actions/runs/51213133876): ANSI/VT output, a `Read-Host` prompt and answer, and a 120-column resize passed in addition to the earlier checks. Ctrl+C returned PowerShell to a prompt, but the follow-up command was sent before the prompt was confirmed and the assertion timed out. The revised probe waits for a fresh prompt after ETX before testing a follow-up command.
- [Completed headless probe](https://github.com/reegannn/TenantShell/actions/runs/51213416980): all probe assertions passed on commit `ef759441c75793ad9a32877afeb84374bdaeec38`: control shell I/O, interactive PowerShell I/O, distinct PIDs (5244 and 3532 in this run), PSReadLine loading, Unicode, ANSI/VT color output, `Read-Host` prompt and answer, resize to 120 columns, Ctrl+C recovery in 582 ms, graceful exit of both shells and continued use of the second shell after the first exited. This is headless process evidence, not visual or native authentication validation.
- [Owner PC script verification](https://github.com/reegannn/TenantShell/actions/runs/51284164295): the Windows Actions job ran `Run-On-My-PC.ps1`, recorded the runner's OS, architecture, PowerShell and .NET versions, and passed every ConPTY assertion with probe exit code 0. This verifies the handoff script on a hosted Windows runner; it is not a run on the owner's PC.
- [Intermittent ANSI assertion](https://github.com/reegannn/TenantShell/actions/runs/51284409194): a later hosted run passed through Unicode but the `Write-Output` color assertion failed because the captured output contained `TS_RED` without adjacent ANSI color escapes. The probe now writes VT bytes directly with `[Console]::Write` to distinguish transport from PowerShell's output rendering policy; that revision needs a passing rerun.
- [Visual candidate build and stable VT rerun](https://github.com/reegannn/TenantShell/actions/runs/51285672357): the Windows job passed every ConPTY assertion with exit code 0 after direct VT output, then built the disposable WebView2/xterm.js WPF candidate with zero errors. The visual window was not launched on the headless runner.
- [Bundled asset check](https://github.com/reegannn/TenantShell/actions/runs/51285917614): the subsequent Windows job passed the headless probe, built the WPF candidate and confirmed its HTML, xterm.js, CSS and fit addon files were present in the build output. Interactive behavior remains untested.
- [Hosted WPF bridge smoke test](https://github.com/reegannn/TenantShell/actions/runs/51288700343): an opt-in workflow run launched the WPF/WebView2 window on the hosted Windows runner, passed a generated PowerShell marker through the WebView2 input bridge into ConPTY and back to the xterm.js buffer, observed terminal columns change from 123 to 129 after a WPF window resize, and confirmed the shell PID exited during cleanup. The visual smoke log reported exit code 0. This verifies the UI bridge and resize behavior in that runner session, not visual fidelity, human keyboard use, accessibility or native authentication.
- [WPF window-close lifecycle smoke test](https://github.com/reegannn/TenantShell/actions/runs/51289215274): the opt-in hosted run repeated the generated input/output and resize checks, then closed the actual WPF window and confirmed the recorded PowerShell PID had exited (`window_close_cleanup=pass`, smoke exit code 0). This is automated runner evidence; no human visual or accessibility assessment was performed.
- Owner-provided local PC screenshot (2026-12-23, 09:19 UTC): Windows NT 10.0.26300.0 x64, PowerShell 7.7.1, .NET SDK 10.0.405, Git revision `caadcc61cc0e34e27a5679c750dfacf836f84cc0`. After setting `TS_SPIKE_PWSH_PATH` to the current WindowsApps PowerShell executable, every headless ConPTY assertion passed, including Ctrl+C in 575 ms, with exit code 0. The first local attempt found no shell because the probe only checked the standard Program Files path; shell discovery was revised to use PATH and the local script's current `$PSHOME`. The revised branch passed [Windows CI](https://github.com/reegannn/TenantShell/actions/runs/51296828188). This screenshot establishes one local configuration, not a supported-version matrix.
- [Intermittent hosted ANSI check after owner PC run](https://github.com/reegannn/TenantShell/actions/runs/51296469953): the hosted runner captured the `TS_RED` text but did not consistently emit adjacent red/reset SGR codes. The probe now checks that ConPTY emits a VT control sequence and that the generated command output reaches the pipe, without equating this with proven visual color fidelity. The owner PC's earlier run did pass the stricter SGR assertion; renderer color fidelity still needs visual review.
- Owner-provided visual screenshot (2026-12-23): the disposable WPF/WebView2 window launched on the owner's PC and displayed a readable local PowerShell prompt and visible cursor. No command input, Unicode/color output, resize, screen reader or native authentication result is shown in this screenshot; those checks remain open.
- Owner-provided second and third visual screenshots (2026-12-23): a typed `Write-Output` command reached PowerShell, Unicode CJK/emoji text appeared in the command and output, and a new prompt appeared in the narrower WPF window without visible clipping. The first color attempt printed escape-like text literally. A follow-up command constructed ESC with `[char]27` and visibly rendered `TS_RED` in red, confirming basic ANSI color rendering on this PC. This is visual evidence for one color sequence and one display configuration; screen-reader behavior, DPI variants and native authentication remain untested.
- Owner-provided fourth visual screenshot (2026-12-23): `Read-Host 'TS_PROMPT'` accepted `sample` and returned to a PowerShell prompt with a visible cursor. This confirms keyboard focus recovery after a shell prompt in this local configuration. It does not test focus after a separate native sign-in dialog.
- [Accessibility-mode regression smoke](https://github.com/reegannn/TenantShell/actions/runs/51298798381): the disposable xterm.js candidate enabled `screenReaderMode`; the hosted Windows WPF bridge, resize and window-close cleanup smoke still passed. No Narrator or other screen-reader output was assessed by this run. The PC validation checklist now gives a short Narrator observation procedure.
- Owner reported Narrator did not read the prompt or output while their checkout was at `caadcc6`, before `screenReaderMode` was added. This is a failed observation for that older candidate, not a test of the updated revision. [Hosted accessibility DOM smoke](https://github.com/reegannn/TenantShell/actions/runs/51300774150) on the updated candidate found 35 accessibility rows, an assertive live region and terminal focus; the generated marker was absent when sampled immediately. A [delayed follow-up smoke](https://github.com/reegannn/TenantShell/actions/runs/51462846720) found the generated marker in the assertive live region, with terminal focus and 35 rows, and all WPF bridge/resize/cleanup checks passed. DOM presence and live-region text alone are not screen-reader usability; the owner Narrator retest is recorded below.
- Owner-reported Narrator retest on updated revision `2ff759a` (2026-12-23): Narrator announced the typed `TS_A11Y` command, its output, then the returned PowerShell prompt. This passes a basic screen-reader announcement path on that PC. The spoken local path is omitted from public evidence. It does not establish full keyboard navigation, scrollback reading, other screen readers or DPI variants.
- Owner-reported follow-up on the updated visual probe: Narrator read each line of generated output, and Page Up and Page Down worked. This establishes basic output announcement and scroll navigation on this PC; reading a selected older line and broader screen-reader behavior were not separately confirmed.
- Owner-provided screenshot of the cancellation-only native Windows credential dialog probe: after the owner dismissed the dialog, the terminal printed `native_dialog_cancel=pass` and returned to a PowerShell prompt. The owner reported the box appeared and subsequently confirmed they could type a generated `TS_FOCUS_RETURN` command without clicking the terminal first and saw its output. This verifies generic Windows dialog appearance, Cancel and automatic focus return through the local PowerShell process on this PC. The follow-up output itself was not shown in the screenshot. No tenant sign-in, MFA or Conditional Access occurred; the owner does not wish to authenticate with a real account at this stage.

The GitHub Actions runner is a headless Windows environment. These runs can
exercise process and pipe behavior, but cannot establish interactive WPF
rendering, focus, keyboard behavior, accessibility, or native authentication.

## Validation matrix

| Behavior | Current result | Required next evidence |
| --- | --- | --- |
| CreatePseudoConsole and CreateProcessW | Both APIs returned success; the isolated-handle launch captured the `cmd.exe` boot marker in the ConPTY pipe | Confirm input and PowerShell behavior end to end |
| Interactive PowerShell input/output, PSReadLine, Unicode | Passed on hosted runner, with PowerShell 7.6.11 | Confirm human keyboard, visual display and accessibility on Windows desktop |
| VT/ANSI, prompt, resize | ConPTY VT framing, output, prompt and resize passed; red/reset SGR adjacency varies by run. Owner PC passed the earlier strict SGR assertion. | Validate renderer color fidelity, focus and visual resize on Windows desktop |
| Ctrl+C | Passed: a fresh prompt and follow-up output appeared after ETX; 582 ms elapsed | Confirm keyboard interrupt in visual host |
| Independent processes and cleanup | Distinct PIDs, graceful exits and continued use of second shell passed; hosted WPF window close removed its shell PID | Check behavior when closing during a long-running command on a personal desktop |
| WPF host and renderer | Hosted WPF bridge/resize/window-close smoke passed; owner PC evidence shows readable prompt, human typed input, Unicode CJK/emoji, basic ANSI red text, a narrower window without visible clipping, focus recovery after `Read-Host` and Cancel of a generic Windows dialog, Narrator announcing command/output/prompt and generated output lines, and Page Up/Down working | Assess DPI variants and extended screen-reader behavior |
| Native authentication | No tenant authentication integration or sign-in test. The generic Windows credential dialog appeared, Cancel returned to a prompt, and the owner could type without clicking on this PC. | Separately plan actual Entra auth, MFA and Conditional Access validation with an approved disposable account |

## Version and licensing decisions

The headless probe uses the Windows ConPTY OS API, .NET 10 and PowerShell 7.
The disposable visual candidate uses xterm.js 6.0.0 and its fit addon 0.11.0
(MIT) plus the Microsoft.Web.WebView2 SDK 1.0.4402.50 (BSD 3-Clause package
licence). The WebView2 Runtime has separate Microsoft terms and lifecycle.
These are test candidates, not an accepted product renderer. See the visual
prototype README for details. Record the owner's Windows, PowerShell, renderer
runtime and screen-reader versions before choosing an application design.
ADR-010 remains a candidate; ADR-013's separate processes and ADR-018's
security rules remain requirements to validate.

## Decision gate

Do not implement the application terminal until issue #11's behavior matrix has
passing evidence on a suitable interactive Windows environment. A hosted Actions
run alone cannot close this gate. The owner will run desktop checks on their own
PC. `PC-VALIDATION.md` and `Run-On-My-PC.ps1` prepare an optional local
compatibility rerun. The disposable WPF renderer candidate passed a hosted
runner bridge smoke test but has not had a human visual or keyboard assessment.
Native authentication requires a separately approved disposable account and
test plan.

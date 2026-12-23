# TS-SPIKE-001 — ConPTY process probe

This disposable console program tests whether a genuine interactive `pwsh` process can be hosted through the Windows ConPTY API. It is **not** the application terminal implementation or a renderer. The probe uses only Windows API P/Invoke and .NET; it adds no third-party terminal dependency.

The Windows Actions job reports OS, .NET and PowerShell versions and tests two independent PowerShell processes, interactive I/O, PSReadLine load, Unicode and ANSI/VT output, a native `Read-Host` prompt, resize, Ctrl+C and process cleanup. A failed check exits nonzero. Output contains only generated probe markers and process IDs; no tenant connection or credentials are used.

Run on Windows with the .NET 10 SDK and PowerShell 7 installed at its standard path. Set `TS_SPIKE_PWSH_PATH` for a different installation:

```powershell
dotnet run --project spikes/TerminalSpike/TerminalSpike.csproj --configuration Release
```

Passing this headless probe does not prove WPF hosting, keyboard focus, ANSI rendering fidelity, native authentication windows or accessible terminal behavior. Those need an interactive Windows desktop. Do not treat a console textbox as a terminal substitute. Record measured results and dependency licenses before selecting a renderer or implementation architecture.

For the product owner's own Windows PC, use [PC-VALIDATION.md](PC-VALIDATION.md)
and `Run-On-My-PC.ps1`. The script records local versions and probe output in an
ignored `local-results/` directory. The checklist separates the checks this
headless probe can run from the visual host and authentication checks that still
need a disposable WPF renderer prototype.
When launched from PowerShell 7, the script uses that installation's `$PSHOME`
to locate `pwsh.exe`, including WindowsApps installs. The probe also searches
`PATH` when the standard Program Files location is absent.

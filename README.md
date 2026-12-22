# TenantShell

TenantShell is an open-source Windows desktop PowerShell manager for MSP support engineers. It is intended to provide a local-first workspace for independent customer and local PowerShell sessions while retaining native interactive authentication.

The repository is at **TS-DEV-001 foundation stage**. It contains a minimal WPF application scaffold and a UI-independent core project, but no usable terminal, customer connections, authentication, or command execution features yet. Do not use it for tenant administration.

## Build

The proposed foundation targets .NET 10 LTS and Windows. The exact supported Windows, PowerShell, and module version matrix remains subject to the M1 technical spikes.

On a Windows development machine with the .NET 10 SDK and Windows desktop targeting pack:

```powershell
dotnet restore TenantShell.slnx
dotnet build TenantShell.slnx --no-restore
dotnet test TenantShell.slnx --no-build
```

The current solution has no .NET test projects; `dotnet test` establishes the CI command but does not validate application behavior. The project coordination bridge has Python unit tests: `python -m unittest discover -s tests -v`.

See [ROADMAP.md](ROADMAP.md) for the public milestone summary and [COORDINATION.md](COORDINATION.md) for feature ownership. Contributions follow [CONTRIBUTING.md](CONTRIBUTING.md); report vulnerabilities through [SECURITY.md](SECURITY.md).

TenantShell is licensed under the [MIT License](LICENSE).

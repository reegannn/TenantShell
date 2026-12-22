# Contributing to TenantShell

Check an existing issue and the roadmap before starting work; do not create a duplicate issue. Use a feature branch and include its permanent feature ID in commits and pull request titles. Follow [COORDINATION.md](COORDINATION.md) to request and verify ownership on Project #7. An issue label alone is not proof of a claim. Avoid overlapping edits and do not commit directly to `main`.

Keep changes scoped to the issue. Describe the design, security effects, test environment, and results in the PR. Include applicable failure-path tests. Windows runtime behavior must be tested on Windows; a Linux static check cannot establish WPF or terminal behavior. Do not use production tenants or customer information in tests or public artifacts.

Architecture and product scope changes require an approved ADR. Do not add Microsoft Graph, automatic module installation, stored admin passwords or tokens, or a command textbox substitute for an interactive terminal. Follow the [Code of Conduct](CODE_OF_CONDUCT.md) and report vulnerabilities through [SECURITY.md](SECURITY.md).

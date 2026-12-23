# TenantShell agent instructions

Read the current issue, dependency chain, repository state and relevant approved ADRs before changing files. Project #7 is authoritative for Workflow and Work owner. Follow [COORDINATION.md](COORDINATION.md): only a successful, request-linked acknowledgement and independent board inspection confirm a claim. One active owner per feature; avoid overlapping edits.

Use a feature branch and permanent feature ID in commits and PR titles. Do not commit to `main`, merge, mark an issue Done or publish a release without the approved review process. Keep the board and internal knowledge base updated with evidence, blockers and decisions. Preserve historical decisions; propose a new ADR for architecture or scope changes and obtain owner approval before implementing them.

TenantShell is a C#/.NET LTS WPF PowerShell manager. Preserve genuine interactive PowerShell and independent processes per tab. Native authentication, MFA and Conditional Access remain intact. Never store admin passwords or tokens, execute managed commands against unverified tenant context, transfer variables automatically between customers, install or update modules automatically, or add Microsoft Graph to the initial scope. Process isolation is not an OS security sandbox. Do not expose private knowledge-base links or customer data in this public repository.

Test applicable success and failure paths. Record exact environment and dependency versions. Windows WPF, terminal, and authentication behavior must be validated on Windows; never report unrun tests as passed. Report feature ID, issue/PR links, files changed, results, limitations, blockers and next task in handoffs.

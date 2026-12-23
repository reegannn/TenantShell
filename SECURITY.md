# Security policy

TenantShell is pre-release software and has no supported production version yet. Do not use the current foundation build for customer administration.

Report suspected vulnerabilities privately through GitHub's **Report a vulnerability** feature for this repository, if available. If that route is unavailable, open a minimal public issue asking for a private reporting channel without including exploit details, credentials, tenant identifiers, or customer data.

Never include tokens, passwords, customer records, full terminal output or real tenant details in public issues, pull requests, logs or test fixtures. The application design requires native MFA and Conditional Access, per-tab process isolation, tenant and account verification before managed execution, and no application-managed credentials. Process isolation is not an operating-system security sandbox.

Security fixes require review and applicable regression tests. No release support or response-time commitment is made at this stage.

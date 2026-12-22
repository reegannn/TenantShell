# Project coordination (ADR-021)

This repository uses GitHub Project #7 as the authority for feature ownership and Workflow. Issue labels beginning `workflow:` or `work-owner:` are a read-only mirror of values verified from that board. The issue assignee and GitHub's default Status field are not substitutes for the custom Work owner and Workflow fields.

The workflow in `.github/workflows/project-coordination.yml` is an infrastructure bootstrap. It must be reviewed and merged by the repository owner before it can process requests. It does not claim TS-DEV-001 or authorize M1 application work by itself.

## Setup and trust

1. The owner creates a short-lived classic personal access token with the `project` scope and stores it as the repository Actions secret `TENANTSHELL_PROJECT_TOKEN`. Do not put the token in issues, comments, PRs, logs, or this repository. The token can access other projects permitted to its account; the code restricts its requests to reegannn's Project #7. Rotate and revoke it when no longer needed.
2. The built-in `GITHUB_TOKEN` is used only for TenantShell issue comments, collaborator checks and label mirroring. The project token is used only for GitHub GraphQL Project #7 operations.
3. The repository owner `reegannn` may request any valid Work owner value. Other actors need both repository `write`, `maintain`, or `admin` permission **and** an entry in the repository Actions variable `TENANTSHELL_COORDINATORS` mapping their GitHub login to one exact Work owner option, for example `trusted-bot:Codex,other-bot:Claude`. Without this variable, only the repository owner is trusted. Verify the bot's account and access before adding it. The workflow discovers the board's actual option names and rejects unknown values.
4. Protect the default branch and require owner review of changes to this workflow, its Python script, test workflow and this protocol. GitHub Actions runs the default branch version for issue comments. Never run untrusted PR code with this secret.

## Requests

Post one command as the **entire** body of a comment on an existing TenantShell feature issue:

| Command | Effect |
| --- | --- |
| `/ts-project inspect` | Read the board item and mirror its verified Workflow and Work owner labels. |
| `/ts-project claim Codex` | Claim an unowned item as `Codex` and set Workflow to `In progress`. Replace `Codex` with an actual Work owner option discovered from the board. |
| `/ts-project transition In review` | Move the current owner's item through an allowed Workflow transition. |

Claims are allowed from `Backlog`, `Ready`, or `Blocked`. An existing different Work owner blocks the claim. Repeating an already satisfied claim or transition is safe. Allowed transitions are Backlog → Ready/Blocked; Ready → In progress/Blocked; In progress → In review/Blocked; In review → In progress/Blocked; Blocked → Ready/In progress. The bridge never moves an item to `Done`; acceptance and review remain with the owner. A coordinator mapped to one Work owner can only claim that owner or transition items owned by it. The repository owner can act across owners, but cannot replace a different existing claim through a comment. Resolve release or ownership transfers on the board under owner review.

The workflow serializes requests across Project #7, then reads the item's real field values before editing. It verifies the board again after edits and after mirroring labels. Each request gets a processing comment and a later success or failure acknowledgement linked to its source comment. **Only a success acknowledgement with the intended values permits work on a feature.** A processing comment, missing acknowledgement or failure means stop and inspect the board. If a run dies after posting its processing marker, the request is deliberately not replayed; a trusted actor must inspect current state and submit a fresh request.

The five-minute scheduled sweep processes comments missed when GitHub replaces a pending concurrent workflow run. Requests are read from the repository issue-comment API, not executed as code. Workflow `issue_comment` triggers provide a prompt first pass; the scheduled sweep provides recovery. Manual board edits can race with a running workflow because GitHub Projects offers no conditional field update. A mismatched final read fails the acknowledgement, but a narrow race before a write cannot be eliminated. Avoid manual coordination-field edits while a request is processing; inspect and reconcile any uncertain outcome before another claim.

## Validation before TS-DEV-001

After owner review and merge, check that the secret is configured without exposing its value. Use `/ts-project inspect` on issue #2 and verify the success acknowledgement, actual board values and mirrored labels. Submit `/ts-project claim Codex` only after checking dependencies and competing work. Confirm a success acknowledgement showing `Workflow = In progress; Work owner = Codex` and independently inspect Project #7. A read failure, missing secret, mismatched field option, label failure or uncertain acknowledgement keeps M1 implementation blocked. Record the workflow run, observed field options, label state and any limitation in the internal project knowledge base.

The Python tests run in the pull request workflow and cover conflicting claims, authorization, idempotency and credential failures. They use fakes; they do not prove live Project #7 permissions, event delivery or GitHub API behavior. The owner must review the production workflow's permissions and test the actual board after merge.

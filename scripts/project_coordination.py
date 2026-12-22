"""ADR-021: serialized GitHub issue-comment to Project #7 bridge.

Only code on the default branch runs for issue_comment and schedule events.
Comment bodies are parsed as data and never interpolated into shell commands.
"""

from __future__ import annotations

import json
import os
import re
import sys
import urllib.error
import urllib.parse
import urllib.request
from dataclasses import dataclass
from typing import Any


REPO = "reegannn/TenantShell"
OWNER = "reegannn"
PROJECT_NUMBER = 7
API = "https://api.github.com"
COMMAND = re.compile(r"\A/ts-project (inspect|claim|transition)(?: ([A-Za-z][A-Za-z -]{0,39}))?\Z")
FEATURE = re.compile(r"\A\[(TS-[A-Z]+-[0-9]{3})\]")
MARKER = re.compile(r"<!-- tenantshell-project-request:(\d+):(processing|success|failed) -->")
SLUG = re.compile(r"[^a-z0-9]+")
TRANSITIONS = {
    "Backlog": {"Ready", "Blocked"},
    "Ready": {"In progress", "Blocked"},
    "In progress": {"In review", "Blocked"},
    "In review": {"In progress", "Blocked"},
    "Blocked": {"Ready", "In progress"},
    "Done": set(),
}


class CoordinationError(Exception):
    pass


class APIError(CoordinationError):
    def __init__(self, status: int):
        super().__init__(f"GitHub API returned HTTP {status}")
        self.status = status


@dataclass(frozen=True)
class Request:
    comment_id: int
    issue_number: int
    actor: str
    action: str
    value: str | None


def parse_request(comment: dict[str, Any]) -> Request | None:
    body = comment.get("body") or ""
    if not body.startswith("/ts-project"):
        return None
    match = COMMAND.fullmatch(body.strip())
    if not match or len(body) > 100:
        raise CoordinationError("Invalid coordination command")
    action, value = match.groups()
    if (action == "inspect") != (value is None):
        raise CoordinationError("Invalid command arguments")
    issue_url = comment.get("issue_url", "")
    prefix = f"{API}/repos/{REPO}/issues/"
    if not issue_url.startswith(prefix) or not issue_url[len(prefix):].isdigit():
        raise CoordinationError("Request is outside the approved repository")
    return Request(int(comment["id"]), int(issue_url[len(prefix):]), comment["user"]["login"], action, value)


def slug(value: str) -> str:
    return SLUG.sub("-", value.casefold()).strip("-")


def allowed_actor(actor: str, owner: str | None, coordinators: dict[str, str], permission: str) -> bool:
    return actor == OWNER or (permission in {"admin", "maintain", "write"} and coordinators.get(actor) == owner)


def parse_coordinators(raw: str) -> dict[str, str]:
    result: dict[str, str] = {}
    for entry in filter(None, (s.strip() for s in raw.split(","))):
        login, sep, owner = entry.partition(":")
        if not sep or not re.fullmatch(r"[A-Za-z0-9-]{1,39}", login) or not re.fullmatch(r"[A-Za-z][A-Za-z -]{0,39}", owner):
            raise CoordinationError("Invalid TENANTSHELL_COORDINATORS variable")
        result[login] = owner
    return result


def plan(current_workflow: str | None, current_owner: str | None, request: Request,
         options: dict[str, dict[str, str]], coordinators: dict[str, str], permission: str) -> tuple[str | None, str | None]:
    if current_workflow not in TRANSITIONS:
        raise CoordinationError("Unknown board Workflow value")
    if request.action == "inspect":
        if not allowed_actor(request.actor, coordinators.get(request.actor), coordinators, permission):
            raise CoordinationError("Actor is not an authorized coordinator")
        return current_workflow, current_owner
    if request.action == "claim":
        assert request.value is not None
        owner = next((v for v in options["Work owner"] if v.casefold() == request.value.casefold()), None)
        if owner is None:
            raise CoordinationError("Unknown Work owner option")
        if not allowed_actor(request.actor, owner, coordinators, permission):
            raise CoordinationError("Actor cannot claim this Work owner")
        if current_owner not in {None, owner}:
            raise CoordinationError("Conflicting claim: another Work owner is assigned")
        if current_workflow == "In progress" and current_owner == owner:
            return current_workflow, current_owner  # Idempotent retry.
        if current_workflow not in {"Backlog", "Ready", "Blocked"}:
            raise CoordinationError("Issue cannot be claimed from its current Workflow state")
        return "In progress", owner
    assert request.action == "transition" and request.value is not None
    target = next((v for v in options["Workflow"] if v.casefold() == request.value.casefold()), None)
    if target is None or target == "Done":
        raise CoordinationError("Unknown or prohibited Workflow transition")
    if current_owner is None or not allowed_actor(request.actor, current_owner, coordinators, permission):
        raise CoordinationError("Actor does not own this issue")
    if target != current_workflow and target not in TRANSITIONS[current_workflow]:
        raise CoordinationError("Workflow transition is not permitted")
    return target, current_owner


class GitHub:
    def __init__(self, issue_token: str, project_token: str):
        self.issue_token = issue_token
        self.project_token = project_token

    def call(self, method: str, path: str, *, data: Any = None, project: bool = False) -> Any:
        token = self.project_token if project else self.issue_token
        if not token:
            raise CoordinationError("Required GitHub credential is unavailable")
        payload = None if data is None else json.dumps(data).encode("utf-8")
        req = urllib.request.Request(API + path, data=payload, method=method,
            headers={"Authorization": f"Bearer {token}", "Accept": "application/vnd.github+json",
                     "Content-Type": "application/json", "X-GitHub-Api-Version": "2022-11-28"})
        try:
            with urllib.request.urlopen(req, timeout=25) as response:
                body = response.read()
                return json.loads(body) if body else None
        except urllib.error.HTTPError as error:
            raise APIError(error.code) from None
        except urllib.error.URLError:
            raise CoordinationError("GitHub API connection failed") from None

    def graphql(self, query: str, variables: dict[str, Any]) -> Any:
        result = self.call("POST", "/graphql", data={"query": query, "variables": variables}, project=True)
        if result.get("errors"):
            raise CoordinationError("GitHub Projects query failed")
        return result["data"]

    def comments(self) -> list[dict[str, Any]]:
        output: list[dict[str, Any]] = []
        page = 1
        while True:
            batch = self.call("GET", f"/repos/{REPO}/issues/comments?per_page=100&page={page}&sort=created&direction=asc")
            output.extend(batch)
            if len(batch) < 100:
                return output
            page += 1

    def issue(self, number: int) -> dict[str, Any]:
        return self.call("GET", f"/repos/{REPO}/issues/{number}")

    def permission(self, actor: str) -> str:
        if actor == OWNER:
            return "admin"
        safe = urllib.parse.quote(actor, safe="")
        try:
            return self.call("GET", f"/repos/{REPO}/collaborators/{safe}/permission")["permission"]
        except APIError as error:
            if error.status == 404:
                return "none"
            raise

    def post(self, issue_number: int, body: str) -> None:
        self.call("POST", f"/repos/{REPO}/issues/{issue_number}/comments", data={"body": body})

    def project(self) -> tuple[str, dict[str, tuple[str, dict[str, str]]]]:
        data = self.graphql("""query($login:String!,$number:Int!){user(login:$login){projectV2(number:$number){id fields(first:100){nodes{... on ProjectV2FieldCommon{id name} ... on ProjectV2SingleSelectField{options{id name}}}}}}}""",
            {"login": OWNER, "number": PROJECT_NUMBER})
        project = data.get("user", {}).get("projectV2")
        if not project:
            raise CoordinationError("Project #7 is unavailable")
        fields = {f["name"]: (f["id"], {o["name"]: o["id"] for o in f.get("options", [])})
                  for f in project["fields"]["nodes"] if f and f.get("name") in {"Workflow", "Work owner"}}
        if set(fields) != {"Workflow", "Work owner"} or any(not f[1] for f in fields.values()):
            raise CoordinationError("Required single-select project fields were not found")
        return project["id"], fields

    def item(self, number: int) -> tuple[str, str | None, str | None]:
        # Find the exact issue content in the fixed project; never accept another board.
        cursor: str | None = None
        while True:
            data = self.graphql("""query($login:String!,$number:Int!,$after:String){user(login:$login){projectV2(number:$number){items(first:100,after:$after){pageInfo{hasNextPage endCursor}nodes{id content{... on Issue{number repository{nameWithOwner}}} fieldValues(first:30){nodes{... on ProjectV2ItemFieldSingleSelectValue{name field{... on ProjectV2FieldCommon{name}}}}}}}}}}""",
                {"login": OWNER, "number": PROJECT_NUMBER, "after": cursor})
            project = data.get("user", {}).get("projectV2")
            if not project:
                raise CoordinationError("Project #7 is unavailable")
            items = project["items"]
            for item in items["nodes"]:
                content = item.get("content") or {}
                if content.get("number") == number and (content.get("repository") or {}).get("nameWithOwner") == REPO:
                    values = {v["field"]["name"]: v["name"] for v in item["fieldValues"]["nodes"]
                              if v and v.get("field") and v["field"].get("name") in {"Workflow", "Work owner"}}
                    return item["id"], values.get("Workflow"), values.get("Work owner")
            if not items["pageInfo"]["hasNextPage"]:
                raise CoordinationError("Issue is not an item on Project #7")
            cursor = items["pageInfo"]["endCursor"]

    def set_field(self, project_id: str, item_id: str, field_id: str, option_id: str) -> None:
        self.graphql("""mutation($project:ID!,$item:ID!,$field:ID!,$option:String!){updateProjectV2ItemFieldValue(input:{projectId:$project,itemId:$item,fieldId:$field,value:{singleSelectOptionId:$option}}){projectV2Item{id}}}""",
            {"project": project_id, "item": item_id, "field": field_id, "option": option_id})

    def mirror(self, issue: dict[str, Any], workflow: str, owner: str | None) -> None:
        desired = {"workflow:" + slug(workflow)}
        if owner:
            desired.add("work-owner:" + slug(owner))
        current = {v["name"] for v in issue["labels"]}
        # Only mirror labels have these prefixes. Never remove other issue labels.
        obsolete = {v for v in current if v.startswith(("workflow:", "work-owner:"))} - desired
        for label in sorted(desired - current):
            try:
                self.call("POST", f"/repos/{REPO}/labels", data={"name": label, "color": "1d76db", "description": "Mirror of GitHub Project #7; do not edit manually"})
            except APIError as error:
                if error.status != 422:  # Existing label.
                    raise
            self.call("POST", f"/repos/{REPO}/issues/{issue['number']}/labels", data={"labels": [label]})
        for label in sorted(obsolete):
            self.call("DELETE", f"/repos/{REPO}/issues/{issue['number']}/labels/{urllib.parse.quote(label, safe='')}")
        actual = {v["name"] for v in self.issue(issue["number"])["labels"] if v["name"].startswith(("workflow:", "work-owner:"))}
        if actual != desired:
            raise CoordinationError("Issue labels do not match the verified board state")


def process(client: GitHub, request: Request, coordinators: dict[str, str]) -> str:
    issue = client.issue(request.issue_number)
    if "pull_request" in issue or issue["number"] != request.issue_number or not FEATURE.match(issue["title"]):
        raise CoordinationError("Requests must target an existing TenantShell feature issue")
    permission = client.permission(request.actor)
    if request.actor != OWNER and (permission not in {"admin", "maintain", "write"} or request.actor not in coordinators):
        raise CoordinationError("Actor is not an authorized coordinator")
    project_id, fields = client.project()
    item_id, current_workflow, current_owner = client.item(request.issue_number)
    options = {name: values for name, (_, values) in fields.items()}
    target_workflow, target_owner = plan(current_workflow, current_owner, request, options, coordinators, permission)
    for field_name, current, target in (("Work owner", current_owner, target_owner), ("Workflow", current_workflow, target_workflow)):
        if target != current:
            assert target is not None
            client.set_field(project_id, item_id, fields[field_name][0], fields[field_name][1][target])
    _, verified_workflow, verified_owner = client.item(request.issue_number)
    if (verified_workflow, verified_owner) != (target_workflow, target_owner):
        raise CoordinationError("Project fields did not verify after update")
    assert verified_workflow is not None
    client.mirror(issue, verified_workflow, verified_owner)
    # A final read detects board edits racing with label mirroring.
    _, final_workflow, final_owner = client.item(request.issue_number)
    if (final_workflow, final_owner) != (verified_workflow, verified_owner):
        raise CoordinationError("Project fields changed during label mirroring")
    return f"Workflow = {final_workflow}; Work owner = {final_owner or '(empty)'}"


def run(client: GitHub, coordinators: dict[str, str]) -> None:
    comments = client.comments()
    marked = {int(m.group(1)) for comment in comments for m in MARKER.finditer(comment.get("body") or "")
              if comment.get("user", {}).get("login") == "github-actions[bot]"}
    for comment in comments:
        if not (comment.get("body") or "").startswith("/ts-project") or comment["id"] in marked:
            continue
        issue_url = comment.get("issue_url", "")
        prefix = f"{API}/repos/{REPO}/issues/"
        if not issue_url.startswith(prefix) or not issue_url[len(prefix):].isdigit():
            continue
        issue_number = int(issue_url[len(prefix):])
        marker = f"<!-- tenantshell-project-request:{comment['id']}"
        # This durable marker is posted before any board mutation. If the run
        # dies afterward, the request remains unacknowledged and is not replayed.
        client.post(issue_number, f"{marker}:processing -->\nProcessing coordination request [#{comment['id']}]({comment['html_url']}).")
        try:
            request = parse_request(comment)
            assert request is not None
            result = process(client, request, coordinators)
            client.post(issue_number, f"{marker}:success -->\nVerified request [#{comment['id']}]({comment['html_url']}): {result}. Project #7 is authoritative.")
        except CoordinationError as error:
            client.post(issue_number, f"{marker}:failed -->\nRequest [#{comment['id']}]({comment['html_url']}) failed: {error}. No successful claim is acknowledged; inspect the board before retrying.")


def main() -> int:
    if len(sys.argv) != 2 or sys.argv[1] != "run" or os.environ.get("GITHUB_REPOSITORY") != REPO:
        print("This bridge only runs for reegannn/TenantShell", file=sys.stderr)
        return 2
    try:
        coordinators = parse_coordinators(os.environ.get("TENANTSHELL_COORDINATORS", ""))
        client = GitHub(os.environ.get("GITHUB_TOKEN", ""), os.environ.get("TENANTSHELL_PROJECT_TOKEN", ""))
        run(client, coordinators)
        return 0
    except CoordinationError as error:
        print(str(error), file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())

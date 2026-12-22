import unittest

from scripts.project_coordination import (
    CoordinationError, GitHub, Request, parse_request, plan, process, run,
)


OPTIONS = {
    "Workflow": {s: s for s in ("Backlog", "Ready", "In progress", "In review", "Blocked", "Done")},
    "Work owner": {s: s for s in ("Codex", "Claude", "Human")},
}


def request(action="claim", value="Codex", actor="reegannn", comment_id=101):
    return Request(comment_id, 2, actor, action, value)


class FakeClient:
    def __init__(self):
        self.workflow = "Ready"
        self.owner = None
        self.labels = []
        self.posts = []
        self.writes = []
        self.comments_data = []
        self.fail_write = False

    def comments(self):
        return self.comments_data

    def issue(self, number):
        return {"number": number, "title": "[TS-DEV-001] Repository foundation and CI", "labels": self.labels}

    def permission(self, actor):
        return "admin" if actor == "reegannn" else "write" if actor == "trusted-bot" else "none"

    def project(self):
        return "project-id", {name: (name, choices) for name, choices in OPTIONS.items()}

    def item(self, number):
        return "item-id", self.workflow, self.owner

    def set_field(self, project_id, item_id, field_id, option_id):
        if self.fail_write:
            raise CoordinationError("GitHub Projects query failed")
        self.writes.append((field_id, option_id))
        if field_id == "Workflow":
            self.workflow = option_id
        else:
            self.owner = option_id

    def mirror(self, issue, workflow, owner):
        self.labels = [{"name": "workflow:in-progress"}, {"name": "work-owner:codex"}]

    def post(self, issue_number, body):
        self.posts.append(body)


class CoordinationTests(unittest.TestCase):
    def test_competing_claim_rejected_and_first_owner_preserved(self):
        client = FakeClient()
        process(client, request(), {})
        with self.assertRaisesRegex(CoordinationError, "Conflicting claim"):
            process(client, request(value="Claude", comment_id=102), {})
        self.assertEqual((client.workflow, client.owner), ("In progress", "Codex"))

    def test_same_claim_is_idempotent(self):
        client = FakeClient()
        process(client, request(), {})
        client.writes.clear()
        process(client, request(comment_id=102), {})
        self.assertEqual(client.writes, [])

    def test_public_actor_cannot_read_project_or_claim(self):
        client = FakeClient()
        with self.assertRaisesRegex(CoordinationError, "not an authorized coordinator"):
            process(client, request(actor="outsider"), {})
        self.assertEqual(client.writes, [])

    def test_coordinator_cannot_claim_another_owner(self):
        client = FakeClient()
        with self.assertRaisesRegex(CoordinationError, "cannot claim"):
            process(client, request(value="Claude", actor="trusted-bot"), {"trusted-bot": "Codex"})

    def test_done_cannot_be_requested(self):
        with self.assertRaisesRegex(CoordinationError, "prohibited"):
            plan("In review", "Codex", request("transition", "Done"), OPTIONS, {}, "admin")

    def test_missing_credential_fails_closed(self):
        client = GitHub("", "")
        with self.assertRaisesRegex(CoordinationError, "credential is unavailable"):
            client.project()

    def test_failed_project_write_never_receives_success_ack(self):
        client = FakeClient()
        client.fail_write = True
        client.comments_data = [self.comment()]
        run(client, {})
        self.assertEqual(len(client.posts), 2)
        self.assertIn(":processing -->", client.posts[0])
        self.assertIn(":failed -->", client.posts[1])
        self.assertFalse(any(":success -->" in post for post in client.posts))

    def test_processing_marker_prevents_replay(self):
        client = FakeClient()
        client.comments_data = [self.comment(), self.comment(comment_id=102, actor="github-actions[bot]", body="<!-- tenantshell-project-request:101:processing -->")]
        run(client, {})
        self.assertEqual(client.posts, [])

    def test_untrusted_marker_does_not_suppress_request(self):
        client = FakeClient()
        client.comments_data = [self.comment(), self.comment(comment_id=102, actor="outsider", body="<!-- tenantshell-project-request:101:processing -->")]
        run(client, {})
        self.assertTrue(any(":success -->" in post for post in client.posts))

    def test_rejects_comment_with_extra_commands(self):
        with self.assertRaisesRegex(CoordinationError, "Invalid coordination command"):
            parse_request(self.comment(body="/ts-project claim Codex\nother command"))

    @staticmethod
    def comment(comment_id=101, actor="reegannn", body="/ts-project claim Codex"):
        return {"id": comment_id, "body": body, "user": {"login": actor},
                "issue_url": "https://api.github.com/repos/reegannn/TenantShell/issues/2",
                "html_url": f"https://github.com/reegannn/TenantShell/issues/2#issuecomment-{comment_id}"}


if __name__ == "__main__":
    unittest.main()

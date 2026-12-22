import unittest
from bff_mi import reconcile, resource, TARGET, MAPPER, CLIENTS, RESOURCE

CLIENT = "marine-mobile-bff"

class BffAudience(unittest.TestCase):
    def setUp(self):
        self.client = [{"id": "abc-123", "clientId": CLIENT, "protocol": "openid-connect",
                        "enabled": True, "publicClient": False, "serviceAccountsEnabled": True}]
        self.mappers = []
        self.posts = []

    def api(self, verb, path, body=None):
        if verb == "get" and path == "clients":
            return self.client
        self.assertEqual("clients/abc-123/protocol-mappers/models", path)
        if verb == "get":
            return self.mappers
        self.assertEqual("create", verb)
        self.posts.append(body)
        self.mappers.append(body)

    def test_check_only(self):
        self.assertEqual("missing", reconcile(self.api, CLIENT))
        self.assertFalse(self.posts)

    def test_minimal_and_idempotent(self):
        self.assertEqual("added", reconcile(self.api, CLIENT, apply=True))
        self.assertEqual("present", reconcile(self.api, CLIENT, apply=True))
        self.assertEqual([MAPPER], self.posts)
        self.assertEqual("marine-intelligence-api", TARGET)
        self.assertEqual("marine-mobile-bff", CLIENT)
        self.assertEqual("false", MAPPER["config"]["id.token.claim"])
        self.assertEqual("true", MAPPER["config"]["access.token.claim"])

    def test_conflict_is_not_overwritten(self):
        self.mappers = [dict(MAPPER, config={"included.client.audience": TARGET, "access.token.claim": "false"})]
        with self.assertRaises(ValueError):
            reconcile(self.api, CLIENT, apply=True)
        self.assertFalse(self.posts)

    def test_ambiguous_or_public_client_fails_closed(self):
        for clients in [[], self.client * 2, [dict(self.client[0], publicClient=True)]]:
            self.client = clients
            with self.assertRaises(ValueError):
                reconcile(self.api, CLIENT, apply=True)
        self.assertFalse(self.posts)

    def test_all_four_and_no_other_clients(self):
        self.assertEqual(4, len(set(CLIENTS)))
        for caller in CLIENTS:
            self.client[0]["clientId"] = caller
            self.mappers.clear()
            self.assertEqual("added", reconcile(self.api, caller, True))
        with self.assertRaises(ValueError):
            reconcile(self.api, "unrelated", True)

    def test_noninteractive_resource_only(self):
        rows = []
        def api(verb, path, body=None):
            self.assertEqual(path, "clients")
            if verb == "get":
                return rows
            rows.append(body)
        self.assertEqual("missing", resource(api))
        self.assertEqual("added", resource(api, True))
        self.assertEqual("present", resource(api, True))
        self.assertEqual([RESOURCE], rows)
        self.assertFalse(any(RESOURCE[k] for k in ("standardFlowEnabled", "implicitFlowEnabled",
                        "directAccessGrantsEnabled", "serviceAccountsEnabled", "publicClient")))
        rows[0] = dict(RESOURCE, standardFlowEnabled=True)
        with self.assertRaises(ValueError):
            resource(api, True)

if __name__ == "__main__":
    unittest.main()

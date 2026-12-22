import unittest
from mobile_mi import reconcile, TARGET, MAPPER, CLIENT

class MobileAudience(unittest.TestCase):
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
        self.assertEqual("missing", reconcile(self.api))
        self.assertFalse(self.posts)

    def test_minimal_and_idempotent(self):
        self.assertEqual("added", reconcile(self.api, apply=True))
        self.assertEqual("present", reconcile(self.api, apply=True))
        self.assertEqual([MAPPER], self.posts)
        self.assertEqual("marine-intelligence-api", TARGET)
        self.assertEqual("marine-mobile-bff", CLIENT)
        self.assertEqual("false", MAPPER["config"]["id.token.claim"])
        self.assertEqual("true", MAPPER["config"]["access.token.claim"])

    def test_conflict_is_not_overwritten(self):
        self.mappers = [dict(MAPPER, config={"included.client.audience": TARGET, "access.token.claim": "false"})]
        with self.assertRaises(ValueError):
            reconcile(self.api, apply=True)
        self.assertFalse(self.posts)

    def test_ambiguous_or_public_client_fails_closed(self):
        for clients in [[], self.client * 2, [dict(self.client[0], publicClient=True)]]:
            self.client = clients
            with self.assertRaises(ValueError):
                reconcile(self.api, apply=True)
        self.assertFalse(self.posts)

if __name__ == "__main__":
    unittest.main()

import unittest
from first_inbox import slowest_percent


class FirstInboxTests(unittest.TestCase):
    def setUp(self):
        self.db = {i: (200 + i,) for i in range(300)}
        self.log = {i: dict(PublishedToSendMs=20, CommitTransitMs=75,
                            ReceiveToCommitMs=5, PublishedToCommitMs=190) for i in self.db}

    def test_same_requests_and_distinct_envelopes(self):
        self.db[0] = (497,)
        self.db[1] = (15001,)
        r = slowest_percent(self.db, self.log)
        self.assertEqual(r['count'], 3)
        self.assertEqual(r['over_15s'], 1)
        self.assertEqual(r['tail_mean_ms']['before_commit_send'], 110)
        self.db[2] = (498,)
        self.assertEqual(slowest_percent(self.db, self.log)['count'], 4)

    def test_incomplete_or_invalid_stops(self):
        for val in (-20, None, float("nan"), float("inf"), 190, True):
            self.log[2]['CommitTransitMs'] = val
            with self.assertRaises(ValueError):
                slowest_percent(self.db, self.log)
        self.log.pop(2)
        with self.assertRaises(ValueError):
            slowest_percent(self.db, self.log)
        with self.assertRaises(ValueError):
            slowest_percent({}, {})

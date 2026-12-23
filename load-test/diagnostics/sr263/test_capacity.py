import unittest
from capacity import capacity, memory, drained


class CapacityTests(unittest.TestCase):
    def test_replica_and_pool_scenarios(self):
        service = {"primary": [4], "scheduler": [5, 5]}
        actual = capacity(40, 2, 6, [(2, service), (0, service)])
        self.assertEqual(actual["shared_headroom"], 14)
        self.assertEqual(actual["independent_headroom"], 4)
        self.assertEqual(capacity(40, 2, 6, [(3, service)])["independent_headroom"], -10)

    def test_invalid_budgets(self):
        for limits in ([], [False], [-1], [None], [0]):
            with self.assertRaises(ValueError):
                capacity(5, 0, 0, [(1, {"primary": limits})])

    def test_complete_window(self):
        rows = [[t, 20] for t in range(0, 43201, 30)]
        self.assertTrue(memory(43200, 0, 100, rows, 0)["complete_12h"])
        self.assertFalse(memory(43200, 0, 100, rows[4:], 0)["complete_12h"])
        self.assertFalse(memory(43200, 0, 100, rows[:-4], 0)["complete_12h"])
        self.assertFalse(memory(43200, 0, 100, rows[:10]+rows[20:], 0)["complete_12h"])

    def test_restart_excludes_old_peak(self):
        row = memory(43200, 43171, 100, [(43170, 99), (43180, 51)], 1, "OOMKilled")
        self.assertFalse(row["complete_12h"])
        self.assertEqual(row["last_reason"], "OOMKilled")
        self.assertEqual(row["peak_pct"], 51)
        with self.assertRaises(ValueError):
            memory(43200, 43171, 100, [(43170, 99)], 1)

    def test_fence_checks_include_both_sides_of_broker_snapshot(self):
        ok = [0, 0, 0, 0, 10, 10, 10, 0]
        self.assertTrue(drained(*ok))
        self.assertFalse(drained(*([0]*8)))
        for i in range(8):
            args = ok.copy()
            args[i] += 1
            self.assertFalse(drained(*args))
            args[i] = None
            with self.assertRaises(ValueError):
                drained(*args)

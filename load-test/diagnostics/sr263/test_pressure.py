import unittest
from pressure import summarize


class PressureTests(unittest.TestCase):
    def setUp(self):
        self.rows = [dict(t=i/2, busy=5, waiting=3, pool=5) for i in range(61)]
        self.cpu = [[0,0,0], [15,100,20], [30,300,30]]

    def test_different_denominators(self):
        result = summarize(self.rows, self.cpu, 0, 30, 5)
        self.assertEqual(result["waiting_connection_seconds"], 90)
        self.assertEqual(result["limited_period_pct"], 10)
        self.assertEqual(result["saturated_samples"], 61)

    def test_fail_closed(self):
        for samples, counters in [(self.rows, [[0,12,3],[30,5,4]]), (self.rows[:2], self.cpu),
                                  (self.rows, [[0,0,0],[1,1,1]]), (self.rows, [[0,0,0],[30,2,4]])]:
            with self.assertRaises(ValueError):
                summarize(samples, counters, 0, 30, 5)

    def test_wait_and_cpu_independent(self):
        result = summarize(self.rows, [[0,0,0],[30,200,0]], 0, 30, 5)
        self.assertEqual(result["limited_period_pct"], 0)
        self.assertEqual(result["waiting_max"], 3)

    def test_missing_pending_series_is_not_zero(self):
        del self.rows[1]["waiting"]
        result = summarize(self.rows, self.cpu, 0, 30, 5)
        self.assertIsNone(result["waiting_connection_seconds"])
        self.assertEqual(result["wait_samples"], 60)

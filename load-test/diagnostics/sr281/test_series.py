from series import summarize, LANES
import unittest


class SeriesTests(unittest.TestCase):
    def setUp(self):
        self.rows = []
        for i in range(3):
            job = str(i)
            tag = "sha-abc1234"
            run = dict(job=job, release=dict(tag=tag), qa="same")
            state = dict(hashes=["same"], fixture=True, stage="complete", vu=100, pool=10,
                         cpuActual=[75000, 100000], cpuRestored=[30000, 100000],
                         restored=True, isolated=False, removed=True, lanes={})
            for lane, keys in LANES.items():
                state["lanes"][lane] = dict(ok=True, cycles=300, requests=1225, checks=925,
                                            stats={k: [10, 11] for k in keys})
            audit = dict(job=job, state=state, cohort=[300], fleet=[17,17], grafana="ok",
                         windows=list(range(1+10*i, 6+10*i)), peak=80, drain=5)
            cert = {"safe": True, "pass": True, "job": job}
            delivery = dict(job=job, tag=tag, complete=True, rows=300, FirstCreatedMs=[300, 50, 80, 15000])
            gate = dict(job=job, tag=tag, limitMs=15000, firstCreatedP99Ms=15000, withinBudget=True)
            self.rows.append((run, audit, cert, delivery, gate))

    def test_lone_failure_not_masked_by_median(self):
        self.rows[1][1]["state"]["lanes"]["s7"]["stats"]["sr-create"][1] = 3000
        self.rows[1][2]["pass"] = False
        result = summarize(self.rows, "sha-abc1234")
        self.assertEqual(result["median"]["sr-create"], 11)
        self.assertEqual(result["within_targets"], [True, False, True])

    def test_incomplete_repeated_or_mixed_run_fails(self):
        for group in (self.rows[:2], self.rows[:2]+self.rows[:1], self.rows[::-1]):
            with self.assertRaises(ValueError):
                summarize(group, "sha-abc1234")
        self.rows[2][0]["qa"] = "changed"
        with self.assertRaises(ValueError):
            summarize(self.rows, "sha-abc1234")

    def test_invalid_and_unexpected_thresholds(self):
        for value in (float("nan"), -1, True, 125):
            self.rows[0][1]["peak"] = value
            with self.assertRaises(ValueError):
                summarize(self.rows, "sha-abc1234")

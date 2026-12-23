import unittest
from delivery_gate import check


class DeliveryGateTest(unittest.TestCase):
    def setUp(self):
        self.tag = 'sha-1234567'
        self.run = dict(job='run-1', release=dict(tag=self.tag))
        self.delivery = dict(job='run-1', tag=self.tag, volume=100, rows=300, complete=True,
                             FirstCreatedMs=[300, 4000, 8000, 15000])
        self.state = dict(vu=100, pool=10, stage='complete', iterations=300,
                          cpuActual=[75000, 100000], cpuRestored=[30000, 100000],
                          restored=True, removed=True, isolated=False,
                          outboxEmpty=True, matchedBlocked=1200,
                          db={'sr': 300, 'status1-1': 1200, 'status3-3': 1200, 'status3-1': 0},
                          lanes=dict(s6={}, s7=dict(ok=True, requests=1225, checks=925, cycles=300)))
        self.audit = dict(job='run-1', state=self.state, dbPending='0',
                          consumer=dict(requests=300, warnings=0, missing=0),
                          elk=[dict(total=600, errors=300, smtp=300, transport=0) for _ in range(4)])

    def evaluate(self):
        return check(self.run, self.audit, self.delivery, self.tag)['withinBudget']

    def test_boundary(self):
        self.assertTrue(self.evaluate())
        self.delivery['FirstCreatedMs'][-1] = 15000.01
        self.assertFalse(self.evaluate())

    def test_bad_distribution(self):
        for bad in [None, True, -1, 7999, float('nan'), float('inf'), '123']:
            self.delivery['FirstCreatedMs'][-1] = bad
            with self.subTest(bad=bad), self.assertRaises(ValueError):
                self.evaluate()

    def test_mixed_evidence(self):
        for key, value in [('tag', 'sha-1234568'), ('job', 'run-2'), ('rows', 299),
                           ('complete', False), ('FirstCreatedMs', [299, 1, 2, 3])]:
            with self.subTest(key=key), self.assertRaises(ValueError):
                check(self.run, self.audit, {**self.delivery, key: value}, self.tag)

    def test_safety(self):
        for obj, key, value in [(self.audit['elk'][0], 'transport', 1),
                                (self.audit['consumer'], 'missing', 1),
                                (self.state, 'restored', False), (self.state, 'outboxEmpty', False),
                                (self.state['db'], 'status3-1', 1), (self.state, 'matchedBlocked', 1199),
                                (self.state, 'pool', 5), (self.state, 'stage', 'failed')]:
            with self.subTest(key=key), self.assertRaises(ValueError):
                original = obj[key]
                obj[key] = value
                try:
                    self.evaluate()
                finally:
                    obj[key] = original

    def test_single_lane_requires_three_log_windows(self):
        del self.state['lanes']['s6']
        with self.assertRaises(ValueError):
            self.evaluate()
        self.audit['elk'] = [dict(total=600, errors=400, smtp=400, transport=0) for _ in range(3)]
        self.assertTrue(self.evaluate())

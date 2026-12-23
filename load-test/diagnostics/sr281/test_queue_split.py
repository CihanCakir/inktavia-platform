import unittest
from queue_split import split_counts, summarize


class QueueSplitTests(unittest.TestCase):
    def test_scoped_and_fail_closed(self):
        raw = "other\t100\t1\t2\nServiceRequestPublished\t5\t7\t1\n"
        self.assertEqual(split_counts(raw), dict(ready=5, unacked=7, consumers=1))
        for text in ("", raw*2, raw.replace("5", "-1"), raw.strip()[:-2]):
            with self.assertRaises(ValueError):
                split_counts(text)

    def test_peaks_must_be_simultaneous(self):
        data = [(i, dict(ready=a, unacked=b, consumers=1))
                for i, (a, b) in enumerate([(50, 1), (20, 8), (0, 0)])]
        result = summarize(data)
        self.assertEqual(result["peaks"], dict(ready=50, unacked=8, total=51))
        self.assertEqual(result["at_peak"]["unacked"], 1)
        for rows in ([], data[:-1], data*2, [(1, {})], [(1, dict(data[2][1], consumers=0))]):
            with self.assertRaises(ValueError):
                summarize(rows)

import tempfile
import unittest
from pathlib import Path
from trx_report import counts, duration, parse, pct


class ReportTests(unittest.TestCase):
    def test_parse_states_and_class(self):
        xml = '''<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
        <TestDefinitions><UnitTest id="a"><TestMethod className="Example.Tests, Assembly"/></UnitTest></TestDefinitions>
        <Results><UnitTestResult testId="a" testName="a" outcome="Passed" duration="00:00:01.5"/>
        <UnitTestResult testId="a" testName="b" outcome="Failed"/>
        <UnitTestResult testId="a" testName="c" outcome="NotExecuted"/>
        <UnitTestResult testId="a" testName="d" outcome="Other"/></Results></TestRun>'''
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / 'test.trx'
            path.write_text(xml)
            rows, _ = parse(path, 'premier')
        self.assertEqual(counts(rows), [1, 1, 1, 1, 4])
        self.assertEqual(rows[0]['class'], 'Example.Tests')
        self.assertEqual(rows[0]['duration'], 1.5)

    def test_empty_and_times(self):
        self.assertEqual(pct(0, 0), 'Н/Д')
        self.assertEqual(duration('1.01:00:00'), 90000)
        self.assertIsNone(duration('invalid'))


if __name__ == '__main__':
    unittest.main()

"""Shared CI configuration; standard library only."""
import json
import os
from pathlib import Path

SUITES = {
    'unit': ('Unit', 'Tests', 'TestCategory=Unit'),
    'demoqa': ('UI', 'DemoQaTests', 'TestCategory=DemoQA'),
    'premier': ('UI', 'Tests', 'FullyQualifiedName~HomePageTests|FullyQualifiedName~HeaderTests|FullyQualifiedName~SignInTests|FullyQualifiedName~RegistrationTests'),
    'wordpress': ('API', 'WorldPressApi', 'FullyQualifiedName~CrudTests|FullyQualifiedName~ValidationTests|FullyQualifiedName~PerformanceTests'),
}


def matrix():
    browsers = list(dict.fromkeys(os.environ.get('CI_BROWSERS', 'chromium').lower().split()))
    if not browsers or any(b not in {'chromium', 'firefox', 'webkit'} for b in browsers):
        raise ValueError('CI_BROWSERS must be a space-separated list of chromium, firefox, webkit.')
    return [dict(id=f'{s}-{b}', suite=s, browser=b) for s in SUITES
            for b in (browsers if SUITES[s][0] == 'UI' else ['none'])]


def write_json(path, data):
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding='utf-8')


if __name__ == '__main__':
    with open(os.environ['GITHUB_OUTPUT'], 'a', encoding='utf-8') as output:
        output.write('matrix=' + json.dumps({'include': matrix()}, separators=(',', ':')) + '\n')

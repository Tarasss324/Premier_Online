#!/usr/bin/env bash
# Portable macOS/Linux entry point. No evaluation of caller-controlled strings.
set -euo pipefail
ROOT="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
args=()
while (($#)); do
  case "$1" in
    --mode|--phase|--site|--profile|--filter|--browser|--workers|--output)
      if (($# < 2)) || [[ "$2" == --* ]]; then
        printf 'Missing value: %s\n' "$1" >&2; exit 64
      fi
      case "$1" in
        --mode) key=-Mode ;; --phase) key=-Phase ;; --site) key=-Site ;;
        --profile) key=-Profile ;; --filter) key=-Filter ;; --browser) key=-Browser ;;
        --workers) key=-Workers ;; --output) key=-OutputDirectory ;;
      esac
      args+=("$key" "$2"); shift 2 ;;
    --allow-tests) args+=(-AllowTests); shift ;;
    --allow-operations) args+=(-AllowOperations); shift ;;
    --skip-tests) args+=(-SkipTests); shift ;;
    --help|-h)
      printf '%s\n' 'Usage: scripts/quality-gate.sh [--mode MINIMAL|STANDARD|EXTENDED|DEEP]' \
        '  [--phase full|build|test] [--profile Unit|approved-profile] [--site All|site]' \
        '  [--filter VSTest-filter] [--browser chromium|firefox|webkit] [--workers 1|2|4]' \
        '  [--allow-tests] [--allow-operations] [--skip-tests] [--output new-directory]' \
        'Default: STANDARD, full, Unit; test execution requires --allow-tests.' \
        'Exit: 0 checks passed/explicitly skipped; 1 failed; 2 blocked; 64 usage.'
      exit 0 ;;
    *) printf 'Unknown option: %s\n' "$1" >&2; exit 64 ;;
  esac
done
if ! command -v pwsh >/dev/null 2>&1; then
  printf 'BLOCKED: PowerShell 7 (pwsh) is required; no tests ran.\n' >&2
  exit 2
fi
exec pwsh -NoLogo -NoProfile -File "$ROOT/tools/ci/Invoke-QualityGate.ps1" "${args[@]}"

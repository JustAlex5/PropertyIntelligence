#!/usr/bin/env bash
# Fail if private/customer artifacts or local secrets are tracked in git.
# Path-based only — GitHub secret scanning covers credential patterns.
set -euo pipefail

fail=0

deny() {
  echo "FORBIDDEN tracked path: $1"
  fail=1
}

while IFS= read -r f; do
  [ -z "$f" ] && continue
  case "$f" in
    data|data/*)
      deny "$f"
      ;;
    .env|.env.*)
      deny "$f"
      ;;
    *.pfx|*.pem)
      deny "$f"
      ;;
    appsettings.*.local.json)
      deny "$f"
      ;;
    credentials.json|*/credentials.json)
      deny "$f"
      ;;
  esac
done < <(git ls-files)

allowed_pdf="testdata/phase5/ben-gurion-10-demo.pdf"
while IFS= read -r f; do
  [ -z "$f" ] && continue
  if [ "$f" != "$allowed_pdf" ]; then
    echo "FORBIDDEN tracked PDF (customer/Tabu/generated reports must not be committed): $f"
    fail=1
  fi
done < <(git ls-files '*.pdf')

if git ls-files | grep -F 'נסח.pdf' >/dev/null; then
  echo "FORBIDDEN: official Tabu extract filename is tracked"
  fail=1
fi

if [ "$fail" -ne 0 ]; then
  echo "CI hygiene failed: private or secret paths are tracked."
  exit 1
fi

echo "CI hygiene passed."

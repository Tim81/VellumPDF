#!/usr/bin/env bash
# Tests eng/release-notes.sh. release.yml runs that script only on a tag, where a fault would
# show for the first time during a release, so ci.yml runs these cases on each of its runs.
set -euo pipefail

script="$(cd "$(dirname "$0")" && pwd)/release-notes.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
log="$work/CHANGELOG.md"
out="$work/notes.md"
failures=0

report() {
  if [[ $1 == ok ]]; then
    echo "ok    $2"
  else
    echo "FAIL  $2: $3"
    failures=$((failures + 1))
  fi
}

# accepts <name> <version> <expected notes, printf format>
accepts() {
  local msg
  # The expected text is the format string, so that \n in it becomes a newline.
  # shellcheck disable=SC2059
  if ! msg=$("$script" "$2" "$log" "$out" 2>&1); then
    report no "$1" "refused: $msg"
  elif ! printf -- "$3" | cmp -s - "$out"; then
    report no "$1" "wrong notes: $(head -c 200 "$out" | od -c | head -8)"
  else
    report ok "$1"
  fi
}

# refuses <name> <version> <text the error line must hold>
refuses() {
  local msg
  if msg=$("$script" "$2" "$log" "$out" 2>&1); then
    report no "$1" "accepted: $msg"
  elif [[ $msg != "::error::"*"$2"*"$3"*"limit 125000"* ]]; then
    report no "$1" "wrong message: $msg"
  elif [[ -e $out ]]; then
    report no "$1" "left an output file behind"
  else
    report ok "$1"
  fi
}

# cannot <name> <changelog> <output> <text the error line must hold>
cannot() {
  local msg
  if msg=$("$script" 1.0.0 "$2" "$3" 2>&1); then
    report no "$1" "accepted: $msg"
  elif [[ $msg != "::error::"*"1.0.0"*"$4"* ]]; then
    report no "$1" "wrong message: $msg"
  else
    report ok "$1"
  fi
}

# filled <count> <character>: a section whose notes are exactly <count> characters, the last one
# being the newline.
filled() {
  { printf '## [1.0.0]\n\n'
    awk -v n="$(($1 - 1))" -v c="$2" 'BEGIN { s = c; while (n > 0) { if (n % 2) printf "%s", s; n = int(n / 2); if (n) s = s s } print "" }'
    printf '\n## [0.9.0]\n\nOld.\n'
  } > "$log"
}

printf '# Changelog\n\n## [1.1.0] - 2026-01-02\n\n\n### Added\n\n- One.\n\n\n## [1.0.0]\n\n- Two.\n' > "$log"
accepts "normal section, outer blank lines trimmed" 1.1.0 '### Added\n\n- One.\n'
accepts "last section of the file" 1.0.0 '- Two.\n'
refuses "missing section" 1.2.0 "no '## [1.2.0]' section"

printf '## [1.1.0]\n## [1.0.0]\n\n- Two.\n' > "$log"
refuses "empty section" 1.1.0 "is empty (length 0 "

printf '## [1.1.0]\n\n   \n\t\n\n## [1.0.0]\n\n- Two.\n' > "$log"
refuses "blank lines only" 1.1.0 "is empty"

printf '## [2.4.0-preview.1] - 2026-01-01\n\n- Preview.\n' > "$log"
refuses "release does not match the prerelease heading" 2.4.0 "no '## [2.4.0]' section"
printf '## [2.4.0] - 2026-02-01\n\n- Final.\n' > "$log"
refuses "prerelease does not match the release heading" 2.4.0-preview.1 "no '## [2.4.0-preview.1]' section"
printf '## [2.4.0] - 2026-02-01\n\n- Final.\n\n## [2.4.0-preview.1]\n\n- Preview.\n' > "$log"
accepts "release beside its prerelease" 2.4.0 '- Final.\n'
accepts "prerelease beside its release" 2.4.0-preview.1 '- Preview.\n'

printf '## [1.1.0]\r\n\r\n- One.\r\n\r\n- More.\r\n\r\n## [1.0.0]\r\n\r\n- Two.\r\n' > "$log"
accepts "CRLF input" 1.1.0 '- One.\n\n- More.\n'
printf '## [1.1.0]\r\n\r\n\r\n## [1.0.0]\r\n' > "$log"
refuses "CRLF blank section" 1.1.0 "is empty"

# U+00E9 is two bytes, U+2014 three, U+1F600 four: a byte count would refuse all of these.
for c in a $'\xc3\xa9' $'\xe2\x80\x94' $'\xf0\x9f\x98\x80'; do
  label=$(printf '%s' "$c" | od -An -tx1 | tr -d ' \n')
  filled 125000 "$c"
  if "$script" 1.0.0 "$log" "$out" | grep -q ': 125000 characters'; then
    report ok "exactly 125000 characters (bytes $label)"
  else
    report no "exactly 125000 characters (bytes $label)" "refused or miscounted"
  fi
  rm -f "$out"
  filled 125001 "$c"
  refuses "125001 characters (bytes $label)" 1.0.0 "is too long (length 125001 "
done

printf '## [1.0.0]\n\n- Two.\n' > "$log"
cannot "missing changelog" "$work/none.md" "$out" "cannot read the changelog file $work/none.md."
cannot "directory as changelog" "$work" "$out" "cannot read the changelog file $work."
cannot "output in a missing folder" "$log" "$work/none/notes.md" \
  "cannot write the output file $work/none/notes.md."

if (( failures )); then
  echo "::error::${failures} release-notes.sh case(s) failed."
  exit 1
fi

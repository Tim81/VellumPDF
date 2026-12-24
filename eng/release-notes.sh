#!/usr/bin/env bash
# Writes the CHANGELOG section of one version to a file, for use as GitHub release notes.
# Usage: eng/release-notes.sh <version> <changelog> <output>
#
# release.yml runs this before anything is built or pushed: a published NuGet version cannot be
# changed, so a section that cannot become the release notes has to stop the job first.
set -euo pipefail

# GitHub refuses a longer release body: "body is too long (maximum is 125000 characters)". Its
# documentation does not give the number.
limit=125000

if [[ $# -ne 3 || -z "$1" ]]; then
  echo "::error::usage: release-notes.sh <version> <changelog> <output>"
  exit 2
fi
version=$1
changelog=$2
output=$3

fail() {
  echo "::error::Release notes for ${version}: $1 (length ${2} characters, limit ${limit})."
  rm -f "$output"
  exit 1
}

# Checked before the extraction, so that the message names the file at fault. A directory is
# refused here too, which the awk implementations do not report alike.
if [[ ! -f "$changelog" || ! -r "$changelog" ]]; then
  echo "::error::Release notes for ${version}: cannot read the changelog file ${changelog}."
  exit 1
fi
if ! { : > "$output"; } 2>/dev/null; then
  echo "::error::Release notes for ${version}: cannot write the output file ${output}."
  exit 1
fi

# The section runs from its own "## [x.y.z]" heading to the next "## [" heading. The closing
# bracket is part of the match, so 2.4.0 and 2.4.0-preview.1 stay apart. CR is dropped first,
# because a CRLF blank line would otherwise count as text and survive the trimming.
awk -v ver="$version" '
  BEGIN { hdr = "## [" ver "]" }
  { sub(/\r$/, "") }
  substr($0, 1, length(hdr)) == hdr { inside = 1; found = 1; next }
  inside && substr($0, 1, 4) == "## [" { exit }
  inside { print }
  END { if (!found) exit 3 }
' "$changelog" \
  | sed -e '/./,$!d' \
  | tac | sed -e '/./,$!d' | tac \
  > "$output" || {
    status=("${PIPESTATUS[@]}")
    [[ ${status[0]} -eq 3 ]] && fail "no '## [${version}]' section in ${changelog}" 0
    fail "could not extract the section from ${changelog}" 0
  }

# Characters, not bytes: every byte of a UTF-8 text except the continuation bytes (0x80-0xBF)
# starts one code point. Counting those in the C locale gives the same figure on any machine,
# whichever locales it has installed. The final newline is counted, since gh sends the file whole.
length=$(LC_ALL=C tr -d '\200-\277' < "$output" | wc -c)
length=$((length))

if ! LC_ALL=C grep -q '[^[:space:]]' "$output"; then
  fail "the '## [${version}]' section in ${changelog} is empty" "$length"
fi
if (( length > limit )); then
  fail "the '## [${version}]' section in ${changelog} is too long" "$length"
fi

echo "Release notes for ${version}: ${length} characters, limit ${limit}."

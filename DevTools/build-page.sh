#!/bin/bash
# Builds the page https://digglesmods.github.io/DigglesModManager/ from the template in the directory "page":
# replaces the placeholders of page/index.html (see the comment there) and writes the page to the output directory.
#
# usage: DevTools/build-page.sh <version> <included-mods.md> <output directory>
#   version            version of the release, e.g. 1.5.0 (a leading "v" is removed)
#   included-mods.md   list of the mods of the release package, lines "- Name vX.Y" (written by build-release.sh,
#                      also part of the release notes)
# The latest release of DigglesHDmod is read from the GitHub API (GITHUB_TOKEN is used if it is set).
set -euo pipefail

if [ $# -ne 3 ]; then
	echo "usage: $0 <version> <included-mods.md> <output directory>" >&2
	exit 1
fi
version="${1#v}"
includedMods="$2"
out="$3"
root="$(cd "$(dirname "$0")/.." && pwd)"

authHeader=()
if [ -n "${GITHUB_TOKEN:-}" ]; then
	authHeader=(-H "Authorization: Bearer $GITHUB_TOKEN")
fi
hdmodVersion=$(curl -fsSL "${authHeader[@]}" "https://api.github.com/repos/DigglesMods/DigglesHDmod/releases/latest" \
	| grep -o -m 1 '"tag_name" *: *"[^"]*"' | sed -e 's/.*"v\{0,1\}\([^"]*\)"$/\1/')
if [ -z "$hdmodVersion" ]; then
	echo "Could not find the latest release of DigglesHDmod" >&2
	exit 1
fi

rm -rf "$out"
mkdir -p "$out"
cp -r "$root/page/." "$out/"

# the comment at the beginning of the template describes the placeholders, it is not part of the page
html=$(tr -d '\r' < "$root/page/index.html" | sed -e '/^<!--$/,/^-->$/d')
html="${html//@VERSION@/$version}"
html="${html//@HDMOD_VERSION@/$hdmodVersion}"

modCount=0
while read -r name modVersion; do
	if [[ "$html" != *"@MOD:$name@"* ]]; then
		echo "page/index.html has no entry for the mod $name (placeholder @MOD:$name@)" >&2
		exit 1
	fi
	html="${html//@MOD:$name@/${modVersion#v}}"
	modCount=$((modCount + 1))
done < <(tr -d '\r' < "$includedMods" | sed -n -e 's/^- \([^ ]*\) \(v[^ ]*\)$/\1 \2/p')

if [ "$modCount" -eq 0 ]; then
	echo "No mods found in $includedMods" >&2
	exit 1
fi
if unresolved=$(grep -o '@[A-Z_]*\(:[^@]*\)\{0,1\}@' <<< "$html"); then
	echo "Unresolved placeholders in page/index.html (mod not in the release package?):" >&2
	echo "$unresolved" >&2
	exit 1
fi

printf '%s\n' "$html" > "$out/index.html"
echo "Built the page for $version ($modCount mods, DigglesHDmod $hdmodVersion) in $out"

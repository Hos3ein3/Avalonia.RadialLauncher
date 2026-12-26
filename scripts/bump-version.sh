#!/bin/sh
# Usage:  scripts/bump-version.sh 1.0.9        change the version only
#         scripts/bump-version.sh 1.0.9 push   change it, commit everything and push (GitHub then publishes the release)
set -e
cd "$(dirname "$0")/.."
CSPROJ=src/RadialLauncher.App/RadialLauncher.App.csproj
NEW="$1"
if [ -z "$NEW" ] || ! echo "$NEW" | grep -Eq '^[0-9]+\.[0-9]+\.[0-9]+$'; then
  echo "Give a version like 1.0.9 (major.minor.patch)."; exit 1
fi
OLD=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$CSPROJ" | head -1)
sed -i.bak "s:<Version>$OLD</Version>:<Version>$NEW</Version>:" "$CSPROJ" && rm -f "$CSPROJ.bak"
echo "Version: $OLD -> $NEW"
if [ "$2" = "push" ]; then
  git add -A
  git commit -m "v$NEW"
  git push origin HEAD
  echo "Pushed. GitHub Actions now builds the release v$NEW (see the Actions tab)."
else
  echo "Now: git add -A && git commit -m \"v$NEW\" && git push   (or run this script again with 'push')."
fi

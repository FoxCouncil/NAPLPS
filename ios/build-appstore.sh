#!/bin/bash
# Build the iPad App Store deliverable: publishes Telidraw.iOS as a Release archive signed with
# the Apple Distribution identity and an App Store provisioning profile, and leaves the .ipa
# ready for TestFlight / App Store upload. The Mac counterpart is macos/build-appstore.sh.
#
# Required environment:
#   IOS_PROFILE_APP   path to the App Store provisioning profile (.mobileprovision) of
#                     com.foxcouncil.telidraw
# Optional:
#   CODESIGN_ID       "Apple Distribution: ..." identity (default: first one in the keychain)
#   BUILD_NUMBER      CFBundleVersion (CI passes the run number); 1 without it
#   DOTNET            the dotnet to use (default: dotnet on PATH); it needs the ios workload
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
ROOT="$(cd "$HERE/.." && pwd)"
OUT="${1:-$HERE/build}"
DOTNET="${DOTNET:-dotnet}"
BUNDLE_ID="com.foxcouncil.telidraw"

if [ -z "${IOS_PROFILE_APP:-}" ] || [ ! -f "$IOS_PROFILE_APP" ]; then
  echo "error: IOS_PROFILE_APP must be the path to the App Store provisioning profile of $BUNDLE_ID" >&2
  exit 1
fi

if [ -z "${CODESIGN_ID:-}" ]; then
  CODESIGN_ID="$(security find-identity -v -p codesigning | sed -n 's/.*"\(Apple Distribution: [^"]*\)".*/\1/p' | head -1)"
fi
if [ -z "$CODESIGN_ID" ]; then
  echo "error: distribution identity not found - need an 'Apple Distribution' cert in the keychain (or set CODESIGN_ID)" >&2
  exit 1
fi

# The build finds a profile by its name among the installed ones, so the profile is read
# (it is a signed plist) and installed under its UUID, where Xcode and the .NET SDK look.
PROFILE_PLIST="$(mktemp)"
trap 'rm -f "$PROFILE_PLIST"' EXIT
security cms -D -i "$IOS_PROFILE_APP" > "$PROFILE_PLIST"
PROFILE_UUID="$(/usr/libexec/PlistBuddy -c 'Print :UUID' "$PROFILE_PLIST")"
PROFILE_NAME="$(/usr/libexec/PlistBuddy -c 'Print :Name' "$PROFILE_PLIST")"
PROFILE_APP_ID="$(/usr/libexec/PlistBuddy -c 'Print :Entitlements:application-identifier' "$PROFILE_PLIST")"

# An App Store profile names one app: a wildcard or another app's profile cannot ship this one.
case "$PROFILE_APP_ID" in
  *."$BUNDLE_ID") ;;
  *) echo "error: the profile is for '$PROFILE_APP_ID', not for $BUNDLE_ID" >&2; exit 1 ;;
esac

for dir in "$HOME/Library/MobileDevice/Provisioning Profiles" "$HOME/Library/Developer/Xcode/UserData/Provisioning Profiles"; do
  mkdir -p "$dir"
  cp "$IOS_PROFILE_APP" "$dir/$PROFILE_UUID.mobileprovision"
done

echo "== publish $BUNDLE_ID (build ${BUILD_NUMBER:-1}) signed by '$CODESIGN_ID' with profile '$PROFILE_NAME' =="
# -t:Rebuild: an incremental device build can keep stale AOT objects, and the app then aborts
# at launch. ValidateXcodeVersion: the SDK pack names one Xcode version; newer ones build it.
"$DOTNET" publish "$ROOT/Telidraw.iOS/Telidraw.iOS.csproj" -t:Rebuild -c Release -r ios-arm64 \
  -p:EnableIos=true \
  -p:ValidateXcodeVersion=false \
  -p:ArchiveOnBuild=true \
  -p:CodesignKey="$CODESIGN_ID" \
  -p:CodesignProvision="$PROFILE_NAME" \
  ${BUILD_NUMBER:+-p:BUILD_NUMBER="$BUILD_NUMBER"} \
  --nologo

IPA="$(ls -t "$ROOT"/Telidraw.iOS/bin/Release/net10.0-ios/ios-arm64/publish/*.ipa | head -1)"
mkdir -p "$OUT"
cp "$IPA" "$OUT/Telidraw.ipa"
echo "built: $OUT/Telidraw.ipa"

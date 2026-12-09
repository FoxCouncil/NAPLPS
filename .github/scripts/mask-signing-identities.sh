#!/bin/bash
# Keeps the certificate holder out of the public run log.
#
# A signing identity reads  Apple Distribution: <person> (<team id>)  and codesign, productbuild
# and the .NET SDK all print it. This registers every identity of the keychain, and its parts,
# as log masks: the runner then prints *** in their place for the rest of the job.
#
# Usage: mask-signing-identities.sh <keychain>      (run it right after "security import")
set -euo pipefail

KEYCHAIN="${1:?usage: mask-signing-identities.sh <keychain>}"

security find-identity "$KEYCHAIN" | sed -n 's/^ *[0-9]*) \([0-9A-F]*\) "\(.*\)".*$/\1|\2/p' | sort -u | while IFS='|' read -r fingerprint identity; do
  # Apple's form only. A self-made identity has no person and no team id in it.
  case "$identity" in
    *": "*" ("*")") ;;
    *) continue ;;
  esac

  person="${identity#*: }"
  person="${person% (*}"
  team="${identity##*(}"
  team="${team%)}"

  echo "::add-mask::$fingerprint"
  echo "::add-mask::$identity"
  echo "::add-mask::$person"
  echo "::add-mask::$team"

  # Each name alone too: a tool can print one without the other.
  for word in $person; do
    if [ "${#word}" -ge 4 ]; then
      echo "::add-mask::$word"
    fi
  done
done

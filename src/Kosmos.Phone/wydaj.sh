#!/bin/sh
# wydaj.sh <plik IPA> <wersja> <właściciel/repozytorium> [commit]
# Wystawia IPA i źródło dla LiveContainera, AltStore i SideStore pod stałym
# adresem w wydaniu "iphone". Wersja musi być ta sama co w Info.plist.
set -e
ipa=$1 version=$2 repo=$3
files=https://github.com/$repo/releases/download/iphone
source=$(dirname "$ipa")/source.json

jq -n --arg version "$version" --arg files "$files" --arg repo "$repo" \
    --arg date "$(date -u +%Y-%m-%dT%H:%M:%SZ)" \
    --arg changes "$(git log -1 --format=%s "${4:-HEAD}")" \
    --argjson size "$(wc -c < "$ipa")" '
    "https://raw.githubusercontent.com/\($repo)/main" as $raw |
    "\($raw)/src/Kosmos.Phone/powloka/ikona.png" as $icon |
    "Symulator lotów kosmicznych na własnym silniku" as $subtitle |
    {
        name: "Free Orbit",
        identifier: "space.delta.freeorbit.source",
        subtitle: $subtitle,
        website: "https://github.com/\($repo)",
        iconURL: $icon,
        apps: [{
            name: "Free Orbit",
            bundleIdentifier: "space.delta.freeorbit",
            developerName: "Delta Space Systems",
            subtitle: $subtitle,
            localizedDescription: "\($subtitle), z prawdziwą grawitacją.",
            iconURL: $icon,
            versions: [{
                version: $version,
                buildVersion: ($version | split(".") | last),
                date: $date,
                localizedDescription: $changes,
                downloadURL: "\($files)/FreeOrbit.ipa",
                size: $size,
                minOSVersion: "16.0"
            }],
            appPermissions: {
                entitlements: [],
                privacy: {
                    NSLocalNetworkUsageDescription:
                        "Gra łączy się z innymi graczami w tej samej sieci."
                }
            }
        }],
        news: []
    }' > "$source"

gh release view iphone -R "$repo" >/dev/null 2>&1 ||
    gh release create iphone -R "$repo" --title "Free Orbit na iPhone'a" \
        --notes "Zawsze najnowsza wersja. Źródło: $files/source.json"
# Źródło na końcu, żeby nie zapowiadało pliku, którego jeszcze nie ma.
gh release upload iphone "$ipa" -R "$repo" --clobber
gh release upload iphone "$source" -R "$repo" --clobber

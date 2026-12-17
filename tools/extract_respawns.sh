#!/usr/bin/env bash
# Regenerate map data using https://github.com/jakobhellermann/rabex-cli
# Regenerate the embedded map datasets:
#   mapwarp_respawns.json - safe respawn points (HazardRespawnMarker + TransitionPoint respawn) normalized to [0,1] scenebounds
#   mapwarp_scene_sizes.json — room tile-map size in game units ({scene: [w, h]})
set -euo pipefail

GAME="silksong"
DATA="$(cd "$(dirname "$0")/.." && pwd)/data"
TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT

ref() { rabex --steam-game "$GAME" type "$1" references cat --jq "$2" >"$TMP/$1.json"; }

ref HazardRespawnMarker '{ scene:._self.scene, p: (go|transform|world_position) }'
ref TransitionPoint 'select((.respawnMarker.path_id // 0) == 0) | {scene:._self.scene, p: (go|transform|world_position)}'
ref tk2dTileMap '{scene:._self.scene, w:.width, h:.height}'

jq -ncjS '[inputs | select(.scene and .w > 0 and .h > 0) | {key: .scene, value: [.w, .h]}] | from_entries' \
	"$TMP/tk2dTileMap.json" >"$TMP/sizes.json"

jq -ncjS --slurpfile sizes "$TMP/sizes.json" '
    def round6: . * 1e6 | round / 1e6;
    $sizes[0] as $s
    | [inputs | select(.scene and .p and $s[.scene])]
    | group_by(.scene)
    | map(.[0].scene as $scene | {
        key: $scene,
        value: unique_by(.p.x, .p.y) | map([(.p.x / $s[$scene][0] | round6), (.p.y / $s[$scene][1] | round6)])
      })
    | from_entries
    | if length < 100 then error("only \(length) scenes extracted, refusing to overwrite") end
' "$TMP/HazardRespawnMarker.json" "$TMP/TransitionPoint.json" >"$TMP/respawns.json"

mv "$TMP/respawns.json" "$DATA/mapwarp_respawns.json"
mv "$TMP/sizes.json" "$DATA/mapwarp_scene_sizes.json"
jq -r '"scenes=\(length) points=\([.[] | length] | add)"' "$DATA/mapwarp_respawns.json" >&2

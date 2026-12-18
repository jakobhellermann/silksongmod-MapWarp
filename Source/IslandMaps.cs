using System.Collections.Generic;
using System.Linq;
using GlobalEnums;
using MapWarp.Compat;
using UnityEngine;

namespace MapWarp.Source;

// Put Sea of Sorrow islands next to the main map.
internal static class IslandMaps {
    private const float BaseOffsetY = 13.3f;

    private static readonly Dictionary<string, Vector2> offsets = new() {
        ["Undersea/Bay_Island_Twins"] = new Vector2(0.54f, 0f),
        ["Undersea/Bay_Island_Tavern"] = new Vector2(1.38f, -2.5f),
        ["Undersea/Bay_Island_Clam"] = new Vector2(0.57f, -6.7f),
        ["Undersea/Bay_Island_Test"] = new Vector2(-2.14f, -8.5f),
        ["Bay_Fort/Bay_Fort"] = new Vector2(-0.64f, -15.9f),
        ["BlueIsland/Bay_Island"] = new Vector2(0.44f, -19.8f),
        ["Undersea/Bay_Mansion"] = new Vector2(0.41f, -27.4f),
        ["Kelp_Forest/Kelp_Forest"] = new Vector2(-1.69f, -29.7f),
        ["Galleon/Galleon"] = new Vector2(-0.67f, -38.7f),
        ["Undersea/Bay_Island_Pillars"] = new Vector2(1.56f, -42.3f),
    };

    private static readonly Dictionary<Transform, Vector3> originalPositions = new();
    private static readonly List<GameObject> activated = [];

    private static bool Enabled => !MapWarpPlugin.HideIslandsInMainMap.Value;

    internal static void ShiftIslands(GameMap map) {
        if (!Enabled) return;

        foreach (var (path, offset) in offsets) {
            var group = map.transform.Find(path);
            if (!group || originalPositions.ContainsKey(group)) continue;

            originalPositions[group] = group.localPosition;
            group.localPosition += new Vector3(offset.x, BaseOffsetY + offset.y);
        }
    }

    internal static void ShowUnlockedZones(GameMap map, MapZone? setCurrent) {
        if (!Enabled || setCurrent != null || CollectableItemManager.IsInHiddenMode() || map.IsLostInAbyssPostMap())
            return;

        foreach (var zone in map.mapZoneInfo) {
            foreach (var parentInfo in zone.Parents) {
                var parent = parentInfo.Parent;
                if (parent == null || !parentInfo.IsUnlocked) continue;

                foreach (Transform child in parent.transform) Activate(child.gameObject);
                Activate(parent);
            }
        }
    }

    // CalculateMapScrollBounds over every visible room; the game skips rooms inside island groups
    internal static void ExpandPanBounds(GameMap map) {
        if (!Enabled) return;

        var scrollCenter = map.mapMarkerScrollArea.center;

        // Stored negated around the scroll area center
        var bounds = Negate(map.MapMarkerBounds, scrollCenter);
        foreach (var scene in map.GetComponentsInChildren<GameMapScene>())
            if (scene.TryGetSpriteBounds(map.transform, out var sceneBounds)) bounds.Encapsulate(sceneBounds);

        map.MapMarkerBounds = Negate(bounds, scrollCenter);
        map.ZoomedBounds = Negate(map.ApplyScrollAreaOffset(bounds), scrollCenter);
    }

    // On islands the quick map centers on the island, so move back to regular position
    internal static void RestoreIslandQuickmapPosition(GameMap map) {
        if (CurrentIsland() is not { } island) return;

        var shift = island.localPosition - originalPositions[island];
        map.transform.localPosition -= Vector3.Scale(shift, map.transform.localScale);
    }

    internal static void ZoomToCurrentIsland(GameMap map, ref Vector2 position) {
        if (!CurrentIsland()) return;

        position = ((Vector2)map.mapMarkerScrollArea.center - map.currentScenePos) * GameCompat.SceneMapEndScale;
    }

    private static Transform? CurrentIsland() {
        var sceneName = GameManager.instance.sceneName;
        foreach (var group in originalPositions.Keys)
            if (group.Find(sceneName)) return group;
        return null;
    }

    internal static void Restore() {
        foreach (var (group, original) in originalPositions)
            if (group != null) group.localPosition = original;
        originalPositions.Clear();

        foreach (var go in activated.OfType<GameObject>()) go.SetActive(false);
        activated.Clear();
    }

    private static void Activate(GameObject go) {
        if (go.activeSelf) return;

        go.SetActive(true);
        activated.Add(go);
    }

    private static Bounds Negate(Bounds bounds, Vector3 scrollCenter) {
        bounds.center = -bounds.center + scrollCenter;
        return bounds;
    }
}

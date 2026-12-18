using System;
using GlobalEnums;

namespace MapWarp.Source;

// UnlockEntireMap: act as if every zone's map is owned. ShowFullMapInQuickmap: show every zone in the quick map.
internal static class MapReveal {
    private static bool Enabled => MapWarpPlugin.UnlockEntireMap.Value;

    // The quick map passes its zone as setCurrent, the world map null for every zone.
    internal static void WidenQuickMapScope(ref MapZone? setCurrent) {
        if (MapWarpPlugin.ShowFullMapInQuickmap.Value) setCurrent = null;
    }

    internal static void RevealRooms(GameMap map) {
        // Without the zone's map item the game renders visited rooms only as the rough sketch (SetupMap).
        var showFull = MapWarpPlugin.ShowFullMapInQuickmap.Value;
        if (!showFull && !Enabled) return;
        try {
            var scenes = map.GetComponentsInChildren<GameMapScene>(true);
            if (showFull) MapUtil.ActivateAllRooms(scenes, map.transform);
            foreach (var scene in scenes) {
                // Only zones EnableUnlockedAreas made visible, so UnlockEntireMap alone doesn't widen the quick map.
                var parent = scene.transform.parent;
                if (parent == null || !parent.gameObject.activeInHierarchy) continue;
                scene.SetVisited();
                scene.SetMapped();
            }
        } catch (Exception e) {
            Log.Error(e);
        }
    }

    // The next-area pointers are redundant with the full map. Forced off here, since SetDisplayNextArea runs after
    // EnableUnlockedAreas.
    internal static void HideNextAreaDisplay(ref bool display) {
        if (MapWarpPlugin.ShowFullMapInQuickmap.Value) display = false;
    }

    // HasAnyMap gates the inventory map pane, ParentInfo.IsUnlocked whether a zone opens.
    internal static void ForceUnlocked(ref bool unlocked) {
        if (Enabled) unlocked = true;
    }

    // The Abyss "lost" states hide every zone but the Abyss, and the inventory map.
    internal static void ClearLostInAbyss(ref bool lost) {
        if (Enabled) lost = false;
    }
}

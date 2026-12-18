using GlobalEnums;
using HarmonyLib;
using UnityEngine;

namespace MapWarp.Source;

// ReSharper disable file InconsistentNaming

[HarmonyPatch]
internal static class Patches {
    [HarmonyPostfix]
    [HarmonyPatch(typeof(GameMap.ParentInfo), nameof(GameMap.ParentInfo.IsUnlocked), MethodType.Getter)]
    private static void IsUnlocked(ref bool __result) => MapReveal.ForceUnlocked(ref __result);

    [HarmonyPostfix]
    [HarmonyPatch(typeof(GameMap), nameof(GameMap.OnEnable))]
    private static void GameMapOnEnable() => MapSetup.Setup();

    [HarmonyPostfix]
    [HarmonyPatch(typeof(GameMap), nameof(GameMap.Update))]
    private static void GameMapUpdate(GameMap __instance) => MapTeleport.OnMapUpdate(__instance);

    [HarmonyPrefix]
    [HarmonyPatch(typeof(GameMap), nameof(GameMap.EnableUnlockedAreas))]
    private static void EnableUnlockedAreasPrefix(ref MapZone? setCurrent) =>
        MapReveal.WidenQuickMapScope(ref setCurrent);

    [HarmonyPostfix]
    [HarmonyPatch(typeof(GameMap), nameof(GameMap.EnableUnlockedAreas))]
    private static void EnableUnlockedAreasPostfix(GameMap __instance, MapZone? setCurrent) {
        IslandMaps.ShowUnlockedZones(__instance, setCurrent);
        MapReveal.RevealRooms(__instance);
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(GameMap), nameof(GameMap.WorldMap))]
    private static void WorldMapPrefix(GameMap __instance) => IslandMaps.ShiftIslands(__instance);

    [HarmonyPostfix]
    [HarmonyPatch(typeof(GameMap), nameof(GameMap.WorldMap))]
    private static void WorldMapPostfix(GameMap __instance) {
        IslandMaps.ExpandPanBounds(__instance);
        MapNavigation.ResetView();
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(GameMap), nameof(GameMap.TryOpenQuickMap))]
    private static void TryOpenQuickMapPrefix(GameMap __instance) => IslandMaps.ShiftIslands(__instance);

    [HarmonyPostfix]
    [HarmonyPatch(typeof(GameMap), nameof(GameMap.TryOpenQuickMap))]
    private static void TryOpenQuickMapPostfix(GameMap __instance) {
        IslandMaps.RestoreIslandQuickmapPosition(__instance);
        MapNavigation.ResetView();
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(GameMap), nameof(GameMap.GetZoomPosition))]
    private static void GetZoomPosition(GameMap __instance, ref Vector2 __result) =>
        IslandMaps.ZoomToCurrentIsland(__instance, ref __result);

    [HarmonyPostfix]
    [HarmonyPatch(typeof(GameMap), nameof(GameMap.CloseQuickMap))]
    private static void CloseQuickMap() => IslandMaps.Restore();

    [HarmonyPostfix]
    [HarmonyPatch(typeof(InventoryMapManager), nameof(InventoryMapManager.OnDisable))]
    private static void InventoryMapDisable() => IslandMaps.Restore();

    [HarmonyPostfix]
    [HarmonyPatch(typeof(GameMap), nameof(GameMap.IsLostInAbyssPreMap))]
    private static void IsLostInAbyssPreMap(ref bool __result) => MapReveal.ClearLostInAbyss(ref __result);

    [HarmonyPostfix]
    [HarmonyPatch(typeof(GameMap), nameof(GameMap.IsLostInAbyssPostMap))]
    private static void IsLostInAbyssPostMap(ref bool __result) => MapReveal.ClearLostInAbyss(ref __result);

    [HarmonyPostfix]
    [HarmonyPatch(typeof(PlayerData), nameof(PlayerData.HasAnyMap), MethodType.Getter)]
    private static void HasAnyMap(ref bool __result) => MapReveal.ForceUnlocked(ref __result);

    [HarmonyPrefix]
    [HarmonyPatch(typeof(MapNextAreaDisplay), nameof(MapNextAreaDisplay.Refresh))]
    private static void MapNextAreaDisplayRefresh(ref bool display) => MapReveal.HideNextAreaDisplay(ref display);

    [HarmonyPrefix]
    [HarmonyPatch(typeof(MapMarkerArrow), nameof(MapMarkerArrow.OnGameMapViewPosUpdated))]
    private static bool MarkerViewPosUpdated(MapMarkerArrow __instance) =>
        QuestMarkerDeclutter.OnViewPosUpdated(__instance);

    [HarmonyPostfix]
    [HarmonyPatch(typeof(InventoryMapManager), nameof(InventoryMapManager.OnPaneStart))]
    private static void InventoryMapPaneStart(InventoryMapManager __instance) =>
        MapTeleport.ResetWideMapPose(__instance);

    [HarmonyPostfix]
    [HarmonyPatch(typeof(GameManager), nameof(GameManager.PositionHeroAtSceneEntrance))]
    private static void PositionHeroAtSceneEntrance(GameManager __instance) =>
        MapTeleport.PlacePendingTeleport(__instance);

    [HarmonyPostfix]
    [HarmonyPatch(typeof(HeroController), nameof(HeroController.FinishedEnteringScene))]
    private static void FinishedEnteringScene(HeroController __instance) =>
        MapTeleport.ReapplyHazardRespawnAfterEntry(__instance);

    [HarmonyPrefix]
    [HarmonyPatch(typeof(InputHandler), nameof(InputHandler.SetCursorEnabled), typeof(bool))]
    private static void SetCursorEnabled(ref bool isEnabled) => MapNavigation.KeepCursorEnabled(ref isEnabled);

    [HarmonyPostfix]
    [HarmonyPatch(typeof(ToolItem), nameof(ToolItem.IsEquipped), MethodType.Getter)]
    private static void ToolIsEquipped(ToolItem __instance, ref bool __result) =>
        CompassAlways.ForceEquipped(__instance, ref __result);
}

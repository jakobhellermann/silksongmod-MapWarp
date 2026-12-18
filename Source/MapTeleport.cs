using System;
using System.Collections.Generic;
using MapWarp.Source.Toasts;
using GlobalEnums;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AddressableAssets;
using Object = UnityEngine.Object;

namespace MapWarp.Source;

internal static class MapTeleport {
    // Cross-scene teleport target, resolved once the destination's scene size is known.
    private static bool pendingDreamGate;
    private static Vector2 pendingNormalized;
    private static bool pendingExact;

    // Re-applied after FinishedEnteringScene of a cross-scene teleport, see ReapplyHazardRespawnAfterEntry.
    private static (Vector3 pos, bool facingRight)? lastSafeRespawn;
    private static (Vector3 pos, bool facingRight)? pendingReapplyRespawn;

    // Room under the cursor while a map is open.
    internal static string? PreviewRoom;

    // Every room whose box contains the cursor; room boxes can overlap. Reused each frame.
    internal static readonly List<(string room, Bounds bounds)> PreviewCandidates = new();

    // Teleport target under the cursor in world coordinates, null without a hovered room or its scene size.
    internal static string? PreviewTarget;

    private static HashSet<object>? addressableKeys;

    // Where room boxes overlap, the scene selection can pick the wrong scene and an exact teleport lands out of
    // bounds.
    private const bool ExactTeleportEnabled = false;

    internal static bool IsLoadableScene(string sceneName) {
        if (addressableKeys == null) {
            addressableKeys = [];
            foreach (var locator in Addressables.ResourceLocators)
                addressableKeys.UnionWith(locator.Keys);
        }
        return addressableKeys.Contains("Scenes/" + sceneName);
    }

    // The live GameMap, set from its Update.
    internal static GameMap? Current;

    // Runs every frame, so errors must not escape.
    internal static void OnMapUpdate(GameMap map) {
        try {
            Current = map;
            HandleMap(map);
        } catch (Exception e) {
            ClearPreview();
            Log.Error(e);
        }
    }

    private static void ClearPreview() {
        PreviewRoom = null;
        PreviewTarget = null;
        PreviewCandidates.Clear();
    }

    private static void HandleMap(GameMap gameMap) {
        if (!MapWarpPlugin.EnableTeleport.Value) {
            ClearPreview();
            return;
        }

        // GameMap stays active when closed; the map camera only renders while a map (also the quick map) is open.
        var mapCamGo = gameMap.gameObject.activeInHierarchy ? GameObject.Find("Map Camera") : null;
        var mapCam = mapCamGo != null ? mapCamGo.GetComponent<Camera>() : null;
        if (mapCam == null || !mapCam.isActiveAndEnabled) {
            ClearPreview();
            return;
        }

        var gm = GameManager.instance;
        var hasRoom = TryGetRoomUnderCursor(mapCam, out var best, out var normalized);

        PreviewRoom = hasRoom ? best.Name : null;

        // Where a Shift teleport lands, so only shown with Shift.
        var showTarget = ExactTeleportEnabled && hasRoom &&
                         (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
        PreviewTarget = showTarget && SceneSizes.Get(best.Name) is { } size
            ? $"{normalized.x * size.x:0}, {normalized.y * size.y:0}"
            : null;

        // Left mouse pans the map.
        if (!Input.GetMouseButtonDown(1)) return;

        if (!hasRoom) {
            ToastManager.Toast("No room under cursor");
            return;
        }

        if (gm == null) return;

        var exact = ExactTeleportEnabled &&
                    (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));

        var targetScene = best.Name;
        if (targetScene == gm.sceneName) {
            CloseInventoryMap();
            var sceneSize = gameMap.currentSceneSize;
            PlaceHero(new Vector2(normalized.x * sceneSize.x, normalized.y * sceneSize.y), exact);
            return;
        }

        if (!IsLoadableScene(targetScene)) {
            ToastManager.Toast($"Can't teleport: scene '{targetScene}' is not loaded");
            return;
        }

        CloseInventoryMap();

        pendingDreamGate = true;
        pendingNormalized = normalized;
        pendingExact = exact;
        // The dreamGate entry never sends SCENE FADE IN, so a fade-out would stay black.
        gm.BeginSceneTransition(new GameManager.SceneLoadInfo {
            SceneName = targetScene,
            HeroLeaveDirection = GatePosition.unknown,
            EntryGateName = "dreamGate",
            EntryDelay = 0f,
            PreventCameraFadeOut = true,
            WaitForSceneTransitionCameraFade = false
        });
    }

    private static void CloseInventoryMap() {
        if (PlayerData.instance == null || !PlayerData.instance.isInventoryOpen) return;

        var mapGo = GameObject.Find("_GameCameras/HudCamera/In-game/Inventory/Map");
        if (mapGo == null) return;

        // A normal close sends PANE RESET to the map pane; INVENTORY CANCEL sends it to the wrong one.
        PlayMakerFSM.FindFsmOnGameObject(mapGo, "UI Control")?.SendEvent("PANE RESET");

        // INVENTORY CANCEL leaves Do Not Close set. The map's zoom state is fixed on the next open (ResetWideMapPose).
        if (PlayMakerFSM.FindFsmOnGameObject(mapGo.transform.parent.gameObject, "Inventory Control") is { } inventoryControl) {
            inventoryControl.FsmVariables.GetFsmBool("Do Not Close").Value = false;
            inventoryControl.SendEvent("INVENTORY CANCEL");
        }
    }

    // A teleport can close the map while zoomed in, so ZoomOut never runs and the wide map stays faded and scaled.
    internal static void ResetWideMapPose(InventoryMapManager manager) {
        var wideMap = manager.GetComponentInChildren<InventoryWideMap>(true);
        if (wideMap != null) {
            wideMap.FadeGroup.AlphaSelf = 1f;
            var offset = wideMap.PositionOffset;
            wideMap.transform.localScale = manager.zoneMapInitialScale;
            wideMap.transform.localPosition = new Vector3(offset.x, offset.y, wideMap.transform.localPosition.z);
        }
        if (manager.GetComponentInParent<InventoryPaneList>() is { } paneList) paneList.CanSwitchPanes = true;
    }

    // Room whose sprite bounds contain the cursor (among overlaps, the nearest respawn point wins), with the cursor's
    // normalized position in it.
    private static bool TryGetRoomUnderCursor(Camera mapCam, out GameMapScene best, out Vector2 normalized) {
        best = null!;
        normalized = default;
        PreviewCandidates.Clear();
        var mouse = (Vector2)Input.mousePosition;
        var bestDist = float.MaxValue;
        Bounds bestBounds = default;

        foreach (var scene in Object.FindObjectsByType<GameMapScene>(FindObjectsInactive.Exclude,
                     FindObjectsSortMode.None)) {
            var sr = scene.GetComponent<SpriteRenderer>();
            if (sr == null || sr.sprite == null) continue;

            // Letterbox-corrected, see MapUtil.
            var smin = MapUtil.WorldToScreen(mapCam, sr.bounds.min);
            var smax = MapUtil.WorldToScreen(mapCam, sr.bounds.max);
            float xMin = Mathf.Min(smin.x, smax.x), xMax = Mathf.Max(smin.x, smax.x);
            float yMin = Mathf.Min(smin.y, smax.y), yMax = Mathf.Max(smin.y, smax.y);

            if (mouse.x < xMin || mouse.x > xMax) continue;
            if (mouse.y < yMin || mouse.y > yMax) continue;

            // Map segments (e.g. Bonetown_top_right) aren't loadable scenes.
            if (!IsLoadableScene(scene.Name)) continue;

            PreviewCandidates.Add((scene.Name, sr.bounds));

            var dist = SceneCursorScore(mapCam, scene.Name, sr.bounds, mouse);
            if (dist < bestDist) {
                bestDist = dist;
                best = scene;
                bestBounds = sr.bounds;
            }
        }

        // ReSharper disable once CompareOfFloatsByEqualityOperator
        if (bestDist == float.MaxValue) return false;

        var bsmin = MapUtil.WorldToScreen(mapCam, bestBounds.min);
        var bsmax = MapUtil.WorldToScreen(mapCam, bestBounds.max);
        normalized = new Vector2(
            Mathf.Clamp01((mouse.x - bsmin.x) / (bsmax.x - bsmin.x)),
            Mathf.Clamp01((mouse.y - bsmin.y) / (bsmax.y - bsmin.y)));
        return true;
    }

    // Squared screen distance from the cursor to the scene's nearest respawn point, else to its box centre.
    private static float SceneCursorScore(Camera mapCam, string scene, Bounds worldBounds, Vector2 mouse) {
        var points = RespawnPoints.Get(scene);
        if (points == null || points.Count == 0)
            return (MapUtil.WorldToScreen(mapCam, worldBounds.center) - mouse).sqrMagnitude;

        var best = float.MaxValue;
        foreach (var p in points) {
            var world = new Vector3(worldBounds.min.x + p.x * worldBounds.size.x,
                worldBounds.min.y + p.y * worldBounds.size.y, worldBounds.center.z);
            var d = (MapUtil.WorldToScreen(mapCam, world) - mouse).sqrMagnitude;
            if (d < best) best = d;
        }

        return best;
    }

    // The game can't resolve the dreamGate entry point and lands at a fallback position. As a postfix of the caller,
    // not FindEntryPoint, so DebugMod's dreamGate prefix can't override it.
    internal static void PlacePendingTeleport(GameManager gm) {
        if (!pendingDreamGate) return;
        pendingDreamGate = false;
        PlaceHero(new Vector2(pendingNormalized.x * gm.GetSceneWidth(),
            pendingNormalized.y * gm.GetSceneHeight()), pendingExact);

        // FinishedEnteringScene re-anchors the hazard respawn to the landing position afterwards.
        pendingReapplyRespawn = lastSafeRespawn;
    }

    // Otherwise a landing inside a hazard respawns into it in a loop, each respawn with a blocking GC.
    internal static void ReapplyHazardRespawnAfterEntry(HeroController hero) {
        if (pendingReapplyRespawn is not { } respawn) return;
        pendingReapplyRespawn = null;
        hero.SetHazardRespawn(respawn.pos, respawn.facingRight);
    }

    // Snaps to the nearest safe spot, else the ground below the target. Exact drops the hero at the target.
    private static void PlaceHero(Vector2 target, bool exact) {
        var hasSafeSpot = TryFindNearestSafeSpot(target, out var safeSpot);

        // Before the hero can touch anything lethal, so a hazard death respawns safely.
        var hero = HeroController.UnsafeInstance;
        if (hero == null) return;
        if (hasSafeSpot) {
            hero.SetHazardRespawn(safeSpot, hero.cState.facingRight);
            lastSafeRespawn = (safeSpot, hero.cState.facingRight);
        } else {
            lastSafeRespawn = null;
        }

        if (exact)
            hero.transform.position = new Vector3(target.x, target.y, hero.transform.position.z);
        else if (hasSafeSpot)
            PlaceHeroOnGround(safeSpot);
        else
            PlaceHeroOnGround(target);
    }

    // Nearest transition or hazard-respawn marker in the loaded scene; the game spawns the hero at both.
    private static bool TryFindNearestSafeSpot(Vector2 target, out Vector3 safeSpot) {
        var bestDist = float.MaxValue;
        safeSpot = Vector3.zero;
        var found = false;

        foreach (var m in Object.FindObjectsByType<HazardRespawnMarker>(FindObjectsSortMode.None)) {
            var d = ((Vector2)m.transform.position - target).sqrMagnitude;
            if (d < bestDist) (bestDist, safeSpot, found) = (d, m.transform.position, true);
        }

        foreach (var tp in Object.FindObjectsByType<TransitionPoint>(FindObjectsSortMode.None)) {
            var pos = tp.respawnMarker != null ? tp.respawnMarker.transform.position : tp.transform.position;
            var d = ((Vector2)pos - target).sqrMagnitude;
            if (d < bestDist) (bestDist, safeSpot, found) = (d, pos, true);
        }

        return found;
    }

    // The game's ground snap; useExtended searches the full scene height.
    private static void PlaceHeroOnGround(Vector2 target) {
        var hero = HeroController.UnsafeInstance;
        if (hero == null) return;
        var ground = hero.FindGroundPoint(target, true);
        hero.transform.position = new Vector3(ground.x, ground.y, hero.transform.position.z);
    }
}

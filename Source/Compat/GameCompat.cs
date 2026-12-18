using System;
using HarmonyLib;

namespace MapWarp.Compat;

internal static class GameCompat {
    /// Copies of InventoryMapManager.SceneMapStartScale/EndScale.x, private _sceneMapStartScale/_sceneMapEndScale from 1.0.33337 on
    internal const float SceneMapStartScale = 0.39f;
    internal const float SceneMapEndScale = 1.15f;

    /// 1.1+
    private static readonly Type? islandGroupType = AccessTools.TypeByName("GameMapIsolatedSceneGroup");

    internal static bool IsIslandRoom(GameMapScene scene) =>
        islandGroupType != null && scene.transform.parent.GetComponent(islandGroupType) != null;
}

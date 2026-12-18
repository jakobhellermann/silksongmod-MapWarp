using System;
using System.Linq;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace MapWarp.Source;

// Make the quick map (single map button) appear instantly instead of playing its ~0.45s open animation.
// Wait 0.15s: https://jakobhellermann.github.io/hk-fsms/ss/coremanagers_assets__gamecameras.bundle/_GameCameras/HudCamera/In-game/Quick%20Map/Quick%20Map?mode=pseudo#Open/6
// FadeTime=0.3: https://jakobhellermann.github.io/hk-fsms/ss/coremanagers_assets__gamecameras.bundle/_GameCameras/HudCamera/In-game/Quick%20Map/Quick%20Map?mode=pseudo#Has%20Map/4
internal static class InstantMapOpen {
    private static float? origWait;
    private static float? origFade;

    internal static void Apply() {
        try {
            if (!TryGetTimings(out var wait, out var fade)) return;

            origWait ??= wait.Value;
            origFade ??= fade.Value;

            var instant = MapWarpPlugin.InstantMapOpen.Value;
            wait.Value = instant ? 0f : origWait.Value;
            fade.Value = instant ? 0f : origFade.Value;
        } catch (Exception e) {
            Log.Error(e);
        }
    }

    internal static void Restore() {
        if (origWait is not { } w || origFade is not { } f || !TryGetTimings(out var wait, out var fade)) return;

        wait.Value = w;
        fade.Value = f;
    }

    private static bool TryGetTimings(out FsmFloat wait, out FsmFloat fade) {
        wait = fade = null!;

        var cameras = GameCameras.SilentInstance;
        if (!cameras) return false;

        var go = cameras.hudCamera.transform.Find("In-game/Quick Map").gameObject;
        var fsm = PlayMakerFSM.FindFsmOnGameObject(go, "Quick Map");
        wait = FindAction<Wait>(fsm, "Open").time;
        fade = FindAction<FadeNestedFadeGroupV3>(fsm, "Has Map").FadeTime;

        return true;
    }

    private static T FindAction<T>(PlayMakerFSM fsm, string stateName) where T : FsmStateAction =>
        fsm.FsmStates.First(s => s.Name == stateName).Actions.OfType<T>().First();
}

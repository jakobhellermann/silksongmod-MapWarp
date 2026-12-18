using MapWarp.Compat;
using UnityEngine;

namespace MapWarp.Source;

// Past the game's default zoom, quest markers stay at their map position instead of being clamped to the viewport edge
// with an arrow, which would fill the edges.
internal static class QuestMarkerDeclutter {
    // Returns whether the game's own OnGameMapViewPosUpdated should still run.
    internal static bool OnViewPosUpdated(MapMarkerArrow marker) {
        if (marker is not QuestMapMarker) return true;
        var map = MapTeleport.Current;
        if (map == null || map.transform.localScale.x <= GameCompat.SceneMapEndScale) return true;
        if (!marker.gameObject.activeSelf) return false;

        var t = marker.transform;
        var pos = marker.initialPos;
        t.localPosition = new Vector3(pos.x, pos.y, t.localPosition.z);
        var a = marker.arrow;
        if (a != null) a.SetActive(false);
        marker.wasOutsideView = false;
        return false;
    }
}

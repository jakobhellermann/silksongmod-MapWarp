using System;
using MapWarp.Compat;
using UnityEngine;

namespace MapWarp.Source;

// Before GameMap.Update, so a pan moves the map before MapTeleport draws the respawn points.
[DefaultExecutionOrder(-100)]
[RequireComponent(typeof(Camera))]
public class MapNavigation : MonoBehaviour {
    private const float ZoomSpeed = 0.15f;
    private const float MinSize = 1f;
    private const float MaxSize = 30f;
    // Map localScale bounds of the zoomed scene map; the floor is the game's smallest zoom.
    private static readonly float MinScale = GameCompat.SceneMapStartScale;
    private const float MaxScale = 8f;

    // Default orthographic size of the Map and Decorator Camera; the game pans and zooms the GameMap, never them.
    // Recompute with:
    //   rabex --steam-game silksong bundle coremanagers_assets__gamecameras.bundle \
    //     file object "_GameCameras/HudCamera/In-game/Game Map Rendering/Map Camera@Camera" cat | grep "orthographic size"
    internal const float DefaultOrthoSize = 8.710663795471191f;

    private Camera cam = null!;
    private Camera? decoratorCam;
    private bool dragging;
    private Vector3 dragOrigin;
    private Vector3 dragMapLocal;
    private GUIStyle? previewStyle;
    private float prevSize = -1f;

    internal static bool MapOpen;

    private void Awake() {
        cam = GetComponent<Camera>();
        var decoratorGo = GameObject.Find("Decorator Camera");
        decoratorCam = decoratorGo != null ? decoratorGo.GetComponent<Camera>() : null;
        // Also on hot reload with the map open.
        ResetThis();
    }

    private void Update() {
        try {
            MapOpen = cam && cam is { enabled: true, gameObject.activeInHierarchy: true };
            if (!MapOpen) {
                prevSize = -1f;
                return;
            }

            // Zoomed scene map when big enough to pan. Panned instead of the camera, whose default pose the marker code
            // assumes.
            var map = MapTeleport.Current;
            var pannable = map != null && map.CanStartPan() ? map : null;

            HandleDrag(pannable);
            HandleZoom(pannable);
            AnchorZoomToCursor(pannable);
        } catch (Exception e) {
            Log.Error(e);
        }
    }

    private void OnDisable() => MapOpen = false;

    // Room name and teleport target next to the cursor, plus the room's respawn points.
    private void OnGUI() {
        try {
            if (!cam || !cam.enabled || !cam.gameObject.activeInHierarchy) return;
            var room = MapTeleport.PreviewRoom;
            if (string.IsNullOrEmpty(room)) return;

            DrawRespawnPoints();

            previewStyle ??= new GUIStyle(GUI.skin.label) {
                fontSize = 13, fontStyle = FontStyle.Bold, padding = new RectOffset(5, 5, 3, 3), richText = true
            };
            previewStyle.normal.textColor = MapRoomBorders.AreaTint(room);

            var target = MapTeleport.PreviewTarget;
            var content = new GUIContent(string.IsNullOrEmpty(target) ? room : $"{room}\n<size=11>{target}</size>");
            var size = previewStyle.CalcSize(content);
            // Unlike Event.current.mousePosition, not affected by the GUI matrix.
            var mp = Input.mousePosition;
            var rect = new Rect(mp.x - size.x, Screen.height - mp.y - size.y, size.x, size.y);

            var prev = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.65f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = prev;
            GUI.Label(rect, content, previewStyle);
        } catch (Exception e) {
            Log.Error(e);
        }
    }

    // Respawn points of every room under the cursor, stored normalized within the scene.
    private void DrawRespawnPoints() {
        if (!MapWarpPlugin.ShowRespawnPoints.Value) return;

        const float s = 12f;
        var prev = GUI.color;
        GUI.color = Color.white;
        foreach (var (room, b) in MapTeleport.PreviewCandidates) {
            if (b.size.x <= 0f || b.size.y <= 0f) continue;
            var points = RespawnPoints.Get(room);
            if (points == null) continue;
            foreach (var p in points) {
                var world = new Vector3(b.min.x + p.x * b.size.x, b.min.y + p.y * b.size.y, 0f);
                // Letterbox-corrected, see MapUtil.WorldToGui.
                var g = MapUtil.WorldToGui(cam, world);
                GUI.DrawTexture(new Rect(g.x - s / 2f, g.y - s / 2f, s, s), DiamondTexture);
            }
        }

        GUI.color = prev;
    }

    // Diamond marker with a uniform border (a scaled second diamond would bulge at the tips).
    private static Texture2D DiamondTexture => field ??= BuildDiamond(24, borderPx: 3f);

    private static Texture2D BuildDiamond(int size, float borderPx) {
        var fill = new Color(0.55f, 0.82f, 0.78f, 0.95f);
        var border = new Color(0f, 0f, 0f, 0.8f);
        const float sqrt2 = 1.4142136f;

        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
        var c = (size - 1) / 2f;
        var fillR = c - borderPx * sqrt2; // Manhattan radius of the fill; tips reach the texture edge at c.
        var px = new Color[size * size];
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++) {
            // Perpendicular pixels past the fill edge (negative = inside fill).
            var dp = (Mathf.Abs(x - c) + Mathf.Abs(y - c) - fillR) / sqrt2;
            var fillCov = Mathf.Clamp01(0.5f - dp);          // 1 inside fill, AA across ~1px
            var outerCov = Mathf.Clamp01(0.5f - (dp - borderPx)); // fill + border silhouette
            var rgb = Color.Lerp(border, fill, fillCov);
            px[y * size + x] = new Color(rgb.r, rgb.g, rgb.b, outerCov * Mathf.Lerp(border.a, fill.a, fillCov));
        }

        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    // The game locks the cursor when idle, which warps it to the screen centre.
    internal static void KeepCursorEnabled(ref bool enabled) {
        if (MapOpen) enabled = true;
    }

    // Called on every map open.
    internal static void ResetView() {
        var nav = FindFirstObjectByType<MapNavigation>(FindObjectsInactive.Include);
        if (nav != null) nav.ResetThis();
    }

    private void ResetThis() {
        if (!cam) return;
        cam.orthographicSize = DefaultOrthoSize;
        cam.transform.localPosition = Vector3.zero;
        if (decoratorCam != null) {
            decoratorCam.orthographicSize = DefaultOrthoSize;
            decoratorCam.transform.localPosition = Vector3.zero;
        }
    }

    // The map camera renders to a render-scaled texture, so go through viewport coordinates.
    private Vector3 MouseWorldPoint() {
        var mp = Input.mousePosition;
        var viewport = new Vector3(mp.x / Screen.width, mp.y / Screen.height, 0f);
        return cam.ViewportToWorldPoint(viewport);
    }

    private void HandleDrag(GameMap? map) {
        if (Input.GetMouseButtonDown(0)) {
            dragOrigin = MouseWorldPoint();
            if (map != null) dragMapLocal = map.transform.localPosition;
            dragging = true;
        }

        if (!Input.GetMouseButton(0)) {
            dragging = false;
            return;
        }

        if (!dragging) return;
        var current = MouseWorldPoint();

        if (map != null) {
            // Via the game's UpdateMapPosition, absolute from the grab anchor.
            var localDelta = map.transform.parent.InverseTransformVector(current - dragOrigin);
            map.UpdateMapPosition(new Vector2(dragMapLocal.x + localDelta.x, dragMapLocal.y + localDelta.y));
            return;
        }

        var delta = dragOrigin - current;
        cam.transform.position += delta;
        if (decoratorCam) decoratorCam!.transform.position += delta;
    }

    private void HandleZoom(GameMap? map) {
        var scroll = Input.mouseScrollDelta.y;
        if (scroll == 0) return;

        if (map != null) {
            var t = map.transform;
            var cursorWorld = MouseWorldPoint();
            var pivotLocal = t.InverseTransformPoint(cursorWorld);
            var s = Mathf.Clamp(t.localScale.x * (1f + scroll * ZoomSpeed), MinScale, MaxScale);
            t.localScale = new Vector3(s, s, t.localScale.z);
            // Keep the map point under the cursor in place.
            var worldShift = cursorWorld - t.TransformPoint(pivotLocal);
            var localShift = t.parent.InverseTransformVector(worldShift);
            map.UpdateMapPosition(new Vector2(t.localPosition.x + localShift.x, t.localPosition.y + localShift.y));
            return;
        }

        cam.orthographicSize = Mathf.Clamp(cam.orthographicSize * (1f - scroll * ZoomSpeed), MinSize, MaxSize);
    }

    // Wide map only: keep the point under the cursor fixed across any orthographicSize change, ours or the game's
    // zoom smoothing.
    private void AnchorZoomToCursor(GameMap? map) {
        // The zoomed view scales the map; keep the camera at its default pose.
        if (map != null) {
            if (!Mathf.Approximately(cam.orthographicSize, DefaultOrthoSize) ||
                cam.transform.localPosition != Vector3.zero) {
                cam.orthographicSize = DefaultOrthoSize;
                cam.transform.localPosition = Vector3.zero;
                if (decoratorCam != null) {
                    decoratorCam.orthographicSize = DefaultOrthoSize;
                    decoratorCam.transform.localPosition = Vector3.zero;
                }
            }
            prevSize = DefaultOrthoSize;
            return;
        }

        var size = cam.orthographicSize;
        if (decoratorCam) decoratorCam!.orthographicSize = size;

        if (!dragging && prevSize > 0f && !Mathf.Approximately(size, prevSize)) {
            // shift = (worldUnderCursor at prevSize) - (worldUnderCursor at size), same camera position.
            var mp = Input.mousePosition;
            var k = 2f * (prevSize - size);
            var shift = new Vector3(k * (mp.x / Screen.width - 0.5f) * cam.aspect,
                k * (mp.y / Screen.height - 0.5f), 0f);
            cam.transform.position += shift;
            if (decoratorCam) decoratorCam!.transform.position += shift;
        }

        prevSize = size;
    }

    public static void Install() {
        foreach (var old in FindObjectsByType<MapNavigation>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            Destroy(old);
        var camGo = GameObject.Find("Map Camera");
        if (camGo == null) return;
        camGo.AddComponent<MapNavigation>();
    }
}

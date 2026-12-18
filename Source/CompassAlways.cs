using GlobalSettings;

namespace MapWarp.Source;

// Show hornet on map by pretending compass is equipped
internal static class CompassAlways {
    internal static void ForceEquipped(ToolItem tool, ref bool equipped) {
        if (MapWarpPlugin.AlwaysCompass.Value && tool == Gameplay.CompassTool) equipped = true;
    }
}

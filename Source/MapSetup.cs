using System;

namespace MapWarp.Source;

internal static class MapSetup {
    internal static void Setup() {
        try {
            MapRoomBorders.Install();
        } catch (Exception e) {
            Log.Error(e);
        }
        try {
            InstantMapOpen.Apply();
        } catch (Exception e) {
            Log.Error(e);
        }
    }
}

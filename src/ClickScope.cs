using System;
using HarmonyLib;

namespace COM3D2.DoubleFrontHole
{
    /// <summary>
    /// True only while the game runs the handler of a real item click. Ctrl and the
    /// third-slot key count only then: presets, undo, dress codes and scripts call
    /// Maid.SetProp too, and must not be diverted because a key happens to be down.
    /// </summary>
    internal static class ClickScope
    {
        private static int depth;

        public static bool Active
        {
            get { return depth > 0; }
        }

        public static void Enter()
        {
            depth++;
        }

        public static Exception Leave(Exception __exception)
        {
            if (depth > 0)
            {
                depth--;
            }

            return __exception;
        }

        /// <summary>Leaves the scope for the code that follows; hand the result to <see cref="Resume"/>.</summary>
        public static int Suspend()
        {
            var saved = depth;
            depth = 0;
            return saved;
        }

        public static void Resume(int saved)
        {
            depth = saved;
        }

        /// <summary>
        /// PropMyItem is optional and draws its item list with IMGUI: the two list functions
        /// below run the equip calls only from their button clicks (the other equip helpers
        /// are called from them), so wrapping those two covers every click.
        /// </summary>
        public static void PatchPropMyItem(Harmony harmony)
        {
            var type = AccessTools.TypeByName("COM3D2.PropMyItem.Plugin.PropMyItem");
            if (type == null)
            {
                DoubleFrontHolePlugin.Log.LogInfo("PropMyItem is not installed; its item clicks are not covered.");
                return;
            }

            foreach (var name in new[] { "guiSelectedItem", "guiSelectedColorSet" })
            {
                var method = AccessTools.Method(type, name);
                if (method == null)
                {
                    DoubleFrontHolePlugin.Log.LogWarning("PropMyItem." + name + " not found; Ctrl/third-slot clicks in its list will not work.");
                    continue;
                }

                harmony.Patch(method, new HarmonyMethod(typeof(ClickScope), "Enter"), null, null, new HarmonyMethod(typeof(ClickScope), "Leave"), null);
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace COM3D2.DoubleFrontHole
{
    /// <summary>Maid property calls whose first argument is an MPN.</summary>
    [HarmonyPatch]
    internal static class MpnSlotPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(Maid), "SetProp", new[] { typeof(MPN), typeof(string), typeof(int), typeof(bool), typeof(bool) });
            yield return AccessTools.Method(typeof(Maid), "SetProp", new[] { typeof(MPN), typeof(int), typeof(bool) });
            yield return AccessTools.Method(typeof(Maid), "DelProp", new[] { typeof(MPN), typeof(bool) });
            yield return AccessTools.Method(typeof(Maid), "ResetProp", new[] { typeof(MPN), typeof(bool) });
        }

        private static void Prefix(ref MPN __0)
        {
            SlotRouter.Route(ref __0);
        }
    }

    /// <summary>Maid property calls whose first argument is a slot tag such as "accxxx".</summary>
    [HarmonyPatch]
    internal static class TagSlotPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(Maid), "SetProp", new[] { typeof(string), typeof(string), typeof(int), typeof(bool), typeof(bool) });
            yield return AccessTools.Method(typeof(Maid), "SetProp", new[] { typeof(string), typeof(int), typeof(bool) });
            yield return AccessTools.Method(typeof(Maid), "ResetProp", new[] { typeof(string), typeof(bool) });
        }

        private static void Prefix(ref string __0)
        {
            SlotRouter.Route(ref __0);
        }
    }

    /// <summary>
    /// Menu scripts can name their own slot. When a menu is being loaded into
    /// the secondary slot, rewrite that embedded name so it stays there.
    /// </summary>
    [HarmonyPatch(typeof(Menu), "ProcScriptBin", new[] { typeof(Maid), typeof(byte[]), typeof(MaidProp), typeof(bool), typeof(SubProp) })]
    internal static class MenuScriptPatch
    {
        private static void Prefix(ref byte[] cd, MaidProp mp, bool f_bTemp, out int __state)
        {
            // A menu's own SetProp calls (and the sync AllProcProp inside a click) are not clicks.
            __state = ClickScope.Suspend();

            if (ExtraSlot.Loading)
            {
                cd = MenuSlotRewriter.PrimaryToExtra(cd, ExtraSlot.SlotName, ExtraSlot.SlotIndex);
            }
            else if (mp != null && SlotRouter.IsSecondaryTag(mp.name))
            {
                if (MenuSlotRewriter.IsMadeForPrimary(cd))
                {
                    // Same file name rule as Menu.ProcScript.
                    FrontHoleMask.MarkSecondaryItem(f_bTemp ? mp.strTempFileName : mp.strFileName);
                }

                cd = MenuSlotRewriter.PrimaryToSecondary(cd);
            }
            else if (mp != null && SlotRouter.IsPrimaryTag(mp.name))
            {
                cd = MenuSlotRewriter.SecondaryToPrimary(cd);
            }
        }

        private static Exception Finalizer(int __state, Exception __exception)
        {
            ClickScope.Resume(__state);
            return __exception;
        }
    }

    /// <summary>The handlers of real item clicks in the edit screen.</summary>
    [HarmonyPatch]
    internal static class ClickScopePatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(SceneEdit), "ClickCallback");
            // The sub-slot panel's own item buttons; its SetItem is also called by random presets.
            // Looked up by name: older game versions do not have the panel.
            var subSlots = AccessTools.TypeByName("SubSlotEditManager");
            var subSlotClick = subSlots != null ? AccessTools.Method(subSlots, "OnClickItemEvent") : null;
            if (subSlotClick != null)
            {
                yield return subSlotClick;
            }
        }

        private static void Prefix()
        {
            ClickScope.Enter();
        }

        private static Exception Finalizer(Exception __exception)
        {
            return ClickScope.Leave(__exception);
        }
    }

    /// <summary>Applying a preset is not an item click, even when started from one.</summary>
    [HarmonyPatch]
    internal static class PresetScopePatch
    {
        private static MethodBase TargetMethod()
        {
            return typeof(CharacterMgr).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .First(m => m.Name == "PresetSet" && m.GetParameters().Length == 2);
        }

        private static void Prefix(out int __state)
        {
            __state = ClickScope.Suspend();
        }

        private static Exception Finalizer(int __state, Exception __exception)
        {
            ClickScope.Resume(__state);
            return __exception;
        }
    }

    /// <summary>
    /// Clothes that hide the first front-hole slot hide the other two with it, and the
    /// undress buttons do the same. TBody.FixMaskFlag only knows the vanilla slots.
    /// </summary>
    [HarmonyPatch(typeof(TBody), "FixMaskFlag")]
    internal static class FixMaskFlagPatch
    {
        private static void Postfix(TBody __instance)
        {
            try
            {
                FrontHoleMask.Apply(__instance);
            }
            catch (Exception ex)
            {
                ExtraSlot.LogOnce("Could not apply the front-hole mask: " + ex);
            }
        }
    }

    internal static class FrontHoleMask
    {
        // Menu files made for accxxx that were loaded into accvag by this plugin.
        // Items made for accvag itself (yotogi vibes) are not in it and keep the vanilla masking.
        private static readonly HashSet<string> SecondaryItems = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static void MarkSecondaryItem(string file)
        {
            if (!string.IsNullOrEmpty(file))
            {
                SecondaryItems.Add(file);
            }
        }

        public static void Apply(TBody body)
        {
            // FixMaskFlag has just decided this for slot 1, from the undress state and the clothes.
            var slots = body.goSlot;
            if (slots[(int)TBody.SlotID.accXXX].boVisible)
            {
                return;
            }

            if (ExtraSlot.Installed && ExtraSlot.SlotIndex < slots.Count)
            {
                slots[ExtraSlot.SlotIndex].boVisible = false;
            }

            if (IsPluginItem(body.maid, MPN.accvag))
            {
                slots[(int)TBody.SlotID.accVag].boVisible = false;
            }
        }

        // Same file name rule as Menu.ProcScript: the temp name while a temp item is set.
        private static bool IsPluginItem(Maid maid, MPN mpn)
        {
            var prop = maid != null ? maid.GetProp(mpn) : null;
            if (prop == null)
            {
                return false;
            }

            return SecondaryItems.Contains(string.IsNullOrEmpty(prop.strTempFileName) ? prop.strFileName ?? "" : prop.strTempFileName);
        }
    }

    /// <summary>
    /// Third-slot key (default Alt) + click on a front-hole item: equip or remove it in the third
    /// slot instead of changing the primary accxxx property.
    /// </summary>
    [HarmonyPatch(typeof(Maid), "SetProp", new[] { typeof(MPN), typeof(string), typeof(int), typeof(bool), typeof(bool) })]
    internal static class ThirdSlotMpnPatch
    {
        private static bool Prefix(Maid __instance, MPN __0, string __1, bool __3)
        {
            return !(__0 == MPN.accxxx && ThirdSlotSelect.Handle(__instance, __1, __3));
        }
    }

    [HarmonyPatch(typeof(Maid), "SetProp", new[] { typeof(string), typeof(string), typeof(int), typeof(bool), typeof(bool) })]
    internal static class ThirdSlotTagPatch
    {
        private static bool Prefix(Maid __instance, string __0, string __1, bool __3)
        {
            return !(SlotRouter.IsPrimaryTag(__0) && ThirdSlotSelect.Handle(__instance, __1, __3));
        }
    }

    internal static class ThirdSlotSelect
    {
        /// <summary>Returns true when the call was taken over and the original must be skipped.</summary>
        public static bool Handle(Maid maid, string filename, bool temp)
        {
            if (!SlotRouter.ThirdRequested || string.IsNullOrEmpty(filename))
            {
                return false;
            }

            // Temporary (preview) changes are dropped rather than applied to the primary slot.
            if (!temp)
            {
                ExtraSlot.OnSelected(maid, filename);
            }

            return true;
        }
    }

    /// <summary>
    /// Body calls that name a slot directly, or fall back to the menu category
    /// (accxxx) when the menu names none. Only active while the third slot loads.
    /// </summary>
    [HarmonyPatch]
    internal static class ExtraSlotBodyPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(TBody), "AddItem", new[] { typeof(MPN), typeof(string), typeof(string), typeof(string), typeof(string), typeof(bool), typeof(int) });
            yield return AccessTools.Method(typeof(TBody), "DelItem", new[] { typeof(MPN), typeof(string) });
        }

        private static void Prefix(ref string __1)
        {
            ExtraSlot.RedirectSlotName(ref __1);
        }
    }

    /// <summary>
    /// A maskitem line names the slot the item hides, which is the item's own category (accxxx)
    /// as the first argument. Slot 3's item must not hide itself or the other two front-hole slots.
    /// </summary>
    [HarmonyPatch(typeof(TBody), "AddMask", new[] { typeof(string), typeof(string) })]
    internal static class ExtraSlotMaskPatch
    {
        private static bool Prefix(ref string __0, string __1)
        {
            return ExtraSlot.RedirectMask(ref __0, __1);
        }
    }

    /// <summary>The node hide/show menu commands use the menu category as the slot.</summary>
    [HarmonyPatch]
    internal static class ExtraSlotNodePatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(TBody), "SetVisibleNodeSlot", new[] { typeof(string), typeof(bool), typeof(string) });
            yield return AccessTools.Method(typeof(TBody), "SetVisibleNodeSlotParts", new[] { typeof(string), typeof(string), typeof(bool), typeof(string) });
        }

        private static void Prefix(ref string __0)
        {
            ExtraSlot.RedirectSlotName(ref __0);
        }
    }
}

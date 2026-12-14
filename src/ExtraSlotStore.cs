using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using CM3D2.ExternalSaveData.Managed;

namespace COM3D2.DoubleFrontHole
{
    /// <summary>
    /// Per-maid menu file of the extra slot, saved through ExternalSaveData
    /// (an .exsave.xml next to the game save). Without ExternalSaveData the
    /// choice is kept for the current session only.
    /// </summary>
    internal static class ExtraSlotStore
    {
        private const string PluginKey = "COM3D2.DoubleFrontHole";
        private const string PropName = "frontHole3";

        // By character guid: Maid objects are reused for other characters.
        private static readonly Dictionary<string, string> SessionOnly = new Dictionary<string, string>();
        private static bool available = true;

        /// <summary>
        /// Looks up the stored menu file (null when none). Returns false when the answer is
        /// unknown after an unexpected error: the caller must leave the maid alone.
        /// </summary>
        public static bool TryGet(Maid maid, out string value)
        {
            value = null;
            var key = KeyOf(maid);
            if (key != null && SessionOnly.TryGetValue(key, out value))
            {
                return true;
            }

            if (available)
            {
                try
                {
                    value = GetSaved(maid);
                    return true;
                }
                catch (Exception ex)
                {
                    if (!Fail(ex))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        public static void Set(Maid maid, string filename)
        {
            var key = KeyOf(maid);
            if (available)
            {
                try
                {
                    SetSaved(maid, filename);
                    if (key != null)
                    {
                        SessionOnly.Remove(key);
                    }

                    return;
                }
                catch (Exception ex)
                {
                    Fail(ex);
                }
            }

            if (key != null)
            {
                SessionOnly[key] = filename;
            }
        }

        public static void Remove(Maid maid)
        {
            var key = KeyOf(maid);
            if (key != null)
            {
                SessionOnly.Remove(key);
            }

            if (available)
            {
                try
                {
                    RemoveSaved(maid);
                }
                catch (Exception ex)
                {
                    Fail(ex);
                    if (key != null)
                    {
                        // Overrides the entry that could not be removed, or the item would come back.
                        SessionOnly[key] = "";
                    }
                }
            }
        }

        private static string KeyOf(Maid maid)
        {
            return maid != null && maid.status != null ? maid.status.guid : null;
        }

        // Only a missing or unusable ExternalSaveData turns saving off for good. Any other error
        // is logged once and may pass. Returns true when saving is now off.
        private static bool Fail(Exception ex)
        {
            if (ex is FileNotFoundException || ex is FileLoadException || ex is TypeLoadException
                || ex is MissingMethodException || ex is BadImageFormatException)
            {
                available = false;
                DoubleFrontHolePlugin.Log.LogWarning("ExternalSaveData is not usable, the third front-hole accessory will not be saved: " + ex.Message);
                return true;
            }

            ExtraSlot.LogOnce("ExternalSaveData failed for the third front-hole accessory: " + ex);
            return false;
        }

        // ExternalSaveData is referenced only from these methods so a missing
        // assembly fails when they are compiled, inside the callers' try blocks.
        // Contains(maid) has no side effect; Get and Set would add an empty entry
        // for a maid that has none.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string GetSaved(Maid maid)
        {
            return ExSaveData.Contains(maid) ? ExSaveData.Get(maid, PluginKey, PropName, null) : null;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SetSaved(Maid maid, string filename)
        {
            ExSaveData.Set(maid, PluginKey, PropName, filename, true);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RemoveSaved(Maid maid)
        {
            if (ExSaveData.Contains(maid))
            {
                ExSaveData.Remove(maid, PluginKey, PropName);
            }
        }
    }
}

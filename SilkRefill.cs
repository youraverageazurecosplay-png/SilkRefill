using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace SilkRefill
{
    [BepInPlugin("com.youraverageazurecosplay.silkrefill", "SilkRefill", "1.2.0")]
    public class Plugin : BaseUnityPlugin
    {
        private const int Rosaries = 9999;

        // Feature toggles (set from the F9 window)
        internal static bool RefillMasks, RefillSilk, LockRosaries, LockShards, NoOneShot, NoSalt, NoFrost, NoMuck;

        private bool menuOpen;
        private Rect window = new Rect(40, 40, 320, 330);
        private float nextRosaryTime;
        private string status = "";
        private bool prevCursorVisible;
        private CursorLockMode prevLock;

        private void Awake()
        {
            new Harmony("com.youraverageazurecosplay.silkrefill").PatchAll();
            Logger.LogInfo("SilkRefill loaded. F9 opens the menu.");
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F9)) SetMenu(!menuOpen);

            var hero = HeroController.instance;
            var data = PlayerData.instance;
            // Skip menus, loading and death so we don't fight the game
            if (hero == null || data == null || hero.cState.dead || data.health <= 0) return;

            if (RefillMasks && data.health < data.CurrentMaxHealth)
                hero.AddHealth(data.CurrentMaxHealth - data.health);

            if (RefillSilk && data.silk < data.CurrentSilkMax)
                hero.RefillSilkToMax();

            var shardCap = GlobalSettings.Gameplay.GetCurrencyCap(CurrencyType.Shard);
            if (LockShards && data.ShellShards < shardCap)
                data.AddShards(shardCap - data.ShellShards);

            if (LockRosaries && Time.unscaledTime >= nextRosaryTime)
            {
                nextRosaryTime = Time.unscaledTime + 1f;
                if (data.geo < Rosaries) hero.AddGeo(Rosaries - data.geo);
                else if (data.geo > Rosaries) hero.TakeGeo(data.geo - Rosaries);
            }
        }

        private void SetMenu(bool open)
        {
            menuOpen = open;
            if (open)
            {
                prevCursorVisible = Cursor.visible;
                prevLock = Cursor.lockState;
                Cursor.visible = true;
                Cursor.lockState = CursorLockMode.None;
            }
            else
            {
                Cursor.visible = prevCursorVisible;
                Cursor.lockState = prevLock;
            }
        }

        private void LateUpdate()
        {
            // The game re-hides the cursor every frame; keep it visible while the menu is open
            if (menuOpen) { Cursor.visible = true; Cursor.lockState = CursorLockMode.None; }
        }

        private void OnGUI()
        {
            if (!menuOpen) return;
            float s = Mathf.Max(1f, Screen.height / 720f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            window = GUILayout.Window(94021, window, DrawWindow, "SilkRefill  (F9 to close)");
        }

        private void DrawWindow(int id)
        {
            GUILayout.Label("Player");
            RefillMasks = GUILayout.Toggle(RefillMasks, " Auto-refill masks");
            RefillSilk = GUILayout.Toggle(RefillSilk, " Auto-refill silk");
            LockRosaries = GUILayout.Toggle(LockRosaries, " Rosaries locked to 9999");
            LockShards = GUILayout.Toggle(LockShards, " Shell shards kept at cap");
            NoOneShot = GUILayout.Toggle(NoOneShot, " No one-shot (hits can't kill)");

            GUILayout.Space(8);
            GUILayout.Label("Hazard immunity");
            NoSalt = GUILayout.Toggle(NoSalt, " Salt water (instant kill)");
            NoFrost = GUILayout.Toggle(NoFrost, " Frost");
            NoMuck = GUILayout.Toggle(NoMuck, " Muckmaggots");
            GUILayout.Space(4);
            if (GUILayout.Button("Dump hazard symbols"))
                status = DumpSymbols();

            if (!string.IsNullOrEmpty(status)) GUILayout.Label(status);
            GUI.DragWindow();
        }

        // Writes every type/method/field/enum value matching hazard keywords
        // from Assembly-CSharp to BepInEx/hazard-dump.txt.
        private string DumpSymbols()
        {
            string[] keys = { "salt", "frost", "muck", "maggot", "freez", "chill" };
            bool Has(string n) => n != null && keys.Any(k => n.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0);
            const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic |
                BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
            var lines = new List<string>();
            Type[] types;
            try { types = typeof(HeroController).Assembly.GetTypes(); }
            catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
            foreach (var t in types)
            {
                try
                {
                    if (Has(t.Name)) lines.Add("TYPE   " + t.FullName);
                    foreach (var m in t.GetMethods(all)) if (Has(m.Name)) lines.Add("METHOD " + t.FullName + "::" + m.Name);
                    foreach (var f in t.GetFields(all)) if (Has(f.Name)) lines.Add("FIELD  " + t.FullName + "::" + f.Name + " : " + f.FieldType.Name);
                    foreach (var p in t.GetProperties(all)) if (Has(p.Name)) lines.Add("PROP   " + t.FullName + "::" + p.Name);
                    if (t.IsEnum) foreach (var n in Enum.GetNames(t)) if (Has(n)) lines.Add("ENUM   " + t.FullName + "." + n);
                }
                catch { }
            }
            try
            {
                var path = Path.Combine(Paths.BepInExRootPath, "hazard-dump.txt");
                File.WriteAllLines(path, lines);
                Logger.LogInfo("Wrote " + lines.Count + " entries to " + path);
                return "Wrote " + lines.Count + " entries to\nBepInEx/hazard-dump.txt";
            }
            catch (Exception e) { return "Dump failed: " + e.Message; }
        }
    }

    // Makes every hit non-lethal while enabled, so multi-mask damage can't kill
    // you before the refill in Update runs. (Does not stop hazard instant-kills.)
    [HarmonyPatch(typeof(PlayerData), "TakeHealth")]
    internal static class NoOneShotPatch
    {
        private static void Prefix(PlayerData __instance, ref int amount)
        {
            if (!Plugin.NoOneShot) return;
            if (amount >= __instance.health)
                amount = Math.Max(0, __instance.health - 1);
        }
    }

    // ---- Hazard immunity (targets confirmed against Assembly-CSharp) ----

    [HarmonyPatch]
    internal static class NoSaltPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            var method = AccessTools.Method(typeof(HeroController), "TickSaltEffect");
            if (method != null) yield return method;
        }

        private static bool Prefix(HeroController __instance)
        {
            if (!Plugin.NoSalt) return true;
            var state = __instance.cState;
            foreach (var fieldName in new[] { "inSaltWater", "isSalted" })
            {
                var field = AccessTools.Field(state.GetType(), fieldName);
                if (field != null) field.SetValue(state, false);
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(HeroController), "TickFrostEffect")]
    internal static class NoFrostPatch
    {
        private static bool Prefix(HeroController __instance)
        {
            if (!Plugin.NoFrost) return true;
            var t = Traverse.Create(__instance);
            t.Field("frostAmount").SetValue(0f);
            t.Field("frostDamageTimer").SetValue(0f);
            __instance.cState.isFrosted = false;
            __instance.cState.inFrostRegion = false;
            StatusVignette.SetFrostVignetteAmount(0f);
            return false;
        }
    }

    [HarmonyPatch(typeof(HeroController), "SetIsMaggoted")]
    internal static class NoMuckPatch
    {
        private static void Prefix(ref bool value)
        {
            if (Plugin.NoMuck) value = false;
        }
    }
}

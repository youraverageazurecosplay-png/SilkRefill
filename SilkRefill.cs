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
    [BepInPlugin("com.youraverageazurecosplay.silkrefill", "SilkRefill", "1.3.1")]
    public class Plugin : BaseUnityPlugin
    {
        private const int Rosaries = 9999;

        // Feature toggles (set from the F9 window)
        internal static bool RefillMasks, RefillSilk, LockRosaries, LockShards, NoOneShot, NoSalt, NoFrost, NoMuck, NoClip, ShowHitboxes, InfTools, EquipAnywhere;

        private bool menuOpen;
        private Rect window = new Rect(40, 40, 330, 470);
        private float nextRosaryTime;
        private bool noclipOn, hitboxApplied, equipApplied;
        private float savedGravity = 1f, nextToolTime;
        private string status = "";
        private bool prevCursorVisible;
        private CursorLockMode prevLock;

        private void Awake()
        {
            var h = new Harmony("com.youraverageazurecosplay.silkrefill");
            TryPatch(h, typeof(PlayerData), "TakeHealth", nameof(Hooks.OneShotPrefix));
            TryPatch(h, typeof(HeroController), "TickSaltEffect", nameof(Hooks.SaltPrefix));
            TryPatch(h, typeof(HeroController), "TickFrostEffect", nameof(Hooks.FrostPrefix));
            TryPatch(h, typeof(HeroController), "SetIsMaggoted", nameof(Hooks.MuckPrefix));
            Logger.LogInfo("SilkRefill loaded. F9 opens the menu.");
        }

        // Each patch is applied on its own; if one can't attach it is skipped and logged,
        // and never takes the game down with it.
        private void TryPatch(Harmony h, Type type, string method, string prefix)
        {
            try
            {
                var orig = AccessTools.Method(type, method);
                if (orig == null) { Logger.LogWarning("Skipped patch, method not found: " + type.Name + "." + method); return; }
                var pre = typeof(Hooks).GetMethod(prefix, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                h.Patch(orig, prefix: new HarmonyMethod(pre));
            }
            catch (Exception e) { Logger.LogWarning("Patch failed for " + type.Name + "." + method + ": " + e.Message); }
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F9)) SetMenu(!menuOpen);
            ApplyHitboxes();
            ApplyEquipAnywhere();

            var hero = HeroController.instance;
            var data = PlayerData.instance;
            // Skip menus, loading and death so we don't fight the game
            if (hero == null || data == null || hero.cState.dead || data.health <= 0) return;

            try { TickNoclip(hero); } catch (Exception e) { NoClip = false; Logger.LogWarning("Noclip disabled: " + e.Message); }

            if (InfTools && Time.unscaledTime >= nextToolTime)
            {
                nextToolTime = Time.unscaledTime + 0.25f;
                try
                {
                    foreach (var tool in ToolItemManager.GetUnlockedTools().ToList())
                    {
                        int max = ToolItemManager.GetToolStorageAmount(tool);
                        int left = tool.SavedData.AmountLeft;
                        if (left < max) tool.CollectFree(max - left);
                    }
                }
                catch (Exception e) { InfTools = false; Logger.LogWarning("Infinite tools disabled: " + e.Message); }
            }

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

        // Uses the game's own built-in collider drawer (DebugDrawColliderRuntime).
        private void ApplyHitboxes()
        {
            if (ShowHitboxes == hitboxApplied) return;
            hitboxApplied = ShowHitboxes;
            try
            {
                typeof(HeroController).Assembly.GetType("DebugDrawColliderRuntime")
                    ?.GetProperty("IsShowing", BindingFlags.Public | BindingFlags.Static)
                    ?.SetValue(null, ShowHitboxes, null);
            }
            catch (Exception e) { Logger.LogWarning("Hitboxes failed: " + e.Message); }
        }

        // The game has its own flag for this (CheatManager.CanChangeEquipsAnywhere);
        // the inventory checks it whenever you're not at a bench.
        private void ApplyEquipAnywhere()
        {
            if (EquipAnywhere == equipApplied) return;
            equipApplied = EquipAnywhere;
            try
            {
                typeof(HeroController).Assembly.GetType("CheatManager")
                    ?.GetProperty("CanChangeEquipsAnywhere", BindingFlags.Public | BindingFlags.Static)
                    ?.SetValue(null, EquipAnywhere, null);
            }
            catch (Exception e) { Logger.LogWarning("Equip anywhere failed: " + e.Message); }
        }

        // Arrow keys / WASD to fly, hold Shift to go faster.
        private void TickNoclip(HeroController hero)
        {
            var t = Traverse.Create(hero);
            var rb = t.Field("rb2d").GetValue<Rigidbody2D>();
            var col = t.Field("col2d").GetValue<Collider2D>();
            if (rb == null || col == null) return;

            if (NoClip)
            {
                if (!noclipOn) { noclipOn = true; savedGravity = rb.gravityScale; }
                col.enabled = false;
                rb.gravityScale = 0f;
                rb.velocity = Vector2.zero;

                var d = Vector2.zero;
                if (Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.A)) d.x -= 1f;
                if (Input.GetKey(KeyCode.RightArrow) || Input.GetKey(KeyCode.D)) d.x += 1f;
                if (Input.GetKey(KeyCode.UpArrow) || Input.GetKey(KeyCode.W)) d.y += 1f;
                if (Input.GetKey(KeyCode.DownArrow) || Input.GetKey(KeyCode.S)) d.y -= 1f;
                float speed = Input.GetKey(KeyCode.LeftShift) ? 30f : 12f;
                hero.transform.position += (Vector3)(d.normalized * speed * Time.deltaTime);
            }
            else if (noclipOn)
            {
                noclipOn = false;
                col.enabled = true;
                rb.gravityScale = savedGravity;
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
            GUILayout.Space(8);
            GUILayout.Label("Extras");
            NoClip = GUILayout.Toggle(NoClip, " Noclip (arrows/WASD, Shift = fast)");
            ShowHitboxes = GUILayout.Toggle(ShowHitboxes, " Show hitboxes");
            InfTools = GUILayout.Toggle(InfTools, " Infinite tools");
            EquipAnywhere = GUILayout.Toggle(EquipAnywhere, " Change crest/tools anywhere");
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

    // All hazard hooks use reflection for game members that changed between game
    // versions, and swallow every exception (returning true = run the original).
    internal static class Hooks
    {
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        private static void SetField(object o, string name, object value)
        {
            var f = o.GetType().GetField(name, Any);
            if (f != null) f.SetValue(o, value);
        }

        public static void OneShotPrefix(PlayerData __instance, ref int amount)
        {
            try
            {
                if (!Plugin.NoOneShot) return;
                if (amount >= __instance.health)
                    amount = Math.Max(0, __instance.health - 1);
            }
            catch { }
        }

        public static bool SaltPrefix(HeroController __instance)
        {
            try
            {
                if (!Plugin.NoSalt) return true;
                __instance.GetType().GetMethod("ResetSaltEffect", Any)?.Invoke(__instance, null);
                var cs = __instance.cState;
                SetField(cs, "inSaltWater", false);
                SetField(cs, "isSalted", false);
                return false;
            }
            catch { return true; }
        }

        public static bool FrostPrefix(HeroController __instance)
        {
            try
            {
                if (!Plugin.NoFrost) return true;
                SetField(__instance, "frostAmount", 0f);
                SetField(__instance, "frostDamageTimer", 0f);
                var cs = __instance.cState;
                SetField(cs, "isFrosted", false);
                SetField(cs, "inFrostRegion", false);
                ClearFrostVignette();
                return false;
            }
            catch { return true; }
        }

        public static void MuckPrefix(ref bool value)
        {
            if (Plugin.NoMuck) value = false;
        }

        private static MethodInfo vignetteMethod;
        private static object vignetteEnum;
        private static bool vignetteResolved;

        private static void ClearFrostVignette()
        {
            if (!vignetteResolved)
            {
                vignetteResolved = true;
                try
                {
                    var sv = typeof(HeroController).Assembly.GetType("StatusVignette");
                    vignetteMethod = sv?.GetMethod("SetManualVignetteAmount", Any);
                    if (vignetteMethod != null)
                        vignetteEnum = Enum.Parse(vignetteMethod.GetParameters()[1].ParameterType, "Frost");
                    else
                        vignetteMethod = sv?.GetMethod("SetFrostVignetteAmount", Any);
                }
                catch { vignetteMethod = null; }
            }
            if (vignetteMethod == null) return;
            try
            {
                if (vignetteEnum != null) vignetteMethod.Invoke(null, new object[] { 0f, vignetteEnum });
                else vignetteMethod.Invoke(null, new object[] { 0f });
            }
            catch { }
        }
    }
}

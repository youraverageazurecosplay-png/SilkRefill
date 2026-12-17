using BepInEx;
using UnityEngine;

namespace SilkRefill
{
    [BepInPlugin("com.youraverageazurecosplay.silkrefill", "SilkRefill", "1.0.0")]
    public class Plugin : BaseUnityPlugin
    {
        private const int Rosaries = 9999;
        private bool active;
        private float nextRosaryTime;

        private void Awake() => Logger.LogInfo("SilkRefill loaded. Press F9 to toggle.");

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F9))
            {
                active = !active;
                nextRosaryTime = 0f;
                Logger.LogInfo("SilkRefill " + (active ? "ON" : "OFF"));
            }
            if (!active) return;

            var hero = HeroController.instance;
            var data = PlayerData.instance;
            // Skip menus, loading and death so we don't fight the game
            if (hero == null || data == null || hero.cState.dead || data.health <= 0) return;

            if (data.health < data.CurrentMaxHealth)
                hero.AddHealth(data.CurrentMaxHealth - data.health);

            if (data.silk < data.CurrentSilkMax)
                hero.RefillSilkToMax();

            if (Time.unscaledTime >= nextRosaryTime)
            {
                nextRosaryTime = Time.unscaledTime + 1f;
                if (data.geo < Rosaries) hero.AddGeo(Rosaries - data.geo);
                else if (data.geo > Rosaries) hero.TakeGeo(data.geo - Rosaries);
            }
        }
    }
}

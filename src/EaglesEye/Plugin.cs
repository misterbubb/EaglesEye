// src/EaglesEye/Plugin.cs
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using Zorro.Settings;

namespace MrBub.EaglesEye
{
    [BepInPlugin(GUID, ModName, Version)]
    public class EaglesEyePlugin : BaseUnityPlugin
    {
        public const string GUID = "mrbub.eagleseye";
        public const string ModName = "EaglesEye";
        public const string Version = "3.0.1";

        private readonly Harmony _harmony = new Harmony(GUID);

        private void Awake()
        {
            Logger.LogInfo("EaglesEye: Initializing...");
            EaglesEyeFovPatch.Initialize(Config, Logger);
            _harmony.PatchAll();
            Logger.LogInfo("EaglesEye: Loaded successfully.");
        }

        private void OnDestroy()
        {
            _harmony.UnpatchSelf();
            Logger.LogInfo("EaglesEye: Unloaded.");
        }
    }

    [HarmonyPatch(typeof(MainCameraMovement), "GetFov")]
    public class EaglesEyeFovPatch
    {
        // internal state
        private static float currentFov;
        private static float targetZoomFov;
        private static bool isZooming;
        private static bool initialized;

        // config / logger
        private static ConfigEntry<float> minZoomFov = null!;
        private static ConfigEntry<float> scrollSpeed = null!;
        private static ConfigEntry<KeyCode> holdKey = null!;
        private static ConfigEntry<bool> showOverlay = null!;
        private static ManualLogSource Logger = null!;

        /// <summary>
        /// Call from plugin Awake to initialize config + logger
        /// </summary>
        public static void Initialize(ConfigFile config, ManualLogSource logger)
        {
            Logger = logger;
            minZoomFov = config.Bind("Zoom", "MinZoomFOV", 10f, "Minimum FOV when fully zoomed in.");
            scrollSpeed = config.Bind("Zoom", "ScrollSpeed", 2f, "How fast to zoom with scroll wheel.");
            holdKey = config.Bind("Zoom", "HoldKey", KeyCode.C, "Key to hold for zoom.");
            showOverlay = config.Bind("Zoom", "ShowBinocularOverlay", true, "Show binocular overlay while zooming.");
        }

        /// <summary>
        /// Harmony prefix for MainCameraMovement.GetFov — returns false to replace original.
        /// Matches game's behavior: uses Lerp with Time.deltaTime * 5f for smooth transitions.
        /// </summary>
        private static bool Prefix(ref float __result, MainCameraMovement __instance)
        {
            // Safety check for settings
            if (minZoomFov == null || scrollSpeed == null || holdKey == null || showOverlay == null)
            {
                Logger?.LogWarning("EaglesEye: Config not initialized, using default FOV behavior.");
                return true; // Use original method
            }

            // Get the game's FovSetting (matching game's implementation)
            if (GameHandler.Instance == null)
            {
                return true; // Use original method if game isn't ready
            }

            FovSetting setting = GameHandler.Instance.SettingsHandler.GetSetting<FovSetting>();
            if (setting == null)
            {
                Logger?.LogError("EaglesEye: Could not find FovSetting! Using fallback FOV 70.");
                __result = 70f;
                return false;
            }

            float baseFov = ((FloatSetting)setting).Value;
            
            // Match game's FOV validation
            if (baseFov < 60f)
            {
                baseFov = 70f;
            }

            // Early return if no character (matching game's behavior)
            if (Character.localCharacter == null)
            {
                __result = baseFov;
                return false;
            }

            // Get extra FOV setting for climbing (matching game's implementation)
            ExtraFovSetting extraFovSetting = GameHandler.Instance.SettingsHandler.GetSetting<ExtraFovSetting>();
            float extraFov = (Character.localCharacter.data.isClimbing && extraFovSetting != null) 
                ? extraFovSetting.Value 
                : 0f;
            
            float targetFov = baseFov + extraFov;

            // Initialize currentFov on first run (matching game's Start method behavior)
            if (!initialized)
            {
                currentFov = targetFov;
                initialized = true;
            }

            // Zoom behavior
            if (Input.GetKey(holdKey.Value) && !GUIManager.instance.windowBlockingInput)
            {
                if (!isZooming)
                {
                    targetZoomFov = targetFov / 3f;
                    isZooming = true;
                }

                // Scroll wheel adjustment
                targetZoomFov -= Input.mouseScrollDelta.y * scrollSpeed.Value;
                targetZoomFov = Mathf.Clamp(targetZoomFov, minZoomFov.Value, targetFov);
                
                // Smooth zoom using game's lerp speed (Time.deltaTime * 5f)
                currentFov = Mathf.Lerp(currentFov, targetZoomFov, Time.deltaTime * 5f);

                // Show binocular overlay
                if (showOverlay.Value && GUIManager.instance != null)
                {
                    GUIManager.instance.EnableBinocularOverlay();
                }
            }
            else
            {
                if (isZooming)
                {
                    isZooming = false;
                }

                // Smooth return to normal FOV using game's lerp speed
                currentFov = Mathf.Lerp(currentFov, targetFov, Time.deltaTime * 5f);
            }

            __result = currentFov;
            return false; // skip original GetFov
        }
    }
}

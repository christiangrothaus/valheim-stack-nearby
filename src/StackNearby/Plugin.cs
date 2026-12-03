using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace StackNearby
{
    [BepInPlugin(Guid, Name, Version)]
    [BepInProcess("valheim.exe")]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "com.cgrothaus.stacknearby";
        public const string Name = "Stack Nearby";
        public const string Version = "1.1.1";

        internal static Plugin Instance;

        internal static ConfigEntry<KeyboardShortcut> StackHotkey;
        internal static ConfigEntry<KeyboardShortcut> KeepToggleKey;
        internal static ConfigEntry<bool> HotkeysRequireNoOtherKeys;
        internal static ConfigEntry<float> Radius;
        internal static ConfigEntry<bool> IncludeCarts;
        internal static ConfigEntry<bool> IncludeShips;
        internal static ConfigEntry<bool> SkipHotbar;
        internal static ConfigEntry<bool> SkipEquipped;
        internal static ConfigEntry<bool> ApplyKeepToVanillaStack;
        internal static ConfigEntry<bool> ShowKeepMarker;
        internal static ConfigEntry<string> KeepItemList;
        internal static ConfigEntry<bool> ShowDepositParticles;

        private Harmony _harmony;
        private float _lastRun = -10f;
        private const float Cooldown = 1f;

        private void Awake()
        {
            Instance = this;

            StackHotkey = Config.Bind("Hotkeys", "StackNearbyKey", new KeyboardShortcut(KeyCode.H),
                "Press to stack your items into all nearby chests that already contain those items.");
            KeepToggleKey = Config.Bind("Hotkeys", "ToggleKeepKey", new KeyboardShortcut(KeyCode.Mouse2),
                "While hovering an item in your inventory, press to toggle whether that item type is kept (never deposited).");
            HotkeysRequireNoOtherKeys = Config.Bind("Hotkeys", "RequireNoOtherKeys", false,
                "If true, the hotkeys only work when no other keys are held (e.g. not while moving with WASD). " +
                "If false, they work while other keys are held; only the hotkey and its own modifiers are checked.");

            Radius = Config.Bind("General", "Radius", 10f,
                new ConfigDescription("Radius in meters around the player to search for chests.",
                    new AcceptableValueRange<float>(1f, 30f)));
            IncludeCarts = Config.Bind("General", "IncludeCarts", true, "Also stack into carts.");
            IncludeShips = Config.Bind("General", "IncludeShips", false, "Also stack into ship storage.");
            SkipHotbar = Config.Bind("General", "SkipHotbar", true,
                "Never deposit items sitting in your hotbar (top inventory row) when stacking nearby.");
            SkipEquipped = Config.Bind("General", "SkipEquipped", true,
                "Never deposit items you have equipped (weapons, armor, tools, ammo) when stacking nearby. " +
                "If disabled, equipped items are unequipped and deposited like anything else.");
            ApplyKeepToVanillaStack =Config.Bind("General", "ApplyKeepToVanillaStack", true,
                "Also respect the keep list when using the game's own 'Place stacks' on a single open chest.");
            ShowKeepMarker = Config.Bind("General", "ShowKeepMarker", true,
                "Show a marker on kept items in your inventory.");
            KeepItemList = Config.Bind("General", "KeepItems", "",
                "Comma-separated item prefab names that are never deposited. Toggle in-game with the ToggleKeepKey.");

            ShowDepositParticles = Config.Bind("General", "ShowDepositParticles", true,
                "When stacking nearby, show an orange particle stream from you to each chest that received items. " +
                "The more items a chest received, the thicker the stream.");

            KeepItems.Init(KeepItemList);

            _harmony = new Harmony(Guid);
            _harmony.PatchAll(typeof(Plugin).Assembly);
            Logger.LogInfo($"{Name} {Version} loaded");
        }

        private void OnDestroy()
        {
            _harmony?.UnpatchSelf();
        }

        private void Update()
        {
            NearbyStacker.Tick();

            Player player = Player.m_localPlayer;
            if (player == null || player.IsDead() || player.IsTeleporting())
                return;
            if (!IsHotkeyDown(StackHotkey.Value))
                return;
            if (IsTyping())
                return;
            if (Time.time - _lastRun < Cooldown)
                return;

            _lastRun = Time.time;
            NearbyStacker.Run(player);
        }

        /// <summary>
        /// True on the frame the shortcut's main key is pressed. BepInEx's KeyboardShortcut.IsDown() also
        /// requires that no other key is held, which blocks the hotkey while moving; that strict check is
        /// only used when RequireNoOtherKeys is enabled.
        /// </summary>
        internal static bool IsHotkeyDown(KeyboardShortcut shortcut)
        {
            if (HotkeysRequireNoOtherKeys.Value)
                return shortcut.IsDown();

            if (shortcut.MainKey == KeyCode.None || !UnityInput.Current.GetKeyDown(shortcut.MainKey))
                return false;
            foreach (KeyCode modifier in shortcut.Modifiers)
            {
                if (!UnityInput.Current.GetKey(modifier))
                    return false;
            }
            return true;
        }

        private static bool IsTyping()
        {
            if (Chat.instance != null && Chat.instance.HasFocus()) return true;
            if (Console.IsVisible()) return true;
            if (TextInput.IsVisible()) return true;
            if (Menu.IsVisible()) return true;
            if (Minimap.IsOpen()) return true;
            if (StoreGui.IsVisible()) return true;
            return false;
        }

        internal static void Log(string msg) => Instance?.Logger.LogDebug(msg);
        internal static void LogInfo(string msg) => Instance?.Logger.LogInfo(msg);
        internal static void LogWarning(string msg) => Instance?.Logger.LogWarning(msg);
    }
}

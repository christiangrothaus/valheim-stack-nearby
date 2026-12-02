using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace StackNearby
{
    /// <summary>Item types the player never wants deposited. Persisted in the BepInEx config.</summary>
    internal static class KeepItems
    {
        private static readonly HashSet<string> Kept = new HashSet<string>();
        private static ConfigEntry<string> _entry;
        private static bool _saving;

        internal static bool Any => Kept.Count > 0;

        internal static void Init(ConfigEntry<string> entry)
        {
            _entry = entry;
            Reload();
            entry.SettingChanged += (_, __) => { if (!_saving) Reload(); };
        }

        private static void Reload()
        {
            Kept.Clear();
            foreach (string s in (_entry.Value ?? "").Split(','))
            {
                string name = s.Trim();
                if (name.Length > 0)
                    Kept.Add(name);
            }
        }

        internal static string KeyOf(ItemDrop.ItemData item) =>
            item.m_dropPrefab != null ? item.m_dropPrefab.name : item.m_shared.m_name;

        internal static bool IsKept(ItemDrop.ItemData item) => Kept.Count > 0 && Kept.Contains(KeyOf(item));

        internal static bool Toggle(ItemDrop.ItemData item)
        {
            string key = KeyOf(item);
            bool nowKept = !Kept.Remove(key);
            if (nowKept)
                Kept.Add(key);

            _saving = true;
            try
            {
                _entry.Value = string.Join(",", Kept.OrderBy(k => k));
                _entry.ConfigFile.Save();
            }
            finally
            {
                _saving = false;
            }
            return nowKept;
        }
    }

    [HarmonyPatch(typeof(InventoryGui), nameof(InventoryGui.Update))]
    internal static class KeepTogglePatch
    {
        private static void Postfix(InventoryGui __instance)
        {
            if (!InventoryGui.IsVisible() || !Plugin.IsHotkeyDown(Plugin.KeepToggleKey.Value))
                return;

            InventoryGrid grid = __instance.m_playerGrid;
            if (grid == null || grid.m_inventory == null)
                return;
            InventoryElement element = grid.GetHoveredElement();
            if (element == null)
                return;
            ItemDrop.ItemData item = grid.m_inventory.GetItemAt(element.Position.x, element.Position.y);
            if (item == null)
                return;

            bool kept = KeepItems.Toggle(item);
            string name = Localization.instance.Localize(item.m_shared.m_name);
            Player.m_localPlayer?.Message(MessageHud.MessageType.Center,
                kept ? $"Keeping {name} (won't be stacked)" : $"{name} will be stacked again");
        }
    }

    [HarmonyPatch(typeof(InventoryGrid), nameof(InventoryGrid.UpdateGui))]
    internal static class KeepMarkerPatch
    {
        private const string MarkerName = "StackNearby_KeepMarker";
        private static readonly Color MarkerColor = new Color(1f, 0.55f, 0.1f, 0.95f);
        private const float Thickness = 2f;
        private const float Inset = 2f;

        private static readonly ConditionalWeakTable<InventoryElement, GameObject> Markers =
            new ConditionalWeakTable<InventoryElement, GameObject>();

        private static void Postfix(InventoryGrid __instance)
        {
            if (InventoryGui.instance == null || __instance != InventoryGui.instance.m_playerGrid)
                return;
            Inventory inv = __instance.m_inventory;
            if (inv == null)
                return;

            bool show = Plugin.ShowKeepMarker.Value;
            foreach (InventoryElement el in __instance.m_elements)
            {
                if (el == null)
                    continue;
                bool keep = false;
                if (show && el.m_used)
                {
                    ItemDrop.ItemData item = inv.GetItemAt(el.Position.x, el.Position.y);
                    keep = item != null && KeepItems.IsKept(item);
                }

                GameObject marker = GetMarker(el, create: keep);
                if (marker != null && marker.activeSelf != keep)
                    marker.SetActive(keep);
            }
        }

        private static GameObject GetMarker(InventoryElement el, bool create)
        {
            if (Markers.TryGetValue(el, out GameObject existing) && existing != null)
                return existing;
            if (!create)
                return null;

            // A transparent frame (four thin edges) stretched over the slot, so the icon stays visible.
            var root = new GameObject(MarkerName, typeof(RectTransform));
            var rt = (RectTransform)root.transform;
            rt.SetParent(el.transform, worldPositionStays: false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(Inset, Inset);
            rt.offsetMax = new Vector2(-Inset, -Inset);
            rt.SetAsLastSibling();

            AddEdge(rt, "Top", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, Thickness));
            AddEdge(rt, "Bottom", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, Thickness));
            AddEdge(rt, "Left", new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(Thickness, 0f));
            AddEdge(rt, "Right", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(Thickness, 0f));

            root.SetActive(false);
            Markers.Remove(el);
            Markers.Add(el, root);
            return root;
        }

        private static void AddEdge(RectTransform parent, string name, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 pivot, Vector2 sizeDelta)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, worldPositionStays: false);
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.sizeDelta = sizeDelta;
            rt.anchoredPosition = Vector2.zero;

            var img = go.GetComponent<Image>();
            img.color = MarkerColor;     // no sprite -> solid colour edge
            img.raycastTarget = false;   // never block clicks/drag on the slot
        }
    }
}

using System.Collections.Generic;
using HarmonyLib;

namespace StackNearby
{
    internal static class StackFilter
    {
        internal static bool IsEligible(ItemDrop.ItemData item, Player player, bool nearbyRun)
        {
            // Vanilla never stacks equipped items; for nearby runs this is configurable.
            if (player.IsItemEquiped(item) && (!nearbyRun || Plugin.SkipEquipped.Value))
                return false;
            if (KeepItems.IsKept(item))
                return false;
            if (nearbyRun && Plugin.SkipHotbar.Value && item.m_gridPos.y == 0)
                return false;
            return true;
        }

        /// <summary>
        /// Mirrors vanilla Inventory.StackAll (only stacks items whose name already exists in the target,
        /// skips equipped items) but additionally honours the keep list / hotbar setting.
        /// </summary>
        internal static int StackAll(Inventory target, Inventory from, bool nearbyRun, bool message)
        {
            Player player = Player.m_localPlayer;
            int before = target.CountItems(null);

            foreach (ItemDrop.ItemData item in new List<ItemDrop.ItemData>(from.GetAllItems()))
            {
                if (!target.ContainsItemByName(item.m_shared.m_name))
                    continue;
                if (!IsEligible(item, player, nearbyRun))
                    continue;
                bool wasEquipped = player.IsItemEquiped(item);
                if (wasEquipped)
                    player.UnequipItem(item, triggerEquipEffects: false);

                if (target.AddItem(item))
                    from.RemoveItem(item);
                else if (wasEquipped && from.ContainsItem(item))
                    player.EquipItem(item, triggerEquipEffects: false); // didn't fit (or only partly): re-equip the rest
            }

            int moved = target.CountItems(null) - before;
            if (message)
            {
                player.Message(MessageHud.MessageType.Center,
                    moved > 0 ? "$msg_stackall " + moved : "$msg_stackall_none");
            }

            target.Changed();
            from.Changed();
            Game.instance.IncrementPlayerStat(PlayerStatType.PlaceStacks);
            return moved;
        }
    }

    /// <summary>Handle the owner's reply for chests that are part of a nearby-stack run.</summary>
    [HarmonyPatch(typeof(Container), nameof(Container.RPC_StackResponse))]
    internal static class StackResponsePatch
    {
        private static bool Prefix(Container __instance, bool granted)
        {
            if (!NearbyStacker.Pending.Remove(__instance))
                return true; // not ours -> vanilla behaviour

            Player player = Player.m_localPlayer;
            if (player == null)
                return false;

            int moved = 0;
            if (granted)
            {
                // Ownership was just handed to us; make sure we work on the latest chest contents.
                __instance.Load();
                moved = StackFilter.StackAll(__instance.GetInventory(), player.GetInventory(), nearbyRun: true, message: false);
            }
            NearbyStacker.Report(__instance, granted, moved);
            return false; // skip vanilla (it would show a per-chest message)
        }
    }

    /// <summary>Make the game's own single-chest "place stacks" respect the keep list.</summary>
    [HarmonyPatch(typeof(Inventory), nameof(Inventory.StackAll))]
    internal static class VanillaStackAllPatch
    {
        private static bool Prefix(Inventory __instance, Inventory fromInventory, bool message, ref int __result)
        {
            if (!Plugin.ApplyKeepToVanillaStack.Value || !KeepItems.Any)
                return true;
            Player player = Player.m_localPlayer;
            if (player == null || fromInventory != player.GetInventory())
                return true;

            __result = StackFilter.StackAll(__instance, fromInventory, nearbyRun: false, message: message);
            return false;
        }
    }
}

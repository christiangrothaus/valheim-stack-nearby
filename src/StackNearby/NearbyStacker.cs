using System.Collections.Generic;
using UnityEngine;

namespace StackNearby
{
    internal static class NearbyStacker
    {
        /// <summary>Chests we sent a stack request to and are awaiting RPC_StackResponse from.</summary>
        internal static readonly HashSet<Container> Pending = new HashSet<Container>();

        private const float ResponseTimeout = 3f;

        private static bool _running;
        private static float _deadline;
        private static int _totalMoved;
        private static int _chestsFilled;
        private static int _denied;

        internal static void Run(Player player)
        {
            if (_running)
                return;

            ContainerRegistry.Prune();
            Inventory playerInv = player.GetInventory();

            var eligibleNames = new HashSet<string>();
            foreach (ItemDrop.ItemData item in playerInv.GetAllItems())
            {
                if (StackFilter.IsEligible(item, player, nearbyRun: true))
                    eligibleNames.Add(item.m_shared.m_name);
            }

            if (eligibleNames.Count == 0)
            {
                player.Message(MessageHud.MessageType.Center, "Nothing to stack");
                return;
            }

            long playerId = Game.instance.GetPlayerProfile().GetPlayerID();
            Vector3 origin = player.transform.position;
            float radius = Plugin.Radius.Value;
            float radiusSqr = radius * radius;

            Pending.Clear();
            foreach (Container c in ContainerRegistry.All)
            {
                if (!IsCandidate(c, origin, radiusSqr, playerId))
                    continue;
                if (!ContainsAny(c.GetInventory(), eligibleNames))
                    continue;

                Pending.Add(c);
            }

            if (Pending.Count == 0)
            {
                player.Message(MessageHud.MessageType.Center, "No nearby chests to stack into");
                return;
            }

            _running = true;
            _deadline = Time.time + ResponseTimeout;
            _totalMoved = 0;
            _chestsFilled = 0;
            _denied = 0;

            int requested = Pending.Count;
            // Copy: responses for chests we already own arrive synchronously and mutate Pending.
            foreach (Container c in new List<Container>(Pending))
                c.StackAll(); // vanilla request -> owner hands us ownership -> RPC_StackResponse

            Plugin.Log($"Requested stacking into {requested} chest(s)");
            Tick();
        }

        /// <summary>Called from RPC_StackResponse for chests that were part of our run.</summary>
        internal static void Report(Container c, bool granted, int moved)
        {
            if (!granted)
            {
                _denied++;
                return;
            }
            if (moved > 0)
            {
                _totalMoved += moved;
                _chestsFilled++;
                if (InventoryGui.instance != null)
                    InventoryGui.instance.m_moveItemEffects.Create(c.transform.position, Quaternion.identity);
            }
        }

        internal static void Tick()
        {
            if (!_running)
                return;
            if (Pending.Count > 0 && Time.time < _deadline)
                return;

            _running = false;
            Pending.Clear();

            Player player = Player.m_localPlayer;
            if (player == null)
                return;

            string msg = _totalMoved > 0
                ? $"Stacked {_totalMoved} item(s) into {_chestsFilled} chest(s)"
                : "Nothing to stack";
            if (_denied > 0)
                msg += $" ({_denied} chest(s) in use)";
            player.Message(MessageHud.MessageType.Center, msg);
        }

        private static bool IsCandidate(Container c, Vector3 origin, float radiusSqr, long playerId)
        {
            if (c == null || c.m_nview == null || !c.m_nview.IsValid() || c.GetInventory() == null)
                return false;
            if ((c.transform.position - origin).sqrMagnitude > radiusSqr)
                return false;

            if (c.GetComponent<TombStone>() != null)
                return false;

            bool isCart = c.m_wagon != null;
            bool isShip = c.GetComponentInParent<Ship>() != null;
            if (isCart && !Plugin.IncludeCarts.Value) return false;
            if (isShip && !Plugin.IncludeShips.Value) return false;
            // Only player-built storage (excludes dungeon loot chests etc.).
            if (c.m_piece == null && !isCart && !isShip)
                return false;

            if (!c.CheckAccess(playerId))
                return false;
            if (c.m_checkGuardStone && !PrivateArea.CheckAccess(c.transform.position, 0f, flash: false))
                return false;

            if (IsInUseByOther(c))
                return false;

            return true;
        }

        private static bool IsInUseByOther(Container c)
        {
            if (c.m_nview.IsOwner())
                return false; // if we own it, "in use" can only be us (vanilla allows that too)
            return c.m_nview.GetZDO().GetInt(ZDOVars.s_inUse) == 1;
        }

        private static bool ContainsAny(Inventory inv, HashSet<string> names)
        {
            foreach (ItemDrop.ItemData item in inv.GetAllItems())
            {
                if (names.Contains(item.m_shared.m_name))
                    return true;
            }
            return false;
        }
    }
}

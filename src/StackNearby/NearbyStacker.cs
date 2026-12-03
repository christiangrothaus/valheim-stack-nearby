using System.Collections.Generic;
using UnityEngine;

namespace StackNearby
{
    internal static class NearbyStacker
    {
        /// <summary>
        /// Chests we sent a stack request to. Value = true once the owner granted it but we are still
        /// waiting for the ownership (and the chest's latest contents) to reach us.
        /// </summary>
        private static readonly Dictionary<Container, bool> Pending = new Dictionary<Container, bool>();

        private const float ResponseTimeout = 5f;

        private static bool _running;
        private static float _deadline;
        private static int _totalMoved;
        private static int _chestsFilled;
        private static int _denied;
        private static int _timedOut;

        internal static bool IsPending(Container c) => Pending.ContainsKey(c);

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

            var targets = new List<Container>();
            foreach (Container c in ContainerRegistry.All)
            {
                if (!IsCandidate(c, origin, radiusSqr, playerId))
                    continue;
                if (!ContainsAny(c.GetInventory(), eligibleNames))
                    continue;
                targets.Add(c);
            }

            if (targets.Count == 0)
            {
                player.Message(MessageHud.MessageType.Center, "No nearby chests to stack into");
                return;
            }

            Pending.Clear();
            foreach (Container c in targets)
                Pending[c] = false;

            _running = true;
            _deadline = Time.time + ResponseTimeout;
            _totalMoved = 0;
            _chestsFilled = 0;
            _denied = 0;
            _timedOut = 0;

            Plugin.Log($"Requesting stacking into {targets.Count} chest(s)");
            // Vanilla request -> owner hands us ownership -> RPC_StackResponse (see StackResponsePatch).
            // For chests we already own, the response arrives synchronously inside StackAll().
            foreach (Container c in targets)
                c.StackAll();

            Tick();
        }

        /// <summary>Called from RPC_StackResponse for chests that are part of our run.</summary>
        internal static void OnResponse(Container c, bool granted)
        {
            if (!granted)
            {
                Pending.Remove(c);
                _denied++;
                return;
            }
            Pending[c] = true;
            TryStack(c);
        }

        /// <summary>
        /// Only move items once we really own the chest. The owner grants the request and hands over
        /// ownership in the same step, but the ownership change (together with the chest's latest
        /// contents) travels separately from the reply and can arrive later. Moving items before that
        /// means the chest isn't saved (only the owner saves) and the next sync overwrites it, which
        /// deletes the deposited items.
        /// </summary>
        private static bool TryStack(Container c)
        {
            if (c == null || c.m_nview == null || !c.m_nview.IsValid())
            {
                Pending.Remove(c);
                _timedOut++;
                return true;
            }
            if (!c.m_nview.IsOwner())
                return false; // keep waiting

            Pending.Remove(c);
            Player player = Player.m_localPlayer;
            if (player == null)
                return true;

            c.Load(); // pick up the contents that arrived with the ownership change
            int moved = StackFilter.StackAll(c.GetInventory(), player.GetInventory(), nearbyRun: true, message: false);
            if (moved > 0)
            {
                _totalMoved += moved;
                _chestsFilled++;
                Plugin.LogInfo($"Stacked {moved} item(s) into {Localization.instance.Localize(c.m_name)} " +
                            $"({c.gameObject.name}) at {c.transform.position:F1}");
                if (InventoryGui.instance != null)
                    InventoryGui.instance.m_moveItemEffects.Create(c.transform.position, Quaternion.identity);
                DepositEffect.Spawn(player, c, moved);
            }
            return true;
        }

        internal static void Tick()
        {
            if (!_running)
                return;

            if (Pending.Count > 0)
            {
                foreach (KeyValuePair<Container, bool> entry in new List<KeyValuePair<Container, bool>>(Pending))
                {
                    if (entry.Value)
                        TryStack(entry.Key);
                }
            }

            if (Pending.Count > 0 && Time.time < _deadline)
                return;

            // Anything still pending never became ours: nothing was moved into it, so nothing is lost.
            _timedOut += Pending.Count;
            Pending.Clear();
            _running = false;

            Player player = Player.m_localPlayer;
            if (player == null)
                return;

            string msg = _totalMoved > 0
                ? $"Stacked {_totalMoved} item(s) into {_chestsFilled} chest(s)"
                : "Nothing to stack";
            if (_denied > 0)
                msg += $"\n{_denied} chest(s) in use";
            if (_timedOut > 0)
                msg += $"\n{_timedOut} chest(s) didn't respond, skipped";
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

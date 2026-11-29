using System;
using System.Collections.Generic;
using EFT;
using EFT.InventoryLogic;
using UnityEngine;

namespace Manimal.LoadAmmoAnim
{
    /// <summary>Per-player mag-load animation state.</summary>
    internal sealed class PlayerSession
    {
        public Magazine Mag;
        public string MagTemplateId;
        public Player.PlayerInventoryController.LoadMagazineProcess Process;
        public Il2CppSystem.Threading.Tasks.Task<Comfort.Common.IResult> LoadTask;
        public float LoadOneAmmoSpeed = 1f;

        public bool IsOurAnimation;
        public bool PendingSwap;

        public Player.UsableItemController Controller;
        public Animator Animator;
        public MeshRenderer Renderer;

        public float LastActivity;
        public int LastCount;
    }

    /// <summary>
    /// Registry keyed by the native player pointer (proxy equality is unsafe under IL2CPP).
    /// </summary>
    internal static class Session
    {
        private static readonly Dictionary<IntPtr, PlayerSession> Map = new Dictionary<IntPtr, PlayerSession>();

        public static PlayerSession Get(Player player)
        {
            if (player == null) return null;
            var key = player.Pointer;
            if (!Map.TryGetValue(key, out var s))
                Map[key] = s = new PlayerSession();
            return s;
        }

        public static PlayerSession TryGet(Player player)
        {
            if (player == null) return null;
            Map.TryGetValue(player.Pointer, out var s);
            return s;
        }

        public static void Clear(Player player)
        {
            if (player == null) return;
            Map.Remove(player.Pointer);
        }
    }
}

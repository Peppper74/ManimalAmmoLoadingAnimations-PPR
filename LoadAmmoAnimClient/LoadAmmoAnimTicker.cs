using System;
using BepInEx.Logging;
using UnityEngine;

namespace Manimal.LoadAmmoAnim
{
    /// <summary>
    /// Injected MonoBehaviour that drains Ticker's job queue every frame.
    /// Must be a top-level public type so ClassInjector can register it in the il2cpp domain.
    /// </summary>
    public sealed class LoadAmmoAnimTicker : MonoBehaviour
    {
        public LoadAmmoAnimTicker(IntPtr ptr) : base(ptr) { }

        private void Update()
        {
            Ticker.Pump();
        }
    }
}

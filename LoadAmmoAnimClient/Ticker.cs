using System;
using System.Collections.Generic;
using BepInEx.Logging;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace Manimal.LoadAmmoAnim
{
    /// <summary>One frame-stepped unit of work. Tick() returns true when finished.</summary>
    internal interface IJob
    {
        bool Tick();
    }

    /// <summary>
    /// IL2CPP replacement for StartCoroutine: an injected MonoBehaviour whose Update()
    /// drains a managed job queue. Coroutines cannot be started from managed code here.
    /// </summary>
    internal static class Ticker
    {
        private static readonly List<IJob> Jobs = new List<IJob>();
        private static bool _installed;
        private static ManualLogSource _log;

        public static void Install(ManualLogSource log, Action<string> onFail)
        {
            _log = log;
            if (_installed) return;
            try
            {
                ClassInjector.RegisterTypeInIl2Cpp<LoadAmmoAnimTicker>();
            }
            catch (Exception e)
            {
                // Re-registering an already injected type throws; the host may still exist.
                _log?.LogDebug($"[ticker] RegisterTypeInIl2Cpp: {e.GetType().Name}: {e.Message}");
            }

            try
            {
                var go = new GameObject("LoadAmmoAnim-Ticker");
                go.hideFlags = HideFlags.HideAndDontSave;
                UnityEngine.Object.DontDestroyOnLoad(go);
                go.AddComponent<LoadAmmoAnimTicker>();
                _installed = true;
                _log?.LogInfo("[ticker] main-thread pump installed");
            }
            catch (Exception e)
            {
                _log?.LogError($"[ticker] could not install pump: {e.GetType().Name}: {e.Message}");
                onFail?.Invoke("ticker");
            }
        }

        public static void Add(IJob job)
        {
            if (job == null) return;
            Jobs.Add(job);
        }

        /// <summary>Called from LoadAmmoAnimTicker.Update().</summary>
        public static void Pump()
        {
            for (var i = Jobs.Count - 1; i >= 0; i--)
            {
                var job = Jobs[i];
                bool done;
                try
                {
                    done = job.Tick();
                }
                catch (Exception e)
                {
                    _log?.LogError($"[ticker] job {job.GetType().Name} threw: {e.GetType().Name}: {e.Message}");
                    done = true;
                }
                if (done) Jobs.RemoveAt(i);
            }
        }
    }
}

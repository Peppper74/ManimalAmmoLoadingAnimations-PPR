using System;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using Manimal.LoadAmmoAnim.Patches;
using UnityEngine;

namespace Manimal.LoadAmmoAnim
{
    /// <summary>
    /// Drives the mag-load animation: builds a throwaway bundle item, swaps the hands
    /// controller for a usable-item controller that spawns the bundle prefab, plays the
    /// bundle's draw/put-away clips and swaps the visible mag mesh.
    ///
    /// Mono-era coroutines are replaced by jobs stepped from Ticker (IL2CPP cannot start
    /// managed coroutines).
    /// </summary>
    internal static class Driver
    {
        // Layer 1 is the firearms-anim convention; the bundle borrows the IFAK animator graph.
        public const int HandsLayer = 1;
        public const string PutAwayState = "USE TO OUT S";
        public const string DrawState = "OUT TO USE S";

        // Length of the bundle's draw clip (used by the timing notes, not enforced here).
        public const float DrawClipSeconds = 0.867f;

        private const float PutAwayMaxWait = 1.5f;
        private const float ClaStopTimeout = 0.3f;
        private const float IdleStopTimeout = 1.0f;

        internal static void Info(string s) => Plugin.LogSource?.LogInfo(s);
        internal static void Warn(string s) => Plugin.LogSource?.LogWarning(s);
        internal static void Error(string s) => Plugin.LogSource?.LogError(s);

        public static bool IsAnimating(Player player)
        {
            var s = Session.TryGet(player);
            return s != null && s.IsOurAnimation;
        }

        /// <summary>Called from the LoadMagazineProcess.Start prefix.</summary>
        public static void OnLoadStarted(Player player, Player.PlayerInventoryController.LoadMagazineProcess process)
        {
            if (player == null) return;
            var s = Session.Get(player);
            if (s == null) return;

            try
            {
                s.Mag = process._magazine;
                s.MagTemplateId = s.Mag != null ? s.Mag.StringTemplateId : null;
                var speed = process._loadOneAmmoSpeed;
                if (speed > 0f) s.LoadOneAmmoSpeed = speed;
                s.Process = process;
                s.LastActivity = Time.realtimeSinceStartup;
                s.LastCount = s.Mag != null ? s.Mag.Count : 0;
            }
            catch (Exception e)
            {
                Error($"[driver] capture failed: {e.GetType().Name}: {e.Message}");
                return;
            }

            if (s.IsOurAnimation)
            {
                // Chained magazine: keep the session, swap the mesh when this one is full.
                s.PendingSwap = true;
                Info($"[driver] next mag queued: {s.MagTemplateId ?? "?"}");
                return;
            }

            s.IsOurAnimation = true;
            s.PendingSwap = false;
            Ticker.Add(new StartJob(player));
            Info($"[driver] load started: mag={s.MagTemplateId ?? "?"} speed={s.LoadOneAmmoSpeed:0.00}");
        }

        public static void StopAnimationInstantly(Player player) => End(player, false);

        public static void BindAnimator(Player player, Player.UsableItemController controller, WeaponPrefab prefab)
        {
            var s = Session.TryGet(player);
            if (s == null) return;

            Animator anim = null;
            try
            {
                if (prefab != null) anim = prefab.GetComponentInChildren<Animator>(true);
            }
            catch (Exception e)
            {
                Warn($"[driver] animator lookup on prefab: {e.GetType().Name}: {e.Message}");
            }

            if (anim == null)
            {
                try
                {
                    var go = controller != null ? controller.ControllerGameObject : null;
                    if (go != null) anim = go.GetComponentInChildren<Animator>(true);
                }
                catch (Exception e)
                {
                    Warn($"[driver] animator lookup on controller: {e.GetType().Name}: {e.Message}");
                }
            }

            s.Animator = anim;
            if (anim == null)
            {
                Warn("[driver] bundle prefab has no Animator - nothing to play");
                return;
            }

            try
            {
                // The bundle's clips carry baked animation events. EFT dispatches them through its
                // own AnimationControllerEventsTable, which has no handler for their hash and logs
                // "FATAL There is no handler for hash: 0" on every fire. Unity's fireEvents flag does
                // not touch that path, so the events are stripped from the clips instead.
                try { anim.fireEvents = false; } catch { }
                StripClipEvents(anim);

                anim.Play(DrawState, HandsLayer, 0f);
                anim.Update(0f);
                anim.SetBool("Active", true);
                Info("[driver] animator bound, draw clip started");
            }
            catch (Exception e)
            {
                Warn($"[driver] animator init: {e.GetType().Name}: {e.Message}");
            }
        }

        private static void StripClipEvents(Animator animator)
        {
            try
            {
                var controller = animator.runtimeAnimatorController;
                if (controller == null) return;

                var clips = controller.animationClips;
                if (clips == null) return;

                var cleared = 0;
                for (var i = 0; i < clips.Length; i++)
                {
                    var clip = clips[i];
                    if (clip == null) continue;

                    var events = clip.events;
                    if (events == null || events.Length == 0) continue;

                    clip.events = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<AnimationEvent>(0);
                    cleared += events.Length;
                }

                if (cleared > 0)
                    Info($"[driver] stripped {cleared} baked animation events from the bundle clips");
            }
            catch (Exception e)
            {
                Warn($"[driver] clip event strip failed: {e.GetType().Name}: {e.Message}");
            }
        }

        public static void ApplyMeshSelection(Player player, Player.UsableItemController controller)
        {
            var s = Session.TryGet(player);
            if (s == null) return;

            var target = MagAnimLookup.GetMeshName(s.MagTemplateId);

            GameObject root = null;
            try { root = controller != null ? controller.ControllerGameObject : null; } catch { }
            if (root == null)
            {
                Warn("[driver] mesh selection skipped: no controller object");
                return;
            }

            // Newer clients lose the bundle's shaders (magenta materials); repair them once.
            MaterialFixer.FixAll(root);

            try
            {
                var renderers = root.GetComponentsInChildren<MeshRenderer>(true);
                for (var i = 0; i < renderers.Length; i++)
                {
                    var mr = renderers[i];
                    if (mr == null) continue;
                    string name;
                    try { name = mr.gameObject.name; } catch { continue; }
                    if (name != target) continue;
                    mr.enabled = true;
                    s.Renderer = mr;
                    return;
                }
            }
            catch (Exception e)
            {
                Warn($"[driver] mesh scan: {e.GetType().Name}: {e.Message}");
            }

            Warn($"[driver] mesh '{target}' not found under bundle root");
        }

        public static void End(Player player, bool playPutAway)
        {
            var s = Session.TryGet(player);
            if (s == null) return;
            if (!s.IsOurAnimation && s.Controller == null) return;

            s.IsOurAnimation = false;
            s.PendingSwap = false;
            Info($"[driver] ending animation (putAway={playPutAway})");

            if (playPutAway) Ticker.Add(new PutAwayJob(player));
            else InstantTeardown(player);
        }

        internal static bool IsStateNearlyDone(Animator animator, string stateName)
        {
            try
            {
                var info = animator.GetCurrentAnimatorStateInfo(HandsLayer);
                return info.IsName(stateName) && info.normalizedTime >= 0.95f;
            }
            catch
            {
                return true;
            }
        }

        private static void TryStart(Player player, Item item)
        {
            try { player.StopBlindFire(); } catch { }
            try { player.RemoveLeftHandItem(0f); } catch { }

            try
            {
                player.DropCurrentController(() => Spawn(player, item), false, item);
            }
            catch (Exception e)
            {
                Error($"[driver] DropCurrentController: {e.GetType().Name}: {e.Message}");
                End(player, false);
            }
        }

        private static void Spawn(Player player, Item item)
        {
            var s = Session.TryGet(player);
            if (s == null) return;

            try
            {
                if (player.HandsController != null)
                {
                    try { player.DestroyHandsController(); }
                    catch (Exception e) { Warn($"[driver] DestroyHandsController: {e.Message}"); }
                }

                if (Singleton<ObjectsFactory>.Instance == null)
                {
                    Error("[driver] ObjectsFactory missing");
                    End(player, false);
                    return;
                }

                Player.ItemHandsController.ItemObjectFactoryDelegate factoryDelegate =
                    new Func<Item, Player, GameObject>(CreateUsablePrefab);
                var controller = Player.ItemHandsController.CreateItemHandsController<EFT.ClientUsableItemController>(
                    player, item, factoryDelegate);

                if (controller == null)
                {
                    Error("[driver] CreateItemHandsController returned null");
                    End(player, false);
                    return;
                }

                Player.UsableItemController.Setup<EFT.ClientUsableItemController>(controller, player);
                player.SpawnController(controller, (System.Action)(() => { }));

                s.Controller = controller;
                if (s.Animator == null) BindAnimator(player, controller, null);
                ApplyMeshSelection(player, controller);

                Ticker.Add(new AnimLoopJob(player));
                Info("[driver] bundle controller spawned");
            }
            catch (Exception e)
            {
                Error($"[driver] spawn failed: {e.GetType().Name}: {e.Message}");
                End(player, false);
            }
        }

        private static GameObject CreateUsablePrefab(Item item, Player player)
        {
            var objectsFactory = Singleton<ObjectsFactory>.Instance;
            var asPlayer = player != null ? player.TryCast<EFT.IPlayer>() : null;
            return objectsFactory.CreateItemUsablePrefab(item, asPlayer);
        }

        private static void InstantTeardown(Player player)
        {
            var s = Session.TryGet(player);
            if (s == null) return;

            try { if (s.Renderer != null) s.Renderer.enabled = false; } catch { }
            s.Renderer = null;

            try
            {
                var hands = player.HandsController;
                if (hands != null && s.Controller != null && hands.Pointer == s.Controller.Pointer)
                    player.DestroyHandsController();
            }
            catch (Exception e)
            {
                Warn($"[driver] teardown destroy: {e.GetType().Name}: {e.Message}");
            }

            s.Controller = null;
            s.Animator = null;

            try
            {
                player.TrySetLastEquippedWeapon(true, new Action<Comfort.Common.IResult>(_ => { }));
            }
            catch (Exception e)
            {
                Warn($"[driver] TrySetLastEquippedWeapon: {e.GetType().Name}: {e.Message}");
            }

            Session.Clear(player);
        }

        private sealed class StartJob : IJob
        {
            private readonly Player _player;
            private int _frames;
            private float _deadline = -1f;
            private bool _warnedBundle;
            private bool _retainedNow;
            private bool _waitForLoad;

            public StartJob(Player player) { _player = player; }

            public bool Tick()
            {
                if (_player == null) return true;
                // One frame so LoadMagazineProcess.Start finishes its synchronous setup.
                if (_frames++ < 1) return false;

                // The bundle must be resident before CreateItemUsablePrefab. Retain() only
                // kicks the load off, so the first spawn in a raid has to wait for it.
                if (!_retainedNow)
                {
                    _retainedNow = true;
                    var alreadyRetained = BundleRetainer.AlreadyRetained;
                    BundleRetainer.Ensure();
                    if (!alreadyRetained)
                    {
                        _waitForLoad = true;
                        _deadline = Time.unscaledTime + 3f;
                    }
                }

                if (_waitForLoad)
                {
                    if (!BundleRetainer.IsLoaded())
                    {
                        // Swapping the controller mid-load aborts the game's own load process
                        // (the first attempt used to die exactly like that), so if the bundle
                        // is still not resident we skip this load instead of swapping late.
                        if (Time.unscaledTime < _deadline) return false;
                        Warn("[driver] bundle not ready - skipping this load (no controller swap)");
                        End(_player, false);
                        return true;
                    }
                    _waitForLoad = false;
                }

                Item item = null;
                try
                {
                    item = BundleSpec.CreateBundleItem();
                }
                catch (Exception e)
                {
                    Error($"[driver] CreateItem threw: {e.GetType().Name}: {e.Message}");
                }

                if (item == null)
                {
                    Warn("[driver] could not create bundle item - animation skipped");
                    End(_player, false);
                    return true;
                }

                Info($"[driver] bundle item created ({item.StringTemplateId})");
                TryStart(_player, item);
                return true;
            }
        }

        private sealed class AnimLoopJob : IJob
        {
            private readonly Player _player;
            private bool _swapping;
            private float _swapDeadline;
            private IntPtr _completedTaskPtr;
            private float _completedAt;

            public AnimLoopJob(Player player) { _player = player; }

            public bool Tick()
            {
                if (_player == null) return true;

                var s = Session.TryGet(_player);
                if (s == null || !s.IsOurAnimation) return true;

                var mag = s.Mag;
                var full = false;
                var count = 0;
                try
                {
                    if (mag != null)
                    {
                        count = mag.Count;
                        full = mag.MaxCount > 0 && count >= mag.MaxCount;
                    }
                }
                catch { }

                if (count != s.LastCount)
                {
                    s.LastCount = count;
                    s.LastActivity = Time.realtimeSinceStartup;
                }

                if (full && s.PendingSwap)
                {
                    if (!_swapping)
                    {
                        _swapping = true;
                        _swapDeadline = Time.unscaledTime + PutAwayMaxWait;
                        try
                        {
                            if (s.Animator != null)
                            {
                                s.Animator.SetBool("Active", false);
                                s.Animator.Play(PutAwayState, HandsLayer, 0f);
                            }
                        }
                        catch (Exception e) { Warn($"[driver] swap put-away: {e.Message}"); }
                    }

                    if (s.Animator != null &&
                        !IsStateNearlyDone(s.Animator, PutAwayState) &&
                        Time.unscaledTime < _swapDeadline)
                        return false;

                    try { if (s.Renderer != null) s.Renderer.enabled = false; } catch { }
                    s.Renderer = null;
                    ApplyMeshSelection(_player, s.Controller);

                    try
                    {
                        if (s.Animator != null)
                        {
                            s.Animator.Play(DrawState, HandsLayer, 0f);
                            s.Animator.SetBool("Active", true);
                        }
                    }
                    catch (Exception e) { Warn($"[driver] swap draw: {e.Message}"); }

                    _swapping = false;
                    s.PendingSwap = false;
                    s.LastActivity = Time.realtimeSinceStartup;
                    Info($"[driver] mag mesh swapped to {MagAnimLookup.GetMeshName(s.MagTemplateId)}");
                    return false;
                }

                if (full)
                {
                    Info($"[driver] mag full ({count}) - stopping");
                    End(_player, true);
                    return true;
                }

                // Per-round delay is ~LoadOneAmmoSpeed; the animation must survive the gaps
                // between rounds, so the idle window is derived from it, not a fixed 0.3s.
                // Exact signal: the process task resolves when the loading session ends.
                if (s.LoadTask != null)
                {
                    var done = false;
                    var taskPtr = IntPtr.Zero;
                    try
                    {
                        taskPtr = s.LoadTask.Pointer;
                        done = s.LoadTask.IsCompleted;
                    }
                    catch { }

                    if (done)
                    {
                        // Grace window so a chained magazine can start its own process first.
                        if (_completedTaskPtr != taskPtr)
                        {
                            _completedTaskPtr = taskPtr;
                            _completedAt = Time.realtimeSinceStartup;
                        }
                        if (Time.realtimeSinceStartup - _completedAt >= 0.35f)
                        {
                            Info($"[driver] loading finished (count={count}, full={full})");
                            End(_player, true);
                            return true;
                        }
                        return false;
                    }

                    _completedTaskPtr = IntPtr.Zero;
                }

                // Backstop only: the task never resolved, so give up eventually.
                var idleLimit = Mathf.Max(10f, s.LoadOneAmmoSpeed * 12f);
                var idleFor = Time.realtimeSinceStartup - s.LastActivity;
                if (idleFor > idleLimit)
                {
                    Info($"[driver] idle backstop ({idleFor:0.00}s > {idleLimit:0.00}s, count={count})");
                    End(_player, true);
                    return true;
                }

                return false;
            }
        }

        private sealed class PutAwayJob : IJob
        {
            private readonly Player _player;
            private bool _started;
            private float _deadline;

            public PutAwayJob(Player player) { _player = player; }

            public bool Tick()
            {
                if (_player == null) return true;

                var s = Session.TryGet(_player);
                if (s == null) return true;

                if (!_started)
                {
                    _started = true;
                    _deadline = Time.unscaledTime + PutAwayMaxWait;
                    try
                    {
                        if (s.Animator != null)
                        {
                            s.Animator.SetBool("Active", false);
                            s.Animator.Play(PutAwayState, HandsLayer, 0f);
                        }
                    }
                    catch (Exception e) { Warn($"[driver] put-away play: {e.Message}"); }
                }

                if (s.Animator != null &&
                    !IsStateNearlyDone(s.Animator, PutAwayState) &&
                    Time.unscaledTime < _deadline)
                    return false;

                InstantTeardown(_player);
                return true;
            }
        }
    }
}

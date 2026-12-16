// SPDX-License-Identifier: AGPL-3.0-only
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using ShiftAtMidnight.VRMAvatarMod.Models;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using RenderCallback = Il2CppSystem.Action<UnityEngine.Rendering.ScriptableRenderContext, UnityEngine.Camera>;
using CameraList = Il2CppSystem.Collections.Generic.List<UnityEngine.Camera>;
using ContextCallback = Il2CppSystem.Action<UnityEngine.Rendering.ScriptableRenderContext, Il2CppSystem.Collections.Generic.List<UnityEngine.Camera>>;

namespace ShiftAtMidnight.VRMAvatarMod.Rendering;

internal sealed class ThirdPersonCamera : IDisposable
{
    private RenderCallback begin, end;
    private ContextCallback endContext;
    private Camera target, rendering;
    private FPSController orbit;
    private float sensitivity, yaw, pitch, distance;
    private ViewMode lastMode;
    private Vector3 position, savedPosition;
    private Quaternion rotation, savedRotation;
    private int mask;
    private Il2CppStructArray<RaycastHit> hits;
    private PlayerManager owner;
    private Camera collectedFor;
    private readonly List<Renderer> hands = new();
    private readonly List<Renderer> hiddenHands = new();
    private readonly List<Renderer> body = new();
    private readonly List<(Animator Animator, bool HasCrouch, bool HasAir, Locomotion Original)> animators = new();
    private Vector3 previousPosition;
    private float travel, elapsed;
    private Locomotion motion;
    private bool loggedWalk, loggedRun, loggedAir, loggedLanding;
    private readonly List<(Renderer Part, bool Enabled, bool Hidden, ShadowCastingMode Shadows)> changed = new();
    private Session session;
    private int playerId;
    private Exception renderError;
    private float saveAt;
    private bool logged, waiting;

    public int? Prepare(Session current, bool menu, bool wardrobeLocks)
    {
        RestoreHands();
        RestoreFrame();
        if (renderError != null) throw new InvalidOperationException("Camera render callback failed", renderError);
        session = current;
        target = null;
        var settings = current.Prefs.Camera;
        var keys = Keyboard.current;
        if (!menu && keys != null && keys.f5Key.wasPressedThisFrame)
        {
            settings.Cycle();
            Plugin.Logger.LogInfo($"Camera mode: {settings.Mode}");
            current.Changed();
        }
        if (saveAt > 0 && Time.realtimeSinceStartup >= saveAt)
        {
            saveAt = 0;
            current.Changed();
        }
        if (settings.Mode == ViewMode.First)
        {
            waiting = false;
            Suspend();
            return null;
        }
        var client = ClientPlayer.Instance;
        var player = client ? client.playerMan : null;
        var fps = player ? player.fpsScript : null;
        var camera = fps ? fps.playerCamera : null;
        if (!player || !fps || !camera || !camera.isActiveAndEnabled ||
            !PlayerManager.IsNetworkBehaviourValid(player) || !player.HasInputAuthority ||
            !player.thirdPersonMan || !player.thirdPersonMan.bodyAnim || !fps.isActiveAndEnabled ||
            player.dead || player.downed || player.customizablesMenuOpen ||
            (!wardrobeLocks && (player.paused || fps.lockCam)) ||
            player.lookingAtShelf || player.lookingAtComputer || player.startedFinalCutscene ||
            player.insideVent || player.completingDay || fps.lookAtState ||
            (player.spectatingCamera && player.spectatingCamera.activeInHierarchy) ||
            (player.interactMan && player.interactMan.holdInteracting))
        {
            if (!waiting)
                Plugin.Logger.LogInfo("Third person suspended until the local gameplay camera is active.");
            waiting = true;
            Suspend();
            return null;
        }
        waiting = false;
        if (owner != player || collectedFor != camera || lastMode != settings.Mode)
        {
            Suspend();
            lastMode = settings.Mode;
            owner = player;
            collectedFor = camera;
            playerId = player.GetInstanceID();
            CollectMeshes(player, camera);
            var third = player.thirdPersonMan;
            TrackAnimation(third.bodyAnim, hasCrouch: true, hasAir: false);
            TrackAnimation(third.legsAnim, hasCrouch: true, hasAir: true);
            TrackAnimation(third.armsAnim, hasCrouch: false, hasAir: true);
            previousPosition = player.transform.position;
        }
        UpdateLocomotion(fps, player.transform.position);
        var mouse = Mouse.current;
        if (!menu && mouse != null && keys != null && (keys.leftAltKey.isPressed || keys.rightAltKey.isPressed))
        {
            if (!orbit)
            {
                orbit = fps;
                sensitivity = fps.sensitivityMultiplier;
                fps.sensitivityMultiplier = 0;
            }
            var delta = mouse.delta.ReadValue();
            yaw = (yaw + delta.x * .15f) % 360f;
            pitch = Mathf.Clamp(pitch - delta.y * .15f, -70, 70);
        }
        else ReleaseOrbit();
        if (!menu && mouse != null)
        {
            float scroll = mouse.scroll.ReadValue().y;
            if (scroll != 0)
            {
                settings.Distance -= Math.Sign(scroll) * .2f;
                saveAt = Time.realtimeSinceStartup + .5f;
            }
        }

        var eye = camera.transform;
        bool front = settings.Mode == ViewMode.Front;
        var look = eye.eulerAngles;
        float angle = CameraSettings.Pitch(Mathf.DeltaAngle(0, look.x), front);
        rotation = Quaternion.Euler(Mathf.Clamp(angle + pitch, -70, 70), look.y + yaw + (front ? 180 : 0), 0);
        var start = eye.position;
        var offset = rotation * new Vector3(settings.Shoulder, 0, -settings.Distance)
            + Vector3.up * (settings.Height - (front ? .45f : 0));
        float limit = FreeDistance(start, offset, player.transform, camera);
        distance = CameraSettings.Clearance(distance, limit, Time.unscaledDeltaTime);
        if (distance < .5f)
        {
            ReleaseOrbit();
            return null;
        }
        position = start + offset.normalized * distance;
        if (begin == null) Subscribe();
        target = camera;
        return playerId;
    }

    private float FreeDistance(Vector3 from, Vector3 offset, Transform player, Camera camera)
    {
        hits ??= new Il2CppStructArray<RaycastHit>(32);
        float limit = offset.magnitude;
        float halfHeight = camera.nearClipPlane * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * .5f);
        float radius = Mathf.Max(.15f, halfHeight * Mathf.Sqrt(1 + camera.aspect * camera.aspect) + .04f);
        int count = Physics.SphereCastNonAlloc(from, radius, offset.normalized, hits, limit,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        if (count == hits.Length) return 0;
        for (int i = 0; i < count; i++)
        {
            var hit = hits[i];
            var collider = hit.collider;
            if (!collider || collider.transform.IsChildOf(player)) continue;
            limit = Mathf.Min(limit, Mathf.Max(0, hit.distance - .05f));
        }
        return limit;
    }

    private void TrackAnimation(Animator animator, bool hasCrouch, bool hasAir)
    {
        if (!animator || animators.Any(entry => entry.Animator == animator)) return;
        animators.Add((animator, hasCrouch, hasAir, new Locomotion(animator.GetBool("Walking"),
            animator.GetBool("Running"), hasCrouch && animator.GetBool("Crouching"),
            hasAir && animator.GetBool("MidAir"))));
    }

    private static void ApplyMotion(Animator animator, bool hasCrouch, bool hasAir, Locomotion state)
    {
        animator.SetBool("Walking", state.Walking);
        animator.SetBool("Running", state.Running);
        if (hasCrouch) animator.SetBool("Crouching", state.Crouching);
        if (hasAir) animator.SetBool("MidAir", state.MidAir);
    }

    private void UpdateLocomotion(FPSController fps, Vector3 position)
    {
        // Average horizontal travel over several frames to bridge simulation ticks.
        var delta = position - previousPosition;
        previousPosition = position;
        delta.y = 0;
        travel += delta.magnitude;
        elapsed += Time.deltaTime;
        if (elapsed >= .08f)
        {
            float speed = travel / elapsed;
            motion = Locomotion.FromMovement(speed, fps.walkSpeed, fps.runSpeed, fps.IsCrouching);
            travel = elapsed = 0;
            if ((motion.Walking && !loggedWalk) || (motion.Running && !loggedRun))
            {
                loggedWalk |= motion.Walking;
                loggedRun |= motion.Running;
                Plugin.Logger.LogInfo($"Local movement: {motion}, speed={speed:F2}, animators={animators.Count}");
            }
        }
        var frame = motion.ForFrame(fps.grounded);
        foreach (var (animator, crouch, air, _) in animators)
            if (animator) ApplyMotion(animator, crouch, air, frame);
        if (frame.MidAir && !loggedAir)
        {
            loggedAir = true;
            Plugin.Logger.LogInfo("Local movement: entered MidAir");
        }
        else if (!frame.MidAir && loggedAir && !loggedLanding)
        {
            loggedLanding = true;
            Plugin.Logger.LogInfo($"Local movement: landed, {frame}");
        }
    }

    public bool Hides(Renderer part) => target && hands.Contains(part);
    public bool Reveals(Renderer part) => target && body.Contains(part);

    private void CollectMeshes(PlayerManager player, Camera camera)
    {
        var third = player.thirdPersonMan;
        var root = third.bodyAnim.transform;
        void AddBody(Renderer part)
        {
            if (part && !body.Contains(part)) body.Add(part);
        }
        if (third.models != null) foreach (var part in third.models) AddBody(part);
        if (third.models_ != null) foreach (var part in third.models_) AddBody(part);
        AddBody(third.shirt);
        foreach (var name in new[] { "PlayerJumpsuit", "Player_Shirt", "Head", "Hand.L", "Hand.R" })
        {
            var mesh = root.Find(name);
            if (mesh) AddBody(mesh.GetComponent<SkinnedMeshRenderer>());
        }
        void CollectHands(GameObject item, bool held = false)
        {
            if (!item || item.transform == player.transform) return;
            foreach (var part in item.GetComponentsInChildren<Renderer>(true))
                if (part && (held || part.TryCast<MeshRenderer>() || part.TryCast<SkinnedMeshRenderer>()) &&
                    !part.transform.IsChildOf(root) && !body.Contains(part) && !hands.Contains(part))
                    hands.Add(part);
        }
        CollectHands(camera.gameObject);
        CollectHands(player.cameraHolder);
        var holders = player.transform.Find("SwayObjectHolders");
        if (holders) CollectHands(holders.gameObject, true);
        if (player.inventoryMan && player.inventoryMan.holdingObjs != null)
            foreach (var item in player.inventoryMan.holdingObjs) CollectHands(item, true);
    }

    private void Subscribe()
    {
        begin = (Action<ScriptableRenderContext, Camera>)Begin;
        end = (Action<ScriptableRenderContext, Camera>)End;
        endContext = (Action<ScriptableRenderContext, CameraList>)EndContext;
        RenderPipelineManager.add_endContextRendering(endContext);
        RenderPipelineManager.add_endCameraRendering(end);
        RenderPipelineManager.add_beginCameraRendering(begin);
    }

    // Move only the local gameplay camera during its render pass. Input and
    // interaction raycasts continue using the game's original transform.
    private void Begin(ScriptableRenderContext context, Camera camera)
    {
        try
        {
            if (!target || !camera || !owner || renderError != null) return;
            // The player's UI camera renders held items after the gameplay camera.
            // Keep them suppressed across the stack, without masking the HUD layer.
            if (camera != target && !camera.transform.IsChildOf(target.transform)) return;
            if (hiddenHands.Count == 0)
            {
                foreach (var part in hands)
                {
                    if (!part || !part.enabled || part.forceRenderingOff || !part.gameObject.activeInHierarchy) continue;
                    hiddenHands.Add(part);
                    part.forceRenderingOff = true;
                }
            }
            if (camera != target || rendering) return;
            var eye = camera.transform;
            savedPosition = eye.localPosition;
            savedRotation = eye.localRotation;
            mask = camera.cullingMask;
            rendering = camera;
            eye.SetPositionAndRotation(position, rotation);
            var view = session.LocalView(playerId);
            int layers = mask;
            if (view != null) layers |= 1 << view.Layer;
            // The game's model arrays also include equipped items.
            foreach (var part in body)
            {
                if (!part || !part.gameObject.activeInHierarchy) continue;
                if (view != null && view.Replaces(part))
                {
                    if (part.enabled && !part.forceRenderingOff) Change(part, false);
                    continue;
                }
                layers |= 1 << part.gameObject.layer;
                if (session.ReplacesCreature(part)) continue;
                Change(part, true);
            }
            camera.cullingMask = layers;
            if (!logged)
            {
                logged = true;
                Plugin.Logger.LogInfo($"Third person: {lastMode}, body meshes {body.Count}, first-person meshes {hands.Count}, VRM bound: {view != null}");
            }
        }
        catch (Exception e)
        {
            renderError = e;
            End(context, camera);
        }
    }

    private void Change(Renderer part, bool visible)
    {
        changed.Add((part, part.enabled, part.forceRenderingOff, part.shadowCastingMode));
        part.forceRenderingOff = !visible;
        if (!visible) return;
        if (!part.enabled) part.enabled = true;
        if (part.shadowCastingMode == ShadowCastingMode.ShadowsOnly) part.shadowCastingMode = ShadowCastingMode.On;
    }

    private void End(ScriptableRenderContext context, Camera camera)
    {
        try { if (camera == rendering) RestoreFrame(); }
        catch (Exception e) { renderError = e; }
    }

    private void EndContext(ScriptableRenderContext context, CameraList cameras)
    {
        try { RestoreHands(); }
        catch (Exception e) { renderError = e; }
    }

    private void RestoreHands()
    {
        foreach (var part in hiddenHands)
            if (part) part.forceRenderingOff = false;
        hiddenHands.Clear();
    }

    private void RestoreFrame()
    {
        if (rendering)
        {
            var eye = rendering.transform;
            eye.localPosition = savedPosition;
            eye.localRotation = savedRotation;
            rendering.cullingMask = mask;
        }
        rendering = null;
        foreach (var state in changed)
        {
            if (!state.Part) continue;
            state.Part.enabled = state.Enabled;
            state.Part.forceRenderingOff = state.Hidden;
            state.Part.shadowCastingMode = state.Shadows;
        }
        changed.Clear();
    }

    private void ReleaseOrbit()
    {
        if (orbit && orbit.sensitivityMultiplier == 0) orbit.sensitivityMultiplier = sensitivity;
        orbit = null;
        yaw = pitch = 0;
    }

    private void Suspend()
    {
        ReleaseOrbit();
        foreach (var (animator, crouch, air, original) in animators)
            if (animator) ApplyMotion(animator, crouch, air, original);
        animators.Clear();
        travel = elapsed = 0;
        motion = default;
        owner = null;
        collectedFor = null;
        body.Clear();
        hands.Clear();
        distance = 0;
        logged = false;
    }

    public void Dispose()
    {
        target = null;
        try { RestoreHands(); RestoreFrame(); }
        finally
        {
            Suspend();
            if (begin != null) RenderPipelineManager.remove_beginCameraRendering(begin);
            if (end != null) RenderPipelineManager.remove_endCameraRendering(end);
            if (endContext != null) RenderPipelineManager.remove_endContextRendering(endContext);
            endContext = null;
            begin = end = null;
        }
    }
}

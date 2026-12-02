using System;
using UnityEngine;

namespace ShadeLink
{
    public interface IInteractionProp
    {
        Rigidbody Body { get; }
        BoxCollider[] Parts { get; }
        PlacementSupport Placement { get; }
        Bounds WorldBounds { get; }
        float MinScale { get; }
        float MaxScale { get; }
        void InitializePhysics();
        void BeginHold();
        void Release();
        void RefreshMass();
        void Highlight(bool selected, bool invalid);
        Action CaptureAuxiliaryState();
    }

    // Optional object-local carry anchor. Props without one keep their root origin.
    public interface IInteractionHoldAnchor
    {
        Vector3 HoldLocalPoint { get; }
    }

    // Maps retain their geometry, collision solver, special puzzles and typed public
    // fields. This adapter supplies only the operations needed by the shared lifecycle.
    public interface IObjectInteractionHost<T> where T : Component, IInteractionProp
    {
        Camera Camera { get; }
        CharacterController Controller { get; }
        T[] Props { get; }
        T Held { get; set; }
        T Aimed { get; set; }
        int InteractionMask { get; }
        bool CanInteract { get; }
        void AimChanged(RaycastHit hit);
        bool TrySpecialInteraction();
        void CancelSpecialInteraction();
        void StartPlacement();
        void PrepareRelease();
        bool ValidatePreview(out string reason);
        bool ValidateRelease(out string reason);
        bool IntersectsPlayer(BoxCollider part);
        void FinishInteraction(bool released);
        void Tell(string message, float duration = 4);
    }

    public sealed class ObjectInteraction<T> where T : Component, IInteractionProp
    {
        // Release limits belong to the puzzle, not to carried contact geometry.
        const float MinimumHeldScale = .001f;
        readonly IObjectInteractionHost<T> host;
        readonly bool autoUprightOnPickup;
        RaycastHit[] hits = new RaycastHit[64];
        RaycastHit[] assistHits = new RaycastHit[20];
        Collider[] rotationOverlaps = new Collider[32];
        RaycastHit aimHit;
        Pickup pickup;
        PerspectivePlacement placement;
        bool placementFeasible;
        Vector3 initialDirection = Vector3.forward;
        float alignmentTime;
        Quaternion rotation = Quaternion.identity, uprightTarget;
        bool uprightPending;
        public float PickupAssistRadius { get; set; } = .05f;
        public float OverlapReduction { get; private set; } = 1;
        public Vector3 HeldDirection => host.Camera.transform.rotation * Vector3.Slerp(initialDirection, Vector3.forward,
            1 - Mathf.Pow(1 - Mathf.Clamp01(alignmentTime / .8f), 2));
        public void Advance(float dt)
        {
            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0) return;
            alignmentTime = Mathf.Min(.8f, alignmentTime + dt);
            if (!uprightPending || host.Held == null) return;
            // Follow the accepted physical pose so blocked rotation cannot build
            // up a large correction that snaps forward once the prop is lifted.
            Quaternion current = host.Held.transform.rotation;
            float angle = Quaternion.Angle(current, uprightTarget);
            float step = Mathf.Min(180 * dt, angle * (1 - Mathf.Exp(-12 * dt)));
            Quaternion next = angle <= .05f ? uprightTarget : Quaternion.RotateTowards(current, uprightTarget, step);
            rotation = ClearUprightRotation(current, next);
            if (angle <= .05f && Quaternion.Angle(rotation, uprightTarget) < .01f) uprightPending = false;
        }
        public bool PlacementFeasible => placementFeasible;
        public PerspectivePlacement.Result LastPlacement { get; private set; }
        public bool ProjectionApplied { get; private set; }
        public string ReleaseRestriction
        {
            get
            {
                if(host.Held==null)return null;
                return host.ValidateRelease(out var reason)?null:reason;
            }
        }
        public int PlacementQueries => placement==null?0:placement.Queries;
        public float ReferenceDistance { get; private set; }
        public float ReferenceScale { get; private set; }
        public Vector3 ReferenceShapeRatio { get; private set; } = Vector3.one;
        public Vector3 GrabLocalPoint { get; private set; }
        public Vector3 ScaledGrabLocalPoint => ShapePoint(GrabLocalPoint);
        public float Depth { get; set; }
        // Looking around moves the carry target without tilting the prop.
        // Explicit rotation takes over from the one-time pickup correction.
        public Quaternion Rotation
        {
            get => rotation;
            set
            {
                // Quaternion.Angle rounds very small changes to zero. Compare
                // components so even a slow deliberate drag takes ownership.
                float difference = (rotation.x - value.x) * (rotation.x - value.x) +
                    (rotation.y - value.y) * (rotation.y - value.y) +
                    (rotation.z - value.z) * (rotation.z - value.z) +
                    (rotation.w - value.w) * (rotation.w - value.w);
                float opposite = (rotation.x + value.x) * (rotation.x + value.x) +
                    (rotation.y + value.y) * (rotation.y + value.y) +
                    (rotation.z + value.z) * (rotation.z + value.z) +
                    (rotation.w + value.w) * (rotation.w + value.w);
                if (Mathf.Min(difference, opposite) > 1e-14f) uprightPending = false;
                rotation = value;
            }
        }
        public Vector3 ShapePoint(Vector3 localPoint) => Vector3.Scale(localPoint,ReferenceShapeRatio);
        public Vector3 ScaleAt(float scale) => ReferenceShapeRatio*scale;

        sealed class Pickup
        {
            public Vector3 position, scale, velocity, angularVelocity;
            public Quaternion rotation;
            public bool kinematic, gravity, sleeping;
            public PlacementSupport.Snapshot placement;
            public Collider[] colliders;
            public bool[] enabled;
            public Action restoreAuxiliary;
        }

        public ObjectInteraction(IObjectInteractionHost<T> host, bool autoUprightOnPickup = false)
        { this.host = host; this.autoUprightOnPickup = autoUprightOnPickup; }

        Quaternion ClearUprightRotation(Quaternion from, Quaternion to)
        {
            var prop = host.Held;
            Vector3 originalPosition = prop.transform.position;
            Quaternion originalRotation = prop.transform.rotation;
            Vector3 worldAnchor = prop.transform.TransformPoint(GrabLocalPoint);
            Vector3 scaledAnchor = Quaternion.Inverse(originalRotation) * (worldAnchor - originalPosition);
            Bounds bounds = prop.WorldBounds;
            float radius = bounds.extents.magnitude + Vector3.Distance(bounds.center, worldAnchor);
            int steps = Mathf.Max(1, Mathf.CeilToInt(radius * Quaternion.Angle(from, to) * Mathf.Deg2Rad / .025f));
            // Keep very large props within the query budget by reducing this
            // frame's angular progress, never by skipping collision samples.
            if (steps > 128) { to = Quaternion.Slerp(from, to, 128f / steps); steps = 128; }
            Quaternion accepted = from;
            Physics.SyncTransforms();
            try
            {
                for (int i = 1; i <= steps; i++)
                {
                    Quaternion candidate = Quaternion.Slerp(from, to, (float)i / steps);
                    prop.transform.SetPositionAndRotation(worldAnchor - candidate * scaledAnchor, candidate);
                    if (!HasRotationClearance(prop)) break;
                    accepted = candidate;
                }
            }
            finally { prop.transform.SetPositionAndRotation(originalPosition, originalRotation); }
            return accepted;
        }

        bool HasRotationClearance(T prop)
        {
            foreach (var part in prop.Parts)
            {
                if (host.IntersectsPlayer(part)) return false;
                Vector3 half = Vector3.Scale(part.size, part.transform.lossyScale) * .5f;
                half = Vector3.Max(Vector3.one * .001f,
                    new Vector3(Mathf.Abs(half.x), Mathf.Abs(half.y), Mathf.Abs(half.z)) - Vector3.one * .002f);
                int count;
                while (true)
                {
                    count = Physics.OverlapBoxNonAlloc(part.transform.TransformPoint(part.center), half,
                        rotationOverlaps, part.transform.rotation, host.InteractionMask, QueryTriggerInteraction.Ignore);
                    if (count < rotationOverlaps.Length) break;
                    Array.Resize(ref rotationOverlaps, rotationOverlaps.Length * 2);
                }
                for (int i = 0; i < count; i++)
                {
                    var other = rotationOverlaps[i];
                    if (other.attachedRigidbody == prop.Body) continue;
                    if (other == host.Controller) continue;
                    return false;
                }
            }
            return true;
        }

        public void UpdateAim()
        {
            T previous = host.Aimed; host.Aimed = null; aimHit = default;
            if (host.Held == null)
                host.Aimed = InteractionRaycast.Pick<T>(host.Camera.transform.position, host.Camera.transform.forward,
                    host.Controller, host.InteractionMask, PickupAssistRadius, ref hits, ref assistHits, out aimHit);
            if (previous != null && previous != host.Held && previous != host.Aimed) previous.Highlight(false, false);
            if (host.Aimed != null) host.Aimed.Highlight(true, false);
            host.AimChanged(aimHit);
        }

        public void Interact()
        {
            if (!host.CanInteract) return;
            if (host.Held != null) { Drop(); return; }
            UpdateAim();
            if (host.TrySpecialInteraction() || host.Aimed == null) return;
            if (Physics.Raycast(host.Controller.transform.position + Vector3.up * .15f, Vector3.down,
                out var support, .3f, host.InteractionMask, QueryTriggerInteraction.Ignore) &&
                support.collider.GetComponentInParent<T>() == host.Aimed)
            { host.Tell("서 있는 사물은 잡을 수 없습니다. 먼저 바닥이나 다른 발판으로 이동하세요."); PickupDeniedFeedback.Play(host.Controller); return; }
            foreach (var prop in host.Props)
            {
                if (prop == null || prop == host.Aimed || !prop.gameObject.activeInHierarchy) continue;
                var bounds = prop.WorldBounds;
                if (Physics.Raycast(new Vector3(bounds.center.x, bounds.min.y + .04f, bounds.center.z), Vector3.down,
                    out var below, .14f, host.InteractionMask, QueryTriggerInteraction.Ignore) &&
                    below.collider.GetComponentInParent<T>() == host.Aimed)
                { host.Tell("위에 놓인 사물을 먼저 옮겨 주세요."); PickupDeniedFeedback.Play(host.Controller); return; }
            }

            host.Held = host.Aimed;
            var held = host.Held; held.InitializePhysics();
            var body = held.Body;
            pickup = new Pickup
            {
                position = held.transform.position, rotation = held.transform.rotation, scale = held.transform.localScale,
                velocity = body.linearVelocity, angularVelocity = body.angularVelocity,
                kinematic = body.isKinematic, gravity = body.useGravity, sleeping = body.IsSleeping(),
                placement = held.Placement.Capture(), colliders = Array.FindAll(held.GetComponentsInChildren<Collider>(true),
                    collider=>collider.GetComponentInParent<Rigidbody>(true)==body),
                restoreAuxiliary = held.CaptureAuxiliaryState()
            };
            pickup.enabled = new bool[pickup.colliders.Length];
            for (int i = 0; i < pickup.colliders.Length; i++) pickup.enabled[i] = pickup.colliders[i].enabled;
            // Keep the physical pickup pose while measuring perspective from the carry anchor.
            GrabLocalPoint = held is IInteractionHoldAnchor anchor ? anchor.HoldLocalPoint : Vector3.zero;
            ReferenceScale = held.transform.localScale.x;
            ReferenceShapeRatio = pickup.scale / ReferenceScale;
            Vector3 offset = held.transform.TransformPoint(GrabLocalPoint) - host.Camera.transform.position;
            ReferenceDistance = Mathf.Max(.01f, offset.magnitude);
            initialDirection = Quaternion.Inverse(host.Camera.transform.rotation) * offset.normalized;
            alignmentTime = 0; OverlapReduction = 1;
            Depth = ReferenceDistance; rotation = pickup.rotation; placementFeasible = true;
            Vector3 forward = Vector3.ProjectOnPlane(pickup.rotation * Vector3.forward, Vector3.up);
            if (forward.sqrMagnitude < .0001f) forward = Vector3.Cross(pickup.rotation * Vector3.right, Vector3.up);
            uprightTarget = Quaternion.LookRotation(forward, Vector3.up);
            uprightPending = autoUprightOnPickup && Quaternion.Angle(rotation, uprightTarget) > .05f;
            placement=new PerspectivePlacement(held.transform,held.Parts,GrabLocalPoint,ReferenceScale,ReferenceDistance);
            host.StartPlacement();
        }

        public bool Drop()
        {
            var held = host.Held;
            if (held == null) return false;
            host.PrepareRelease();
            if(!placementFeasible)
            { held.Highlight(true,true);host.Tell("현재 크기로 조준한 위치에 놓을 공간이 없습니다.");return false; }
            var restriction=ReleaseRestriction;
            if (restriction != null)
            { held.Highlight(true, true); host.Tell(restriction); return false; }
            held.Release(); Finish(true); return true;
        }

        // A receiver can supply an explicit visible placement that has already
        // passed its swept path checks. Revalidate that final world pose without
        // replacing it with a new perspective projection during this click.
        public bool DropPrepared()
        {
            var held=host.Held;if(held==null)return false;
            var restriction=ReleaseRestriction;
            if(restriction!=null){held.Highlight(true,true);host.Tell(restriction);return false;}
            held.Release();Finish(true);return true;
        }

        public void Cancel(bool force = false)
        {
            host.CancelSpecialInteraction();
            var held = host.Held;
            if (held == null) return;
            var currentPosition = held.transform.position; var currentRotation = held.transform.rotation;
            var currentScale = held.transform.localScale;
            held.transform.SetPositionAndRotation(pickup.position, pickup.rotation); held.transform.localScale = pickup.scale;
            if (!force)
                foreach (var part in held.Parts)
                    if (host.IntersectsPlayer(part))
                    {
                        held.transform.SetPositionAndRotation(currentPosition, currentRotation); held.transform.localScale = currentScale;
                        Physics.SyncTransforms(); host.Tell("잡기 전 위치에 서 있습니다. 옆으로 이동한 뒤 취소하세요."); return;
                    }
            for (int i = 0; i < pickup.colliders.Length; i++) pickup.colliders[i].enabled = pickup.enabled[i];
            var body = held.Body; body.position = pickup.position; body.rotation = pickup.rotation; held.RefreshMass();
            body.isKinematic = pickup.kinematic; body.useGravity = pickup.gravity;
            body.collisionDetectionMode = pickup.kinematic ? CollisionDetectionMode.ContinuousSpeculative : CollisionDetectionMode.ContinuousDynamic;
            if (!pickup.kinematic)
            {
                body.linearVelocity = pickup.velocity; body.angularVelocity = pickup.angularVelocity;
                if (pickup.sleeping) body.Sleep(); else body.WakeUp();
            }
            pickup.restoreAuxiliary?.Invoke(); held.Placement.Restore(pickup.placement); Finish(false);
        }

        void Finish(bool released)
        {
            uprightPending = false;
            host.Held.Highlight(false, false); host.Held = null; host.Aimed = null; pickup = null;placement=null;
            Physics.SyncTransforms(); host.FinishInteraction(released);
        }

        public PerspectivePlacement.Result ResolvePlacement(Vector3 minimum,Vector3 maximum,float maximumIntent=float.PositiveInfinity)
        {
            var result=placement.Resolve(host.Camera,Rotation,host.Controller,host.InteractionMask,MinimumHeldScale,host.Held.MaxScale,
                minimum,maximum,maximumIntent,HeldDirection);
            LastPlacement=result;ProjectionApplied=false;Depth=result.Depth;placementFeasible=result.Feasible;return result;
        }

        // A map-specific contact/receiver solver may retain an off-ray pose.
        // Confirm its complete volume again; an earlier infeasible ray must not
        // prevent releasing this independently verified, collision-safe pose.
        public bool ConfirmConstrainedPlacement()
        {
            if(host.Held==null||!host.ValidatePreview(out _))return false;
            placementFeasible=true;ProjectionApplied=false;OverlapReduction=1;
            Depth=Vector3.Distance(host.Camera.transform.position,host.Held.transform.TransformPoint(GrabLocalPoint));
            return true;
        }
        public bool TryApplyPlacement()
        {
            ProjectionApplied=false;
            if(!placementFeasible)return false;
            var prop=host.Held;Vector3 position=prop.transform.position,size=prop.transform.localScale;
            Quaternion rotation=prop.transform.rotation,requested=Rotation;
            float scale=ReferenceScale*Depth/ReferenceDistance;
            Vector3 targetAnchor=host.Camera.transform.position+HeldDirection*Depth;
            ApplyProjectedPose(prop,targetAnchor,requested,scale);
            OverlapReduction=1;
            Vector3 boundsSize=prop.WorldBounds.size;
            if(Mathf.Max(boundsSize.x,Mathf.Max(boundsSize.y,boundsSize.z))>=.5f && OverlapsPlayer(prop))
            {
                float lo=Mathf.Min(1,MinimumHeldScale/scale),hi=1;
                ApplyProjectedPose(prop,targetAnchor,requested,scale*lo);
                if(!OverlapsPlayer(prop))
                {
                    for(int i=0;i<10;i++)
                    {
                        float mid=(lo+hi)*.5f;ApplyProjectedPose(prop,targetAnchor,requested,scale*mid);
                        if(OverlapsPlayer(prop))hi=mid;else lo=mid;
                    }
                    OverlapReduction=lo;ApplyProjectedPose(prop,targetAnchor,requested,scale*lo);
                }
                else ApplyProjectedPose(prop,targetAnchor,requested,scale);
            }
            Physics.SyncTransforms();
            if(host.ValidatePreview(out _)){ProjectionApplied=true;prop.RefreshMass();return true;}
            prop.transform.localScale=size;prop.transform.SetPositionAndRotation(position,rotation);Physics.SyncTransforms();
            return false;
        }

        // Shrinking around a nonzero carry anchor must preserve that anchor's
        // world position, including every candidate tested against the player.
        void ApplyProjectedPose(T prop,Vector3 targetAnchor,Quaternion rotation,float scale)
        {
            prop.transform.localScale=ScaleAt(scale);
            prop.transform.SetPositionAndRotation(targetAnchor-rotation*(ScaledGrabLocalPoint*scale),rotation);
        }

        bool OverlapsPlayer(T prop)
        {
            foreach(var part in prop.Parts)if(host.IntersectsPlayer(part))return true;
            return false;
        }

        public float ResolveDepth(Vector3 minimum, Vector3 maximum,
            out bool hasSurface, float maximumIntent = float.PositiveInfinity)
        {
            var result=ResolvePlacement(minimum,maximum,maximumIntent);hasSurface=result.HasSurface;return result.Depth;
        }
    }
}

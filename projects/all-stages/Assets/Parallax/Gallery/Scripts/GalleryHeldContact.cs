using UnityEngine;

namespace ShadeLink.Gallery
{
    public sealed partial class GalleryGame
    {
        const float ContactCarrySpeed=6f,MaximumContactCarryStep=.35f;
        float contactCarryMotionLimit=MaximumContactCarryStep;
        bool floorCarryApplied;
        public bool FloorCarryApplied => held!=null&&floorCarryApplied;

        HoldPose FixedSizePose(Vector3 eye,Vector3 direction,float depth,Quaternion rotation,float scale)
        {
            return new HoldPose {position=eye+direction*depth-rotation*(Interaction.ScaledGrabLocalPoint*scale),
                direction=direction,depth=depth,scale=scale,rotation=rotation};
        }

        // Ordinary perspective placement remains the first choice. When a book
        // or a compound glass shell catches its current support, resolve the
        // remaining carry motion along that support at the accepted size.
        bool TryFloorContactCarry(HoldPose from,Quaternion requestedRotation,out HoldPose accepted)
        {
            accepted=from;
            if(bottleBalance==null||held==null||!bottleBalance.IsNewPiece(held))return false;
            ApplyPreview(from);Physics.SyncTransforms();
            if(!ValidPlacement(held,out _)||!TryCarrySupport(out Vector3 normal))return false;
            Vector3 eye=view.transform.position;
            HoldPose target=FixedSizePose(eye,Interaction.HeldDirection,from.depth,from.rotation,from.scale);
            Vector3 motion=target.position-from.position;
            float inward=Vector3.Dot(motion,normal);
            if(inward<0)motion-=normal*inward;
            motion=Vector3.ClampMagnitude(motion,contactCarryMotionLimit);
            target.position=from.position+motion;
            int steps=Mathf.Max(1,Mathf.CeilToInt(motion.magnitude/.02f));
            for(int i=1;i<=steps;i++)
            {
                HoldPose next=from;next.position=Vector3.Lerp(from.position,target.position,(float)i/steps);
                if(!ClearTransition(accepted,next))break;
                accepted=next;
            }

            // Explicit yaw/tilt and the gentle pickup-upright correction may
            // still advance when every intermediate compound pose is clear.
            HoldPose rotationStart=accepted;
            float radius=0;
            foreach(var point in placementSamples)radius=Mathf.Max(radius,(point-Interaction.ScaledGrabLocalPoint).magnitude*from.scale);
            int required=Mathf.Max(1,Mathf.CeilToInt(radius*Quaternion.Angle(accepted.rotation,requestedRotation)*Mathf.Deg2Rad/.02f));
            for(int i=1;i<=Mathf.Min(64,required);i++)
            {
                HoldPose next=rotationStart;next.rotation=Quaternion.Slerp(rotationStart.rotation,requestedRotation,(float)i/required);
                if(!ClearTransition(accepted,next))break;
                accepted=next;
            }
            ApplyPreview(accepted);Physics.SyncTransforms();
            if(!ValidPlacement(held,out _)){ApplyPreview(from);Physics.SyncTransforms();accepted=from;return false;}
            Vector3 anchor=accepted.position+accepted.rotation*(Interaction.ScaledGrabLocalPoint*accepted.scale)-eye;
            accepted.depth=anchor.magnitude;accepted.direction=anchor.normalized;
            floorCarryApplied=true;
            return true;
        }

        bool TryCarrySupport(out Vector3 normal)
        {
            normal=Vector3.up;
            Bounds bounds=held.WorldBounds;
            Vector3 half=new Vector3(Mathf.Max(.006f,bounds.extents.x*.85f),.004f,Mathf.Max(.006f,bounds.extents.z*.85f));
            Vector3 origin=new Vector3(bounds.center.x,bounds.min.y+.04f,bounds.center.z);
            float closest=float.PositiveInfinity;bool found=false;
            foreach(var hit in Physics.BoxCastAll(origin,half,Vector3.down,Quaternion.identity,.10f,~0,QueryTriggerInteraction.Ignore))
            {
                var other=hit.collider;
                if(other==null||other==controller||other.GetComponentInParent<GalleryProp>()==held||
                    !PlacementSupport.IsUsableGround(other)||hit.normal.y<.70f)continue;
                float gap=bounds.min.y-hit.point.y;
                if(gap<-.006f||gap>.055f||hit.distance>=closest)continue;
                closest=hit.distance;normal=hit.normal;found=true;
            }
            return found;
        }

        bool IsSeparatingFloorContact(HoldShape shape,HoldPose from,HoldPose to,RaycastHit hit)
        {
            if(bottleBalance==null||held==null||!bottleBalance.IsNewPiece(held)||hit.collider==null||
                hit.distance>.006f||!PlacementSupport.IsUsableGround(hit.collider)||
                to.position.y<from.position.y-.000001f||Mathf.Abs(from.scale-to.scale)>.000001f||
                Quaternion.Angle(from.rotation,to.rotation)>.001f)return false;
            Quaternion orientation=from.rotation*shape.rotation;
            Vector3 half=shape.half*from.scale;
            float vertical=Mathf.Abs((orientation*Vector3.right).y)*half.x+
                Mathf.Abs((orientation*Vector3.up).y)*half.y+Mathf.Abs((orientation*Vector3.forward).y)*half.z;
            float bottom=(from.position+from.rotation*(shape.center*from.scale)).y-vertical;
            // Only a box wholly above this support may leave or slide along it.
            // A wall or an already embedded shape must still block the sweep.
            return bottom>=hit.collider.bounds.max.y-.002f;
        }

        void FinishContactCarry(HoldPose accepted)
        {
            ApplyPreview(accepted);Physics.SyncTransforms();
            invalid=!ValidPlacement(held,out invalidReason);
            PlacementBlocked=true;PlacementObstacle="support contact";
            if(!invalid){initialPlacement=false;Interaction.ConfirmConstrainedPlacement();}
            held.Highlight(true,invalid);lighting.Synchronize();
        }
    }
}
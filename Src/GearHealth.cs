using System.Collections;
using UnityEngine;

namespace AirborneCarrier
{
    public sealed partial class Palisade
    {
        void LinkGearHealth()
        {
            foreach(var truck in trucks.Values)
                if(truck.controller)truck.controller.onGearBreak+=WheelLost;
        }

        void UnlinkGearHealth()
        {
            foreach(var truck in trucks.Values)
                if(truck.controller)truck.controller.onGearBreak-=WheelLost;
        }

        void WheelLost(LandingGear wheel)
        {
            wheel.onGearBreak-=WheelLost;
            // The stripped controller ejects a second, invisible box on break.
            // Only the authored bogie and its convex hulls should collide.
            if(wheel.TryGetComponent<Collider>(out var box))
            {
                box.excludeLayers=~0;
                box.isTrigger=true;
            }
            if(!plane||!plane.LocalSim||!plane.networked)return;
            var part=wheel.GetComponentInParent<AeroPart>();
            if(part&&trucks.ContainsKey(part)&&!part.IsDetached())StartCoroutine(ReleaseTruck(part));
        }

        IEnumerator ReleaseTruck(AeroPart part)
        {
            // Wait until the suspension has removed its mass and unsubscribed
            // from OnDetach. Re-entering the break callback loses mass twice.
            yield return null;
            if(!plane||!plane.LocalSim||!plane.networked||!plane.rb||!part||part.IsDetached())yield break;
            Vector3 at=part.transform.position;
            plane.BreakPart(part.id,plane.rb.GetPointVelocity(at),at-transform.position);
        }
    }
}

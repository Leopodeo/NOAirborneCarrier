using UnityEngine;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    // Parked aircraft have no live Unit or Rigidbody. Count their dry masses at
    // the berths until release. A latched guest already has a body of its own.
    internal sealed partial class Bay
    {
        float carried;
        uint previous=uint.MaxValue;
        int previousLayout=-1;
        internal float DryCargo=>carried;
        internal bool UpdateCargo()
        {
            if(!type||!ship.parts[wall]||ship.parts[wall].IsDetached())return false;
            if(previous==inventory&&previousLayout==revision)return false;
            previous=inventory;previousLayout=revision;
            float total=0;
            var moment=Vector3.zero;
            var frame=ship.parts[wall];
            for(int i=0;i<capacity;i++)if(Loaded(i))
            {
                float dry=Berths.Dry(manifest[i].kind);
                total+=dry;
                moment+=dry*(center+berths[i].Local);
            }
            float empty=frame.mass-carried;
            frame.ModifyMass(total-carried);
            carried=total;
            var arm=Native.Get<Transform>(frame,"centerOfMass");
            if(arm&&frame.mass>0)
                arm.position=(frame.transform.position*empty+ship.transform.TransformPoint(moment/Max(1,total))*total)/frame.mass;
            return true;
        }
    }

    public sealed partial class Palisade
    {
        // The keel's initial mass includes 24 tonnes of service stores.
        float weighed=24000;
        internal void BalanceCargo()
        {
            if(!bound||!plane.rb||!plane.simplePhysics||plane.disabled||bays[0]==null)return;
            foreach(var b in bays)if(b.UpdateCargo())rebalance=true;
            if(Abs(weighed-magazine)>.1f)
            {
                parts["KEEL"].ModifyMass(magazine-weighed);
                weighed=magazine;
                rebalance=true;
            }
        }
    }
}

using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    internal sealed partial class Bay
    {
        readonly MovingPiece[,] lift=new MovingPiece[Berths.Limit,4];
        readonly Quaternion[] opened=new Quaternion[2];
        readonly Quaternion[] closed=new Quaternion[2];
        Vector3 payout;
        void Link()
        {
            for(int i=0;i<2;i++)closed[i]=ship.parts[hinges[i]].transform.localRotation;
            foreach(var item in ship.pieces)
            {
                if(item.slot>=0)
                {
                    // The original Blender stand-ins are replaced by actual aircraft draws.
                    if(item.slot/5==side&&item.surface)item.surface.enabled=false;
                    continue;
                }
                var shape=item.Shape;
                if(shape.part==wall&&shape.group=="12")
                {
                    int rail=Clamp(RoundToInt((27.07f-shape.center.z)/12),0,4);
                    int kind=item.name.StartsWith("Trolley ")?1:item.name.StartsWith("Pickup ")?2:item.name.StartsWith("Lines ")?3:-1;
                    if(kind>0)lift[rail,kind]=item;
                }
                if(shape.hull||shape.keys.Length<2)continue;
                int door=Array.IndexOf(hinges,shape.part);
                if(door>=0)opened[door]=shape.keys[shape.keys.Length-1].rotation;
            }
        }
        static float Ease(float x)=>x*x*(3-2*x);
        int installed=5;
        void ExtendTrolleys()
        {
            if(GameManager.IsHeadless)return;
            while(installed<capacity)
            {
                // Three light, shared-mesh fittings per new berth. No additional
                // aircraft instances, damage parts or rigidbodies for stored planes.
                for(int k=1;k<=3;k++)
                {
                    var model=lift[2,k];
                    if(!model||!model.surface)continue;
                    var m=UnityEngine.Object.Instantiate(model,model.transform.parent,false);
                    m.name="AC-91 "+label+" / carriage "+(installed+1)+"."+k;
                    m.Initialize(ship.transform);
                    m.origin=model.origin;m.neutral=model.neutral;
                    lift[installed,k]=m;
                }
                installed++;
            }
        }
        Vector3 Slide(int i)
        {
            if(!Usable(i))return Vector3.zero;
            var at=berths[i].Local;
            if(slot<0||index<=0||!Gate(slot,out _))return at;
            at.z=Lerp(at.z,travelPlan[slot][i],Ease(index));
            return at;
        }
        internal Vector3 Axis(int i)
        {
            var top=Slide(i);
            if(i!=slot)return center+top;
            float metres=Length*Ease(depth);
            // Maintain lane spacing through the hatch. Once clear, bring the
            // attachment to the common flight path below this bay.
            float settle=SmoothStep(0,1,InverseLerp(4.4f,20.8f,metres));
            return center+top*(1-settle)-Vector3.up*metres;
        }
        internal void Paint()
        {
            float angle=ship.travel[side]=Ease(open);
            // The four cables follow the pickup head to the incoming dorsal
            // fitting. Offset only the moving end, keeping the top rollers fixed.
            bool attached=guest&&stage>=Stage.Capture;
            bool chasing=guest&&stage==Stage.Approach&&depth>=.99f&&Error.y<1&&Abs(Error.x)<9&&Abs(Error.z)<21&&Closing.magnitude<15;
            var target=Vector3.zero;
            if(attached||chasing)
            {
                float extension=attached?1:1-InverseLerp(15,27,Error.magnitude);
                target=Vector3.ClampMagnitude(attached?Displacement:Error,24)*extension;
            }
            payout=Vector3.MoveTowards(payout,target,(attached?60:34)*Time.deltaTime);
            for(int i=0;i<2;i++)
            {
                var joint=ship.parts[hinges[i]];
                if(joint&&!joint.IsDetached())joint.transform.localRotation=closed[i]*Quaternion.Slerp(Quaternion.identity,opened[i],angle);
            }
            if(!ship.parts[wall]||ship.parts[wall].IsDetached())return;
            ExtendTrolleys();
            for(int i=0;i<installed;i++)
            {
                bool used=Usable(i)&&(Loaded(i)||i==slot);
                var p=Axis(i)-center;
                var top=Slide(i);
                float originZ=i<5?12*(2-i):0;
                var head=p+(i==slot?payout:Vector3.zero);
                if(used)head.y+=Hangar.Contact(manifest[i].kind)-(Loaded(i)?.36f*(1-(i==slot?Ease(depth):0)):0);
                for(int k=1;k<=3;k++)
                {
                    var item=lift[i,k];
                    if(!item||!item.surface)continue;
                    item.surface.enabled=used;
                    if(!used)continue;
                    var t=item.transform;
                    var rail=k==1?top:k==2?head:(head+top)*.5f;
                    t.localPosition=item.origin+rail-Vector3.forward*originZ;
                    if(k==1)Hangar.FitCarriage(item,berths[i].wide);
                    if(k==3)
                    {
                        Vector3 reach=Vector3.up*1.84f+top-head;
                        t.localScale=new Vector3(1,reach.magnitude/1.84f,1);
                        t.localRotation=Quaternion.FromToRotation(Vector3.up,reach)*item.neutral;
                    }
                }
            }
        }
    }
}

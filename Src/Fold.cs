using UnityEngine;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    // Aircraft-local hinges. The installed models supply all rendered surfaces.
    // The carrier changes only the draw matrices while a plane is on the lift.
    internal readonly struct FoldProfile
    {
        readonly string key;
        readonly float pivot,level,along,angle,sweep;
        internal bool CanFold=>angle!=0;
        internal bool FactoryHinge=>key=="UCAV1";
        internal int Groups=>key=="SmallFighter1"?3:1;
        internal FoldProfile(string model,float x,float y,float z,float degrees,float slope=0)
        {key=model;pivot=x;level=y;along=z;angle=degrees;sweep=slope;}
        internal static FoldProfile For(AircraftDefinition d)
        {
            if(d)switch(d.jsonKey)
            {
                case "UCAV1":return new FoldProfile(d.jsonKey,1.37f,-.06f,-1.10f,90);
                // Axis in the Vortex wing box, 10 cm below its upper skin.
                // The hinge runs forward and outboard along the panel joint.
                case "SmallFighter1":return new FoldProfile(d.jsonKey,2.35f,-.15f,-2.05f,95,.21f);
            }
            return default;
        }
        // The wing clears the other lane before opening. Use actual lift
        // travel in metres so motion reverses smoothly on a rejected launch.
        internal static float AtDrop(float metres)=>1-SmoothStep(0,1,InverseLerp(6.6f,20.1f,metres));

        // A signed group follows the part hierarchy, including slats, flaps
        // and mounted stores. Port is negative. 1 = panel, 2/3 = inner/outer
        // swivelling rack. A whole store and its pylon always move together.
        internal int Side(Transform item,Transform fuselage)
        {
            if(!CanFold)return 0;
            for(var t=item;t&&t!=fuselage;t=t.parent)
            {
                var name=t.name;
                if(key=="UCAV1")
                {
                    if(name=="wing_L")return -1;
                    if(name=="wing_R")return 1;
                }
                else if(key=="SmallFighter1")
                {
                    if(name=="pylon_L")return -2;
                    if(name=="pylon_R")return 2;
                    if(name=="pylon_LL")return -3;
                    if(name=="pylon_RR")return 3;
                    if(name=="wing2a_L"||name=="wing2b_L")return -1;
                    if(name=="wing2a_R"||name=="wing2b_R")return 1;
                }
            }
            return 0;
        }
        internal Matrix4x4 Hinge(int side,float fold,float already=0)
        {
            if(side==0||!CanFold||fold<=0)return Matrix4x4.identity;
            int sign=side<0?-1:1;
            var at=new Vector3(sign*pivot,level,along);
            var axis=new Vector3(sign*sweep,0,1).normalized;
            float degrees=sign*(angle-already)*Clamp01(fold);
            var turn=Quaternion.AngleAxis(degrees,axis);
            if(Abs(side)>1)
            {
                // The pylon pin rides the moving wing, while its swivel keeps
                // long loads parallel to the longitudinal axis of the bay.
                var pin=Abs(side)==2?new Vector3(sign*2.567f,-.277f,-2.05f):
                    new Vector3(sign*4.066f,-.253f,-2.53f);
                var target=at+turn*(pin-at);
                var roll=Quaternion.AngleAxis(degrees,Vector3.forward);
                return Matrix4x4.TRS(target-roll*pin,roll,Vector3.one);
            }
            return Matrix4x4.TRS(at-turn*at,turn,Vector3.one);
        }

        // The Q-4D prefab is delivered folded. Its own FoldingWing components
        // extend the first time the real unit spawns. Preserve that transition.
        internal Matrix4x4 Preview(int side,float fold)=>FactoryHinge?Matrix4x4.identity:Hinge(side,fold);
    }

    internal sealed partial class Bay
    {
        FoldedGuest folded;
        bool unavailable;
        internal void RestoreWings()
        {
            folded?.Restore();
            folded=null;
        }
        internal void FoldGuest()
        {
            if(GameManager.IsHeadless||!guest||guest.disabled||stage<Stage.Hoist||!ship||!carrier)
            {RestoreWings();unavailable=false;return;}
            if(unavailable)return;
            var profile=FoldProfile.For(guest.definition);
            var cm=CameraStateManager.i;
            if(!profile.CanFold||cm&&(cm.transform.position-ship.transform.position).sqrMagnitude>1000*1000)
            {RestoreWings();return;}
            float drop=Ease(depth)*Length;
            // A client-owned latch is damped between host samples. Keep its
            // wing motion on the actual carriage rather than the sample clock.
            if(guest.LocalSim&&latch)drop=-ship.transform.InverseTransformPoint(guest.transform.position).y;
            float fold=FoldProfile.AtDrop(drop);
            if(fold<=.0001f){RestoreWings();return;}
            if(folded!=null&&folded.plane!=guest)RestoreWings();
            try
            {
                if(folded==null)folded=new FoldedGuest(guest,profile);
                folded.Display(stage,fold);
            }
            catch(System.Exception e)
            {
                // Incompatible third-party renderers must not take away the
                // pilot's wings or interrupt the lift and release controls.
                RestoreWings();unavailable=true;
                Plugin.Fault("Restored stock wing rendering. "+e);
            }
        }
    }
}

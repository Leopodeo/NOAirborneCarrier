using UnityEngine;
using static AirborneCarrier.Native;

namespace AirborneCarrier
{
    internal sealed partial class Airframe
    {
        // These are actual UnitParts. Damage, replication and repair use the
        // game's normal part IDs. Leave cockpit raster indices at their original
        // 52 entries, with the ten equipment readouts on the systems pages.
        AeroPart Module(string key,string parent,Vector3 position,float mass)
        {
            var host=stations[parent];
            var section=new Assets.Section{key=key,parent=parent,pivot=position,role="Equipment"};
            var part=Point(host.transform,key,position).gameObject.AddComponent<AeroPart>();
            stations.Add(key,part);
            Configure(section,part);
            // Reassign installed equipment mass already accounted for on the
            // parent. C-RAM adds its own gun and loaded drum in CramBattery.
            host.mass-=mass;
            part.mass=mass;
            part.dragArea=0;
            // Do not detach invisible debris from the embedded electronics.
            // A disabled module stays bolted to its hull until its parent breaks.
            Set(part,"structuralThreshold",-10000f);
            Set(part,"streamlining",0f);
            return part;
        }

        void Housing(AeroPart part,Vector3 center,Vector3 size)
        {
            var c=part.gameObject.AddComponent<BoxCollider>();
            c.center=part.transform.InverseTransformPoint(center);
            c.size=size;
            c.sharedMaterial=shell;
        }

        void EquipmentSections()
        {
            for(int i=0;i<4;i++)
            {
                bool port=i<2;
                var pad=new Vector3(port?-85:85,(i&1)==0?2.22f:-1.60f,-22);
                Module("CRAM."+(i+1),port?"MID.P":"MID.S",pad,120);
                var center=(VlsArt.Pivot(i,0)+VlsArt.Pivot(i,3))*.5f;
                var mag=Module("VLS."+(i+1),"KEEL",center-Vector3.up*2.7f,2700);
                // Each bearing follows the curved top skin. Four distinct
                // boxes per bank keep the metal between adjacent banks intact.
                for(int wheel=0;wheel<4;wheel++)
                    Housing(mag,VlsArt.Pivot(i,wheel)-Vector3.up*2.58f,new Vector3(3.02f,5.63f,2.88f));
            }

            // Cover the laser pedestals, clear of the actual optical origins.
            // The directed beam must never intersect its own collision shape.
            var dorsal=new Vector3(0,11.38f,35);
            var belly=new Vector3(0,-6.50f,47);
            Housing(Module("LASER.1","KEEL",dorsal,850),dorsal,new Vector3(3.08f,1.52f,3.38f));
            Housing(Module("LASER.2","BOW",belly,850),belly,new Vector3(3.08f,1.52f,3.38f));
        }
    }
}

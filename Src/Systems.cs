using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using NuclearOption.SavedMission;
using HarmonyLib;
using U=UnityEngine.Object;
using static AirborneCarrier.Native;

namespace AirborneCarrier
{
    internal sealed partial class Airframe
    {
        AeroPart Engine(Assets.Section section,AeroPart parent)
        {
            // Use installed engine systems and audio. The engine surfaces, fan and
            // fairings come from the AC-91, with individual intake and nozzle datums.
            var mount=U.Instantiate(jet.gameObject,parent.transform,false);
            var p=mount.GetComponent<AeroPart>();
            var id=section.key.Substring(7);
            mount.transform.position=section.pivot;
            mount.transform.rotation=Quaternion.identity;
            foreach(var r in mount.GetComponentsInChildren<MeshRenderer>(true))StripSurface(r.transform);
            var fan=mount.GetComponentInChildren<Turbofan>(true);
            var nozzle=mount.GetComponentInChildren<JetNozzle>(true);
            fan.name="TF-91 "+id;
            fan.transform.position=section.pivot;
            nozzle.name="Nozzle "+id;
            nozzle.transform.position=Assets.Anchors["Exhaust."+id];
            nozzle.transform.rotation=Quaternion.identity;
            var point=Get<Transform>(fan,"reverseThrustTransform");
            if(point)point.position=section.pivot;
            Set(fan,"part",p);Set(nozzle,"part",p);
            // The donor can subscribe to several structural sections. With a
            // dedicated core a hit must be charged exactly once, and zero core
            // HP must stop thrust even if the casing hasn't broken away yet.
            var inputType=Field(fan,"criticalParts").FieldType.GetElementType();
            var input=Activator.CreateInstance(inputType,true);
            Set(input,"part",p);Set(input,"threshold",100f);Set(input,"weight",1f);
            var critical=Array.CreateInstance(inputType,1);
            critical.SetValue(input,0);
            Set(fan,"criticalParts",critical);
            ClearArray(fan,"rotators");ClearArray(fan,"reverseThrustAnimators");
            // Number left to right in the same order used by the engine display.
            int number=(id[0]=='P'?0:4)+int.Parse(id.Substring(2));
            Set(fan,"failureMessage","ENGINE "+number+" FIRE");
            var warning=reference.GetComponentsInChildren<Turbofan>(true).FirstOrDefault(f=>Get<string>(f,"failureMessage")=="ENGINE "+number+" FIRE");
            Set(fan,"failureMessageAudio",warning?Get<AudioClip>(warning,"failureMessageAudio"):null);
            Set(fan,"fuelConsumptionMax",4.55f);
            Set(fan,"fuelConsumptionMin",.36f);
            Set(fan,"turbineAudioBasePitch",1.14f);
            Set(fan,"turbineAudioPitchRange",.43f);Set(fan,"turbineAudioVolume",.19f);
            Set(fan,"spoolRate",420f);
            Set(fan,"speedThrust",new AnimationCurve(new Keyframe(0,1.0f),new Keyframe(162,.96f),new Keyframe(221,.76f),new Keyframe(310,.05f)));
            fan.staticThrust=668000;
            motors.Add(fan);
            return p;
        }
        void Tank(AeroPart part,float capacity)
        {
            var tank=part.GetComponent<FuelTank>();
            if(!tank)
            {
                tank=part.gameObject.AddComponent<FuelTank>();
                CopyFields(reference.GetComponent<FuelTank>(),tank,"leakEffect","fireEffect","fireball","leakThreshold","ignitionPierceMin","ignitionPierceMax","ignitionBlastMin","ignitionBlastMax","ruptureGMin","ruptureGMax");
            }
            Set(tank,"part",part);Set(tank,"fuelCapacity",capacity);tank.fuelMass=0;
            Set(tank,"connectedTanks",Array.Empty<FuelTank>());
            Set(tank,"fireIntensity",3.1f);Set(tank,"leakPerHP",4f);Set(tank,"maxLeakRate",210f);
        }
        void Undercarriage(string id,AeroPart part)
        {
            bool nose=id.EndsWith("NOSE"),outboard=id.EndsWith("MAIN");
            var source=reference.GetComponentsInChildren<LandingGear>(true).First(x=>Get<bool>(x,"steering")==nose);
            var donorHinge=Get<Transform>(source,"gearHinge");
            var hinge=U.Instantiate(donorHinge.gameObject,part.transform,false).transform;
            hinge.name="Truck "+id;
            hinge.localPosition=Vector3.zero;hinge.localRotation=Quaternion.identity;
            foreach(var m in hinge.GetComponentsInChildren<MeshRenderer>(true))
            {
                U.DestroyImmediate(m);
            }
            foreach(var f in hinge.GetComponentsInChildren<MeshFilter>(true))U.DestroyImmediate(f);
            var gear=hinge.GetComponentInChildren<LandingGear>(true);
            gear.name="Suspension "+id;
            foreach(var l in hinge.GetComponentsInChildren<Light>(true))l.gameObject.SetActive(false);
            float travel=2.35f;
            float radius=nose?.94f:1.11f;
            float bottom=-13.6f;
            var point=part.transform.position;
            gear.transform.position=new Vector3(point.x,bottom+travel,point.z);
            gear.transform.rotation=Quaternion.identity;
            var bogie=Get<GameObject>(gear,"unsprung").transform;
            bogie.position=new Vector3(point.x,bottom+radius,point.z);bogie.rotation=Quaternion.identity;
            var wheels=Get<Transform[]>(gear,"wheels");
            foreach(var wheel in wheels)wheel.localPosition=Vector3.zero;
            Set(gear,"aircraft",a);Set(gear,"attachedPart",part);
            Set(gear,"gearHinge",hinge);Set(gear,"castPoint",gear.transform);
            Set(gear,"bumpStop",gear.gameObject);Set(gear,"strutRotationTransform",bogie);
            Set(gear,"hingeBaseAngles",Vector3.zero);Set(gear,"hingeFoldMotion",Vector3.zero);
            Set(gear,"movingParts",Array.Empty<GearPart>());ClearArray(gear,"joints");
            Set(gear,"gearDoors",new List<LandingGear.GearDoor>());
            Set(gear,"foldDegrees",nose?90f:-90f);Set(gear,"foldSpeed",18f);
            Set(gear,"wheelRadius",radius);Set(gear,"suspensionTravel",travel);
            Set(gear,"springRate",nose?7400000f:17200000f);
            Set(gear,"contactArea",nose?2.45f:6.4f);
            Set(gear,"dampingRate",nose?810000f:1860000f);
            Set(gear,"extendedDrag",nose?5f:9f);Set(gear,"maxCompression",1.16f);
            Set(gear,"rollingResistance",.018f);Set(gear,"mass",nose?2550f:4650f);
            Set(gear,"steeringLock",nose?35f:0f);
            Set(gear,"gearCollider",gear.GetComponent<Collider>());
            gear.GetComponent<Collider>().enabled=false;
        }
        void ConfigureSystems()
        {
            var b=stations["BOW"].transform;
            var c=a.targetCam;
            var nose=stations["NOSE"].transform;
            Transform origin=Point(nose,"Chin EOTS",new Vector3(0,-2.62f,81.7f));
            Set(c,"camMountForward",origin);Set(c,"currentMount",origin);
            Set(c,"camMountRear",Point(stations["STERN"].transform,"Stern EOTS",new Vector3(0,-1.02f,-45)));
            var landing=Point(nose,"Runway sight",new Vector3(0,-6.8f,61.2f));
            landing.rotation=Quaternion.Euler(6.5f,0,0);
            Set(c,"camMountLanding",landing);
            Set(c,"targetScreenRenderer",null);
            for(int i=0;i<a.pilots.Length;i++)
            {
                var pilot=a.pilots[i];
                pilot.transform.position=i<2?new Vector3(i==0?-.805f:.805f,4.67f,66.024f):new Vector3(1.34f,4.72f,61.18f);
                var escape=Point(b,"Escape "+i,new Vector3(i==0?-4.1f:4.1f,5.3f,62.2f));
                Set(pilot,"escapePoint",escape);
            }
            var autopilot=b.GetComponent<AutopilotPlane>();
            Set(autopilot,"bankLimit",32f);
            var eject=a.GetComponent<FlareEjector>();
            int k=0;
            foreach(var p in Get<FlareEjector.EjectionPoint[]>(eject,"ejectionPoints"))
            {
                int side=k%2==0?1:-1;
                p.part=stations[(k<2?"MID.":"PLENUM.")+(side==1?"S":"P")];
                p.transform=Point(p.part.transform,"Flare chute "+k,new Vector3(side*(k<2?92:52),-2.9f,k<2?-35:-25));
                p.transform.rotation=Quaternion.Euler(45,side*125,0);k++;
            }
            foreach(var pair in stations.Where(z=>z.Key.StartsWith("GEAR.")))Undercarriage(pair.Key,pair.Value);
            Armament();
        }
    }

    // Articulating bogies have several child shapes on a single native gear part.
    public sealed class GearHit:MonoBehaviour,IDamageable
    {
        public AeroPart part;
        public void TakeDamage(float p,float b,float a,float f,float impact,PersistentID dealer)=>part.TakeDamage(p,b,a,f,impact,dealer);
        public void ApplyDamage(float p,float b,float f,float i)=>part.ApplyDamage(p,b,f,i);
        public void TakeShockwave(Vector3 o,float p,float power)=>part.TakeShockwave(o,p,power);
        public void Break(Vector3 v,Vector3 r)=>part.Break(v,r);
        public ArmorProperties GetArmorProperties()=>part.GetArmorProperties();
        public Unit GetUnit()=>part.parentUnit;
        public float GetMass()=>part.mass;
        public Transform GetTransform()=>part.transform;
    }
}

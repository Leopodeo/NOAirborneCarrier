using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using NuclearOption.SavedMission;
using HarmonyLib;
using Mirage;
using U=UnityEngine.Object;
using static AirborneCarrier.Native;

namespace AirborneCarrier
{
    // Build an independent, inactive template. No stock object, asset,
    // component, definition, mount or serialized aircraft file is modified.
    internal sealed partial class Airframe
    {
        readonly AircraftDefinition def;
        readonly Encyclopedia catalogue;
        readonly Dictionary<string,AeroPart> stations=new Dictionary<string,AeroPart>();
        readonly List<MeshRenderer> exterior=new List<MeshRenderer>(),inside=new List<MeshRenderer>();
        readonly List<Turbofan> motors=new List<Turbofan>();
        readonly Dictionary<string,Transform> lift=new Dictionary<string,Transform>();
        readonly List<Transform> retained=new List<Transform>();
        Aircraft a,reference;
        Transform t;
        AeroPart master,jet;
        PhysicsMaterial shell;
        public Airframe(AircraftDefinition definition,Encyclopedia library){def=definition;catalogue=library;}
        internal void Build(Aircraft controller)
        {
            reference=controller;
            var library=new GameObject("AC-91 / aircraft templates");
            library.SetActive(false);
            U.DontDestroyOnLoad(library);
            try
            {
                var obj=U.Instantiate(reference.gameObject,library.transform,false);
                obj.name=Plugin.Key;
                a=obj.GetComponent<Aircraft>();
                t=obj.transform;
                t.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
                ((Unit)a).definition=def;
                def.unitPrefab=obj;
                var identity=obj.GetComponent<NetworkIdentity>();
                identity.PrefabHash=Plugin.AircraftHash;
                master=a.GetComponent<AeroPart>();
                shell=master.GetComponent<Collider>().sharedMaterial;
                jet=Get<AeroPart>(reference.GetComponentInChildren<Turbofan>(true),"part");
                if(!jet)throw new InvalidOperationException("Missing native turbofan mount");
                retained.AddRange(t.Cast<Transform>());
                var front=(AeroPart)a.cockpit;
                front.transform.SetParent(t,false);
                front.transform.SetLocalPositionAndRotation(new Vector3(0,1.8f,44),Quaternion.identity);
                var nose=a.targetCam.GetComponent<AeroPart>();
                nose.transform.SetParent(front.transform,false);
                nose.transform.position=Assets.Anchors["Radar.origin"];
                stations.Add("KEEL",master);stations.Add("BOW",front);stations.Add("NOSE",nose);
                RemoveOldParts(front,nose);
                foreach(var section in Assets.Sections)
                {
                    if(!stations.TryGetValue(section.key,out var part))
                    {
                        var parent=stations[section.parent];
                        if(section.key.StartsWith("ENGINE."))part=Engine(section,parent);
                        else part=Point(parent.transform,section.key,section.pivot).gameObject.AddComponent<AeroPart>();
                        stations.Add(section.key,part);
                    }
                    if(part!=master)part.name=section.key;
                    Configure(section,part);
                }
                ConfigureSystems();
                EquipmentSections();
                foreach(var item in retained)
                    if(item&&item.parent==t&&item!=front.transform&&item.name!="contactSparks"&&item.name!="AircraftAudio"&&item.name!="UnderTerrainCheckPoint")
                        U.DestroyImmediate(item.gameObject);
                // This cockpit uses the AC-91's pressure seats. Retain the game's crew
                // and their capsule hit volumes, without an extra seat at each station.
                foreach(var pilot in a.pilots)
                {
                    var seat=pilot.transform.Find("EjectionSeat");
                    if(seat)U.DestroyImmediate(seat.gameObject);
                }
                var particles=t.GetComponent<SetGlobalParticles>();
                if(particles)Set(particles,"systems",t.GetComponentsInChildren<ParticleSystem>(true)
                    .Where(x=>x.name=="contactSparks"||x.name.StartsWith("wheel")).ToList());
                CreateShapes();
                CramBattery.Build(catalogue,stations);
                Lighting();
                StatusOverlay(library.transform);
                var engineSources=motors.Select(m=>m.gameObject).ToArray();
                var power=a.GetComponent<PowerSupply>();
                Set(power,"powerSources",engineSources);
                Set(power,"maxCharge",950f);Set(power,"maxPower",280f);
                Set(a,"nozzles",motors.Select(x=>x.GetComponentInParent<AeroPart>(true).GetComponentInChildren<JetNozzle>(true)).ToArray());
                Set(a,"flightSoundVolume",.89f);
                Set(a,"turbineAirBasePitch",.38f);
                Set(a,"turbineAirPitchRange",.53f);
                Set(a,"cockpitRenderers",inside.Cast<Renderer>().ToArray());
                Set(a,"exteriorRenderers",exterior.Cast<Renderer>().ToArray());
                Set(a,"canopies",Array.Empty<Canopy>());
                ClearArray(a,"groundEquipment");Get<List<AudioSource>>(a,"dopplerSounds").Clear();
                a.cockpitViewPoint=Point(front.transform,"Captain eye",Assets.Anchors["Camera.Pilot"]);
                a.cockpitViewPoint.rotation=Quaternion.Euler(7,0,0);
                // Mirroring and UV/normal work are complete. Keep collision
                // meshes readable for PhysX, plus cabin shells for Liner().
                foreach(var sh in Assets.Shapes)
                {
                    if(sh.hull||sh.group=="04")continue;
                    if(sh.regular&&sh.regular.isReadable)sh.regular.UploadMeshData(true);
                    if(sh.torn&&sh.torn.isReadable)sh.torn.UploadMeshData(true);
                }
                LaserBattery.Prepare(obj,catalogue);
                var ship=obj.AddComponent<Palisade>();
                // Reference the installed startup layout only. The flight displays
                // and the film are AC-91 assets, including on the cloned aircraft.
                var station=reference.GetComponentInChildren<Cockpit>(true);
                var panel=station?Get<GameObject>(station,"tacScreenUIPrefab"):null;
                if(panel)ship.bootLayout=panel.GetComponentInChildren<BootHandler>(true);
                obj.SetActive(true);
                if(obj.GetComponentsInChildren<AeroPart>(true).Length!=Assets.Sections.Count+10)throw new InvalidOperationException("Bad section count");
            }
            catch{U.Destroy(library);throw;}
        }
        static void StripSurface(Transform root,bool keepRenderer=false)
        {
            foreach(var c in root.GetComponents<Collider>())U.DestroyImmediate(c);
            if(!keepRenderer&&root.TryGetComponent<MeshRenderer>(out var r))U.DestroyImmediate(r);
            if(root.TryGetComponent<MeshFilter>(out var mf)){if(keepRenderer)mf.sharedMesh=null;else U.DestroyImmediate(mf);}
        }
        void RemoveOldParts(AeroPart front,AeroPart nose)
        {
            StripSurface(t);StripSurface(front.transform);StripSurface(nose.transform);
            if(t.TryGetComponent<NavLights>(out var nav))U.DestroyImmediate(nav);
            if(front.TryGetComponent<LODGroup>(out var oldLod))U.DestroyImmediate(oldLod);
            foreach(var child in front.transform.Cast<Transform>().ToArray())
            {
                if(child==nose.transform||child.TryGetComponent<Pilot>(out _)||child.name.StartsWith("escapePoint"))continue;
                if(child.TryGetComponent<CockpitWarningLights>(out var lamps))
                {
                    a.cockpitWarningLights=lamps;
                    foreach(var mr in child.GetComponentsInChildren<MeshRenderer>(true))StripSurface(mr.transform,true);
                    continue;
                }
                U.DestroyImmediate(child.gameObject);
            }
            foreach(var child in nose.transform.Cast<Transform>().ToArray())
                if(child.name!="targetCamPoint")U.DestroyImmediate(child.gameObject);
        }
        // One shot can cross several of the keel's 18 convex hulls. Use the
        // game's own penetration, blast and fire terms before it checks for
        // a critical kill. HP, repairs and joint strength stay on the 0..100 scale.
        // Each section needs a separate object: delayed fuses temporarily zero
        // blastArmor on the penetrated part.
        static ArmorProperties Protection(string role)
        {
            ArmorProperties Plate(float pierce,float tolerance,float blast,float shock,float fire)
                =>new ArmorProperties{pierceArmor=pierce,pierceTolerance=tolerance,
                    blastArmor=blast,blastTolerance=shock,fireTolerance=fire};
            switch(role)
            {
                // Protect the central load path against one light missile.
                // Shelters, aircraft systems and the outer wing are much softer.
                case "KEEL":   return Plate(165,250,140,28,4.5f);
                case "BOW":    return Plate(145,154,115,29,3);
                case "PLENUM": return Plate(76,54,72,26,2);
                case "BAY":    return Plate(92,75,85,32,2.5f);
                case "STERN":  return Plate(90,68,85,31,2);
                case "ROOT":   return Plate(86,64,80,32,2);
                case "MID":    return Plate(52,42,60,19,1.5f);
                case "NOSE":   return Plate(50,35,52,16,1.5f);
                case "OUT":
                case "FIN":    return Plate(36,29,44,12,1.3f);
                case "ENGINE": return Plate(22,14,32,6,1);
                case "LASER":  return Plate(16,10,26,4,1);
                case "CRAM":   return Plate(32,14,34,6,1);
                case "VLS":    return Plate(48,22,45,11,1.4f);
                case "HATCH":  return Plate(36,25,48,14,1.25f);
                default:       return Plate(15,14,40,5,1);
            }
        }
        void CreateShapes()
        {
            var helpers=new List<MovingPiece>();
            foreach(var sh in Assets.Shapes)
            {
                var parent=sh.part=="STORE"?master:stations[sh.part];
                bool joint=sh.part.StartsWith("HATCH.")||parent.GetComponent<ControlSurface>()!=null;
                if(sh.hull&&!sh.part.StartsWith("GEAR."))
                {
                    if(EngineVolumes(sh,parent))continue;
                    // The native damage lookup resolves the component on the same transform.
                    // Bake the local rest offset into collision vertices, not into the section pivot.
                    var hit=parent.gameObject.AddComponent<MeshCollider>();
                    var mesh=U.Instantiate(sh.regular);
                    var vertices=mesh.vertices;
                    for(int i=0;i<vertices.Length;i++)vertices[i]=parent.transform.InverseTransformPoint(vertices[i]+sh.center);
                    mesh.vertices=vertices;mesh.RecalculateBounds();
                    hit.convex=true;hit.sharedMesh=mesh;hit.sharedMaterial=shell;
                    continue;
                }
                int copies=sh.part=="STORE"?10:1;
                for(int index=0;index<copies;index++)
                {
                    string key=sh.part;
                    var location=sh.center;
                    if(copies==10)
                    {
                        string slot=(index<5?"P":"S")+"."+((index%5)+1).ToString("00");
                        key="BAY."+slot.Substring(0,1);parent=stations[key];
                        location+=Assets.Anchors["Cradle."+slot]-Assets.Anchors["Cradle.S.01"];
                    }
                    var holder=Point(parent.transform,sh.name,location);
                    holder.rotation=Quaternion.identity;
                    if(sh.hull)
                    {
                        void HitShape(Mesh mesh)
                        {
                            var collider=holder.gameObject.AddComponent<MeshCollider>();
                            collider.convex=true;collider.sharedMesh=mesh;collider.sharedMaterial=shell;
                            collider.excludeLayers=(int)PhysicsLayers.StaticsMask|(int)PhysicsLayers.ShipsMask;
                        }
                        if(sh.name.Contains("levelling joint"))
                        {
                            // Separate wheel rows leave the native centreline suspension
                            // ray clear throughout the stroke, including under compression.
                            foreach(int half in new[]{-1,1})
                            {
                                var mesh=U.Instantiate(sh.regular);var vertices=mesh.vertices;
                                float x=mesh.bounds.center.x;
                                for(int j=0;j<vertices.Length;j++)
                                    vertices[j].x=x+(vertices[j].x-x)*.43f+half*.77f;
                                mesh.vertices=vertices;mesh.RecalculateBounds();HitShape(mesh);
                            }
                        }
                        else HitShape(sh.regular);
                        holder.gameObject.AddComponent<GearHit>().part=parent;
                    }
                    else
                    {
                        holder.gameObject.AddComponent<MeshFilter>().sharedMesh=sh.regular;
                        var r=holder.gameObject.AddComponent<MeshRenderer>();
                        r.sharedMaterials=sh.materials;
                        if(sh.name.Contains("exterior only"))exterior.Add(r);
                        if(sh.group=="04"&&!sh.name.Contains("exterior only"))Liner(holder,sh.regular);
                        if(sh.group=="10")inside.Add(r);
                        if(sh.group=="10")
                        {
                            r.enabled=false;
                            if(sh.materials.Any(m=>m.name=="AC-91 canopy interior"))holder.gameObject.layer=PhysicsLayers.Cockpit;
                        }
                        if(sh.group=="21"||sh.group=="22")r.enabled=false;
                        if(sh.group=="10"||sh.group=="05"||sh.group=="09")r.shadowCastingMode=ShadowCastingMode.Off;
                    }
                    var mark=holder.gameObject.AddComponent<MovingPiece>();
                    mark.index=Assets.Shapes.IndexOf(sh);
                    mark.slot=copies==10?index:-1;
                    mark.owner=parent;helpers.Add(mark);
                }
            }
            foreach(var p in stations.Values)
            {
                // The authored skins live on child renderers. Palisade.Hit
                // updates every slot through a property block, so keep the
                // stock renderer list empty to avoid material clones.
                var mat=new DamageMaterial{indices=Array.Empty<byte>(),threshold=100};
                Set(p,"damageMaterial",mat);
            }
        }
        void Configure(Assets.Section section,AeroPart p)
        {
            var id=section.key;
            var tr=p.transform;
            bool main=p==master;
            if(!main)tr.position=section.pivot;
            p.parentUnit=a;p.rb=t.GetComponent<Rigidbody>();
            p.hitPoints=100;
            if(!main)CopyFields(master,p,"hitSound","impactDamage","disintegrationEffects");
            Set(p,"disintegrateObjects",Array.Empty<GameObject>());
            Set(p,"criticalPart",main||id=="BOW");
            Set(p,"integrityThreshold",float.MinValue);
            Set(p,"structuralThreshold",main?-160f:-18f);
            Set(p,"streamlining",main?0f:4f);
            Set(p,"airfoil",-1);
            Set(p,"airflowChanneling",0f);
            Set(p,"centerOfLift",Vector3.zero);
            Set(p,"connectedAnchor",null);
            p.GetDamageEffects().Clear();
            Vector3 massAt=section.pivot,pressureAt=section.pivot;
            float mass=8000,area=0,drag=.3f,incidence=1.65f;
            float side=id.Contains(".P")?-1:1;
            var role=id.Split('.')[0];
            Set(p,"armorProperties",Protection(role));
            float fuel=0;
            switch(role)
            {
                case "KEEL": mass=306000;massAt=new Vector3(0,.3f,6f);area=1180;pressureAt=new Vector3(0,0,16);drag=33;fuel=80000;break;
                case "BOW": mass=106500;massAt=new Vector3(0,1,51);area=410;pressureAt=massAt;drag=7;break;
                case "NOSE":mass=13100;massAt=new Vector3(0,0,75);area=38;drag=4;break;
                case "STERN":mass=73000;massAt=new Vector3(0,.15f,-34);area=410;drag=5;break;
                case "PLENUM":mass=105000;massAt=new Vector3(side*41,1,2);area=1160;pressureAt=new Vector3(side*42,1,9);drag=15;fuel=62000;break;
                case "ROOT":mass=55000;massAt=new Vector3(side*70,0,-12);area=570;pressureAt=new Vector3(side*70,0,-8);drag=3.8f;fuel=82000;break;
                case "MID":mass=39000;massAt=new Vector3(side*92,0,-29);area=392;pressureAt=new Vector3(side*92,0,-25);drag=2.2f;fuel=46000;break;
                case "OUT":mass=14600;massAt=new Vector3(side*115,2,-47);area=135;pressureAt=massAt;drag=.9f;fuel=10000;break;
                case "TIP":mass=1890;area=14;drag=.19f;break;
                case "FIN": mass=10500;area=156;massAt=new Vector3(side*59,8,-33);pressureAt=massAt;drag=1.8f;break;
                case "BAY":mass=51800;area=520;pressureAt=new Vector3(side*14,0,13);drag=3;break;
                case "ENGINE":mass=16500;drag=3.6f;break;
                case "GEAR":mass=id.EndsWith(".NOSE")?7600:11900;drag=.1f;break;
                case "HATCH":mass=4900;massAt.x=side*14.3f;drag=.18f;break;
                case "PITCH":mass=4500;area=104;drag=.18f;break;
                case "FLAP":mass=4220;area=48;drag=.3f;break;
                case "ELEVON":mass=2410;area=id.EndsWith("11")?27:44;drag=.2f;break;
                case "RUDDER":mass=2400;area=60;drag=.3f;break;
            }
            p.mass=mass;p.SetWingArea(area);p.dragArea=drag;
            if(section.role=="Control surface")
            {
                var g=Assets.Shapes.First(x=>x.part==id&&!x.hull);
                Vector3 x=g.axis;
                if(role=="RUDDER"?x.y<0:x.x<0)x=-x;
                tr.rotation=Quaternion.FromToRotation(Vector3.right,x);
                var control=tr.gameObject.AddComponent<ControlSurface>();
                Set(control,"visibleMesh",tr.gameObject);Set(control,"attachedSurface",p);
                Set(control,"flap",role=="FLAP");
                Set(control,"pitchRange",role=="PITCH"?-21f:role=="ELEVON"?-6f:role=="FLAP"?8f:0f);
                Set(control,"yawRange",role=="RUDDER"?-24f:0f);
                Set(control,"rollRange",role=="ELEVON"?side*24:role=="FLAP"?side*7:0f);
                Set(control,"servoSpeed",role=="FLAP"?2.2f:23f);
                incidence=0;
            }
            if(area>0&&incidence!=0&&role!="FIN"&&role!="NOSE")pressureAt.z-=5.9f;
            Transform normal=Point(tr,"Pressure centre",pressureAt);
            normal.rotation=role=="RUDDER"||role=="FIN"?Quaternion.Euler(0,0,90):Quaternion.Euler(-incidence,0,0);
            lift[id]=normal;Set(p,"liftNormal",normal);
            Set(p,"centerOfMass",Point(tr,"Mass",massAt));
            var parent=main?null:stations[section.parent];
            p.Joints=main?Array.Empty<PartJoint>():new[]{new PartJoint{connectedPart=parent,breakForce=mass*88,breakTorque=mass*39,anchor=tr}};
            if(fuel>0)Tank(p,fuel);
        }
    }
}

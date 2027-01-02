using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace AirborneCarrier
{
    // Reference the installed surfaces at render time. There is no substitute
    // aircraft, flight model or persistent copy of an aircraft mesh or material.
    internal sealed class LiftPreview
    {
        readonly struct Draw
        {
            internal readonly Matrix4x4 at,stowed;
            internal readonly Mesh mesh;
            internal readonly int index,side;
            internal readonly Material paint;
            internal readonly bool first,overrideHP;
            internal Draw(Mesh geometry,int i,Material m,Matrix4x4 pose,int direction,FoldProfile profile,bool start)
            {
                mesh=geometry;index=i;paint=m;at=pose;side=direction;
                stowed=side==0?pose:profile.Preview(side,1)*pose;
                first=start;
                overrideHP=m.HasProperty(hitPoints)&&m.GetFloat(hitPoints)!=100f;
            }
        }
        readonly List<Draw> hull=new List<Draw>(128),farHull=new List<Draw>(48),stores=new List<Draw>(36);
        readonly HashSet<Renderer> pylons=new HashSet<Renderer>();
        internal readonly AircraftDefinition type;
        readonly FoldProfile profile;
        readonly Matrix4x4 root;
        readonly int layer;
        readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
        readonly Matrix4x4[] poses=new Matrix4x4[Berths.Limit],instances=new Matrix4x4[Berths.Limit];
        readonly Bounds[] limits=new Bounds[Berths.Limit];
        static readonly int hitPoints=Shader.PropertyToID("_HitPoints");
        static readonly Vector3 span=new Vector3(24,18,24);
        readonly Bounds parked;
        Bounds batch;
        bool collecting,distant;
        bool instance;
        int count;
        internal int submissions{get;private set;}
        internal int surfaces{get;private set;}

        internal LiftPreview(AircraftDefinition aircraft)
        {
            type=aircraft;
            profile=FoldProfile.For(aircraft);
            var prefab=type.unitPrefab;
            layer=prefab.layer;
            root=prefab.transform.worldToLocalMatrix;
            instance=SystemInfo.supportsInstancing;
            block.SetFloat(hitPoints,100);
            foreach(var set in prefab.GetComponent<Aircraft>().weaponManager.hardpointSets)
                foreach(var hp in set.hardpoints)
                {
                    var rack=Pylon(hp);
                    if(rack)pylons.Add(rack);
                }
            foreach(var r in prefab.GetComponentsInChildren<MeshRenderer>(true))
            {
                if(r.gameObject.layer==PhysicsLayers.Cockpit||pylons.Contains(r))continue;
                int side=profile.Side(r.transform,prefab.transform);
                if(Low(r))
                {
                    Add(farHull,r,root,side);
                    continue;
                }
                if(Exterior(r)&&!r.GetComponentInParent<LandingGear>(true))
                    Add(hull,r,root,side);
            }
            // Some third-party meshes only expose named levels of detail.
            // Keep them visible when parked without copying any geometry.
            if(hull.Count==0&&farHull.Count>0)hull.AddRange(farHull);
            // Derive the rack envelope from the actual installed surfaces.
            // The drone is only about three metres wide with panels raised.
            var envelope=default(Bounds);
            bool any=false;
            void Include(List<Draw> set)
            {
                foreach(var part in set)if(part.first&&part.mesh)
                {
                    var box=Project(part.mesh.bounds,part.stowed);
                    if(any)envelope.Encapsulate(box);else{envelope=box;any=true;}
                }
            }
            Include(hull);Include(farHull);
            envelope.Expand(.12f);
            parked=any?envelope:new Bounds(Vector3.zero,span);
        }
        static Bounds Project(Bounds box,Matrix4x4 at)
        {
            var v=box.size;
            float Size(float x,float y,float z)=>Mathf.Abs(x)*v.x+Mathf.Abs(y)*v.y+Mathf.Abs(z)*v.z;
            return new Bounds(at.MultiplyPoint3x4(box.center),new Vector3(
                Size(at.m00,at.m01,at.m02),Size(at.m10,at.m11,at.m12),Size(at.m20,at.m21,at.m22)));
        }
        // Some modular mounts have no legacy Pylon reference. The Vortex
        // sockets sit under removable pylons, unlike structural AeroParts.
        internal static Renderer Pylon(Hardpoint hp)
        {
            if(hp.Pylon)return hp.Pylon;
            var rack=hp.transform?hp.transform.parent:null;
            return rack&&rack.name.StartsWith("pylon",StringComparison.OrdinalIgnoreCase)&&
                !rack.GetComponent<UnitPart>()?rack.GetComponent<MeshRenderer>():null;
        }
        static bool Low(Renderer r)=>r.name.IndexOf("lod1",StringComparison.OrdinalIgnoreCase)>=0;
        internal static bool Exterior(Renderer r)
        {
            if(!r.enabled||!r.gameObject.activeSelf||r.gameObject.layer==PhysicsLayers.Cockpit)return false;
            var tag=r.name.ToLowerInvariant();
            return (!tag.Contains("lod")||tag.Contains("lod0")||tag.Contains("lod_0"))&&!tag.Contains("interior")&&tag!="cockpit_int"&&
                !tag.StartsWith("wheel")&&!tag.StartsWith("gear_")&&!tag.StartsWith("gearlight")&&
                !tag.StartsWith("chocks")&&!tag.Contains("afterburner_flame")&&tag!="propdisc"&&
                !tag.StartsWith("tacscreen")&&!tag.StartsWith("warninglight")&&tag!="arm"&&
                !tag.StartsWith("debug")&&tag!="ladder";
        }
        void Add(List<Draw> parts,Renderer r,Matrix4x4 parent,int side)
        {
            if(!r.TryGetComponent<MeshFilter>(out var filter)||!filter.sharedMesh)return;
            var mesh=filter.sharedMesh;
            var materials=r.sharedMaterials;
            var pose=parent*r.transform.localToWorldMatrix;
            int start=parts.Count;
            for(int i=0;i<mesh.subMeshCount&&i<materials.Length;i++)
                if(materials[i])parts.Add(new Draw(mesh,i,materials[i],pose,side,profile,parts.Count==start));
        }
        internal void Prepare(Sortie sortie)
        {
            stores.Clear();
            if(sortie?.loadout?.mounts==null)return;
            var prefab=type.unitPrefab;
            var stations=prefab.GetComponent<Aircraft>().weaponManager.hardpointSets;
            for(int i=0;i<stations.Length&&i<sortie.loadout.mounts.Count;i++)
            {
                var mount=sortie.loadout.mounts[i].WeaponMount;
                if(!mount||!mount.prefab)continue;
                foreach(var hp in stations[i].hardpoints)
                {
                    if(!hp.transform)continue;
                    int side=profile.Side(hp.transform,prefab.transform);
                    var rack=Pylon(hp);
                    if(rack)Add(stores,rack,root,side);
                    // The internal bay is shut throughout the lift cycle.
                    if(mount.missileBay||hp.bayDoors!=null&&hp.bayDoors.Length>0)continue;
                    var socket=root*hp.transform.localToWorldMatrix;
                    foreach(var r in mount.prefab.GetComponentsInChildren<MeshRenderer>(true))
                        if(Exterior(r))Add(stores,r,socket,side);
                }
            }
        }
        RenderParams Parameters(in Draw part,Bounds bounds,bool shadow)=>new RenderParams(part.paint)
        {
            worldBounds=bounds,layer=layer,matProps=part.overrideHP?block:null,receiveShadows=true,
            shadowCastingMode=shadow?ShadowCastingMode.On:ShadowCastingMode.Off,lightProbeUsage=LightProbeUsage.Off
        };
        void DrawAll(List<Draw> items,Matrix4x4 at,Bounds bounds,float fold)
        {
            var l=at*profile.Preview(-1,fold);
            var r=at*profile.Preview( 1,fold);
            var pose=at;
            for(int i=0;i<items.Count;i++)
            {
                var p=items[i];
                if(p.first)pose=(p.side==0?at:p.side==-1?l:p.side==1?r:at*profile.Preview(p.side,fold))*p.at;
                if(!p.mesh||!p.paint)continue;
                var settings=Parameters(p,bounds,true);
                Graphics.RenderMesh(settings,p.mesh,p.index,pose);
                submissions++;surfaces++;
            }
        }
        // Group the parked aircraft per part, with a direct draw fallback on
        // hardware and existing materials that don't expose GPU instancing.
        internal void Begin()
        {
            count=submissions=surfaces=0;
            collecting=true;
        }
        internal void Show(Transform frame,Vector3 position,bool selected,float tilt,float fold=1)
        {
            var at=frame.localToWorldMatrix*Matrix4x4.TRS(position,Quaternion.Euler(tilt,0,0),Vector3.one);
            if(collecting&&!selected&&fold>=1&&count<poses.Length)
            {
                var bounds=Project(parked,at);
                if(count==0)
                {
                    batch=bounds;
                    var cam=CameraStateManager.i;
                    distant=farHull.Count>0&&cam&&(cam.transform.position-bounds.center).sqrMagnitude>320*320;
                }
                else batch.Encapsulate(bounds);
                limits[count]=bounds;
                poses[count++]=at;
                return;
            }
            var moving=new Bounds(at.MultiplyPoint3x4(Vector3.zero),span);
            DrawAll(hull,at,moving,fold);
            if(selected)DrawAll(stores,at,moving,fold);
        }
        internal void End()
        {
            collecting=false;
            if(count==0)return;
            var set=distant?farHull:hull;
            for(int i=0;i<set.Count;i++)
            {
                var p=set[i];
                // Skin, exposed structure and fittings share one part matrix.
                if(p.first)for(int j=0;j<count;j++)instances[j]=poses[j]*p.stowed;
                if(!p.mesh||!p.paint)continue;
                var settings=Parameters(p,batch,!distant);
                surfaces+=count;
                if(instance&&count>1&&p.paint.enableInstancing)
                {
                    try
                    {
                        Graphics.RenderMeshInstanced(settings,p.mesh,p.index,instances,count);
                        submissions++;
                        continue;
                    }
                    catch(Exception e)
                    {
                        instance=false;
                        Plugin.InfoLine(type.code+" direct lift rendering / "+e.Message);
                    }
                }
                // Keep the smaller bounds per aircraft for frustum culling.
                for(int j=0;j<count;j++)
                {
                    settings.worldBounds=limits[j];
                    Graphics.RenderMesh(settings,p.mesh,p.index,instances[j]);
                }
                submissions+=count;
            }
            count=0;
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace AirborneCarrier
{
    // The pilot remains in the same aircraft. Do not parent, move or replace a
    // part or its collider. Hide the affected renderers and submit their shared
    // mesh references at the folded pose using the current damage materials.
    internal sealed class FoldedGuest
    {
        readonly struct Surface
        {
            internal readonly Renderer renderer;
            internal readonly MeshFilter filter;
            internal readonly UnitPart owner;
            internal readonly int side;
            internal Surface(Renderer r,int direction)
            {
                renderer=r;
                side=direction;
                owner=r.GetComponentInParent<UnitPart>(true);
                filter=r is MeshRenderer&&r.name.IndexOf("lod",System.StringComparison.OrdinalIgnoreCase)<0?
                    r.GetComponent<MeshFilter>():null;
            }
        }
        internal readonly Aircraft plane;
        readonly FoldProfile profile;
        readonly List<Surface> surfaces=new List<Surface>(40);
        readonly List<Renderer> found=new List<Renderer>(156);
        readonly List<Material> paint=new List<Material>(8);
        readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
        readonly Matrix4x4[] poseByGroup=new Matrix4x4[7];
        Transform left,right;
        Stage previous;
        int drawn=-1;
        internal FoldedGuest(Aircraft a,FoldProfile fold){plane=a;profile=fold;}

        internal void Restore()
        {
            // Already-hidden surfaces were never acquired.
            foreach(var s in surfaces)if(s.renderer)s.renderer.forceRenderingOff=false;
            surfaces.Clear();found.Clear();paint.Clear();
            left=right=null;
        }
        void Bind()
        {
            Restore();
            var root=plane.transform;
            plane.GetComponentsInChildren(true,found);
            foreach(var r in found)
            {
                if(!r||r.forceRenderingOff||r.gameObject.layer==PhysicsLayers.Cockpit||
                   !(r is MeshRenderer)&&!(r is ParticleSystemRenderer))continue;
                int side=profile.Side(r.transform,root);
                if(side==0)continue;
                var s=new Surface(r,side);
                if(s.owner&&s.owner.IsDetached())continue;
                if(profile.FactoryHinge)
                {
                    if(r.name=="wing_L")left=r.transform;
                    if(r.name=="wing_R")right=r.transform;
                }
                surfaces.Add(s);
                r.forceRenderingOff=true;
            }
            found.Clear();
        }
        float NativeAngle(Transform wing,int side)
        {
            if(!wing)return 0;
            var direction=plane.transform.InverseTransformDirection(wing.right);
            return Mathf.Clamp(side*Vector3.SignedAngle(Vector3.right,direction,Vector3.forward),0,90);
        }
        internal void Display(Stage stage,float fold)
        {
            if(drawn==Time.frameCount)return;
            drawn=Time.frameCount;
            // Re-evaluate the payload when native service has rearmed a station.
            if(previous==Stage.Stowed||stage==Stage.Inside&&previous!=stage)Bind();
            previous=stage;
            var tr=plane.transform;
            var world=tr.localToWorldMatrix;
            var local=tr.worldToLocalMatrix;
            int groups=profile.Groups;
            for(int side=-1;side<=1;side+=2)
            {
                float current=NativeAngle(side<0?left:right,side);
                for(int n=1;n<=groups;n++)
                    poseByGroup[3+side*n]=world*profile.Hinge(side*n,fold,current)*local;
            }
            var bounds=new Bounds(tr.position,Vector3.one*24);
            for(int i=surfaces.Count-1;i>=0;i--)
            {
                var item=surfaces[i];
                var source=item.renderer;
                if(!source||item.owner&&item.owner.IsDetached()||!source.transform.IsChildOf(tr))
                {
                    if(source)source.forceRenderingOff=false;
                    surfaces.RemoveAt(i);
                    continue;
                }
                if(!source.enabled||!source.gameObject.activeInHierarchy||!item.filter||!item.filter.sharedMesh)continue;
                var mesh=item.filter.sharedMesh;
                source.GetSharedMaterials(paint);
                var pose=poseByGroup[3+item.side]*source.localToWorldMatrix;
                bool custom=source.HasPropertyBlock();
                for(int k=0;k<mesh.subMeshCount&&k<paint.Count;k++)
                {
                    if(!paint[k])continue;
                    if(custom)
                    {
                        source.GetPropertyBlock(block,k);
                        if(block.isEmpty)source.GetPropertyBlock(block);
                    }
                    var parameters=new RenderParams(paint[k]){worldBounds=bounds,layer=source.gameObject.layer,
                        matProps=custom?block:null,receiveShadows=source.receiveShadows,
                        shadowCastingMode=source.shadowCastingMode,lightProbeUsage=LightProbeUsage.Off};
                    Graphics.RenderMesh(parameters,mesh,k,pose);
                }
            }
        }
    }
}

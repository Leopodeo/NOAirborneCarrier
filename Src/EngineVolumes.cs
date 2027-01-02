using System;
using System.Collections.Generic;
using UnityEngine;

namespace AirborneCarrier
{
    internal sealed partial class Airframe
    {
        // The original convex shoulder spans the inlet mouths across several
        // engine cores. It used to intercept incoming shells before the cores.
        // Cut the actual shoulder skin into disjoint fan lanes, ribs, lower
        // tank decks and lips once on the inactive prefab. Every resulting
        // volume lives directly on the native part which receives that hit.
        bool EngineVolumes(Assets.Shape sh,AeroPart plenum)
        {
            if(sh.part.StartsWith("ENGINE."))return true; // replaced below
            if(!sh.part.StartsWith("PLENUM."))return false;
            var skin=sh.regular;
            bool left=sh.part=="PLENUM.P";
            var span=left?Vector3.left:Vector3.right;
            float start=Vector3.Dot(span,skin.bounds.center+sh.center)-skin.bounds.extents.x;
            float end=start+2*skin.bounds.extents.x;
            if(start>=50)return false;
            var hull=new HullSlice(skin,sh.center);
            float edge=start;
            for(int i=1;i<=4;i++)
            {
                string id=(left?"P.0":"S.0")+i;
                var inlet=Assets.Anchors["Inlet."+id];
                var tail=Assets.Anchors["Exhaust."+id];
                float x=Mathf.Abs(inlet.x);
                float low=Mathf.Max(start,x-2.29f);
                float high=Mathf.Min(end,i==4?50:x+2.29f);
                if(high<=low)continue;
                if(low>edge+.01f)
                    AddVolume(plenum,hull.Clip(span,edge).Clip(-span,-low),"web");
                var lane=hull.Clip(span,low).Clip(-span,-high);
                float front=inlet.z+.45f;
                float back=tail.z-2.5f;
                // The trough stops at the visible cut-in, leaving the
                // leading edge and the fuel cell below the cases intact.
                AddVolume(plenum,lane.Clip(Vector3.forward,front)
                    .Clip(Vector3.down,1.42f-inlet.y),"intake lip");
                AddVolume(plenum,lane.Clip(Vector3.back,-back)
                    .Clip(Vector3.down,1.08f-tail.y),"exhaust lip");
                var well=lane.Clip(Vector3.forward,back).Clip(Vector3.back,-front);
                AddVolume(plenum,well.Clip(Vector3.down,.72f),"floor");
                AddVolume(stations["ENGINE."+id],well.Clip(Vector3.up,-.72f),"fan and core");
                edge=high;
            }
            if(edge<end-.01f)AddVolume(plenum,hull.Clip(span,edge),"web");
            return true;
        }

        void AddVolume(AeroPart part,HullSlice volume,string label)
        {
            var mesh=volume.Bake(part.transform);
            mesh.name=part.name+" / "+label;
            var hit=part.gameObject.AddComponent<MeshCollider>();
            hit.convex=true;
            hit.sharedMesh=mesh;
            hit.sharedMaterial=shell;
        }

        // Half-space clipping of a convex hull. Keep a closing polygon on
        // each cut so later cuts include intersections inside the old hull.
        sealed class HullSlice
        {
            readonly List<List<Vector3>> faces=new List<List<Vector3>>();
            HullSlice(){}
            public HullSlice(Mesh source,Vector3 offset)
            {
                var v=source.vertices;
                var indices=source.triangles;
                for(int i=0;i<indices.Length;i+=3)
                    faces.Add(new List<Vector3>{v[indices[i]]+offset,v[indices[i+1]]+offset,v[indices[i+2]]+offset});
            }
            public HullSlice Clip(Vector3 normal,float distance)
            {
                var output=new HullSlice();
                var cap=new List<Vector3>();
                foreach(var face in faces)
                {
                    var kept=new List<Vector3>();
                    var a=face[face.Count-1];
                    float da=Vector3.Dot(normal,a)-distance;
                    foreach(var b in face)
                    {
                        float db=Vector3.Dot(normal,b)-distance;
                        if((da<0)!=(db<0))
                        {
                            var cut=Vector3.LerpUnclamped(a,b,da/(da-db));
                            kept.Add(cut);
                            if(!cap.Exists(p=>(cut-p).sqrMagnitude<1e-8f))cap.Add(cut);
                        }
                        if(db>=0)kept.Add(b);
                        a=b;da=db;
                    }
                    if(kept.Count>=3)output.faces.Add(kept);
                }
                if(cap.Count>=3)
                {
                    var mid=Vector3.zero;
                    foreach(var p in cap)mid+=p;
                    mid/=cap.Count;
                    var u=Mathf.Abs(normal.x)>.5f?Vector3.up:Vector3.right;
                    var v=Vector3.Cross(u,normal);
                    float Angle(Vector3 p)=>Mathf.Atan2(Vector3.Dot(p-mid,v),Vector3.Dot(p-mid,u));
                    cap.Sort((a,b)=>Angle(a).CompareTo(Angle(b)));
                    output.faces.Add(cap);
                }
                return output;
            }
            public Mesh Bake(Transform local)
            {
                var verts=new List<Vector3>();
                var triangles=new List<int>();
                int Index(Vector3 p)
                {
                    var point=local.InverseTransformPoint(p);
                    for(int i=0;i<verts.Count;i++)if((point-verts[i]).sqrMagnitude<1e-8f)return i;
                    verts.Add(point);
                    return verts.Count-1;
                }
                foreach(var face in faces)
                {
                    int a=Index(face[0]),b=Index(face[1]);
                    for(int i=2;i<face.Count;i++)
                    {
                        int c=Index(face[i]);
                        if(Vector3.Cross(verts[b]-verts[a],verts[c]-verts[a]).sqrMagnitude>1e-8f)
                        {triangles.Add(a);triangles.Add(b);triangles.Add(c);}
                        b=c;
                    }
                }
                if(verts.Count<4||triangles.Count<12)throw new InvalidOperationException("Empty shoulder slice");
                var mesh=new Mesh();
                mesh.SetVertices(verts);
                mesh.SetTriangles(triangles,0,true);
                return mesh;
            }
        }
    }
}

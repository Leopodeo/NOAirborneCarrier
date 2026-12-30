using UnityEngine;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    internal static partial class Berths
    {
        // Every trolley runs on a pair of longitudinal rails. Prefer to move
        // only the booked airframe. When a neighbour blocks the hatch, try
        // sliding that line of parked aircraft into available space further
        // along its rails. No crossing beams, side jumps or shrink-to-fit.
        internal const float Hatch=17.36f;
        internal static bool Align(BerthPose[] rack,uint mask,int i,float[] at)
        {
            if(i<0||i>=rack.Length||at.Length<rack.Length)return false;
            var here=rack[i];
            float limit=Hatch-here.longitudinal*.5f;
            float min=-limit,max=limit;
            for(int j=0;j<rack.Length;j++)
            {
                var q=rack[j];at[j]=q.z;
                if(j==i||(mask&(1u<<j))==0||!here.Across(q))continue;
                float spacing=(here.longitudinal+q.longitudinal)*.5f;
                if(q.z>here.z)max=Min(max,q.z-spacing);
                else min=Max(min,q.z+spacing);
            }
            if(min<=max+.001f){at[i]=min<=max?Clamp(0,min,max):.5f*(min+max);return true;}
            // Propagate the minimum necessary travel outwards, including
            // where two half-width tracks meet a full-width carriage.
            float dir=here.z>0?-1:1;
            at[i]=Clamp(here.z,-limit,limit);
            uint pending=1u<<i;
            for(int round=0;pending!=0&&round<rack.Length;round++)
            {
                uint next=0;
                for(int k=0;k<rack.Length;k++)
                {
                    if((pending&(1u<<k))==0)continue;
                    var lead=rack[k];
                    for(int j=0;j<rack.Length;j++)
                    {
                        if(j==i||(mask&(1u<<j))==0)continue;
                        var q=rack[j];
                        if((q.z-lead.z)*dir<=.01f||!q.Across(lead))continue;
                        float step=(lead.longitudinal+q.longitudinal)*.5f;
                        if(dir*(at[j]-at[k])>=step-.001f)continue;
                        at[j]=at[k]+step*dir;
                        if(Abs(at[j])+q.longitudinal*.5f>Length*.5f+.001f)return false;
                        next|=1u<<j;
                    }
                }
                pending=next;
            }
            return pending==0;
        }
    }

    internal sealed partial class Bay
    {
        // Keep the plan stable between display, booking, movement and return.
        // Changes to occupancy or the manifest invalidate all affected paths.
        readonly float[][] travelPlan=new float[Berths.Limit][];
        int pathRevision=-1;
        uint pathInventory,checkedPaths,passable;
        internal bool Gate(int i,out Vector3 offset)
        {
            offset=Vector3.zero;
            if(!Usable(i))return false;
            if(pathInventory!=inventory||pathRevision!=revision)
            {
                pathInventory=inventory;pathRevision=revision;
                checkedPaths=passable=0;
            }
            uint flag=1u<<i;
            if((checkedPaths&flag)==0)
            {
                checkedPaths|=flag;
                if(travelPlan[i]==null)travelPlan[i]=new float[Berths.Limit];
                if(Berths.Align(berths,inventory,i,travelPlan[i]))passable|=flag;
            }
            if((passable&flag)==0)return false;
            offset=new Vector3(berths[i].x,0,travelPlan[i][i]);return true;
        }
    }
}

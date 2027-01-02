using System;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    // One entry has one physical place, including a berth kept empty for visitors.
    // Occupancy in flight is a separate host-owned mask. It never mutates editor data.
    internal sealed class BerthSpec
    {
        internal int kind,kit;
        internal PresetSpec custom;
        internal bool empty;
        internal BerthSpec Copy()=>new BerthSpec{kind=kind,kit=kit,custom=custom?.Clone(),empty=empty};
        internal string Role=>kit==Presets.Custom?"Custom":Wing.Name(Wing.Type(kind),kit);
    }
    internal sealed class WingPlan
    {
        internal BerthSpec[] port,starboard;
        internal BerthSpec[] this[int side]
        {
            get=>side==0?port:starboard;
            set{if(side==0)port=value;else starboard=value;}
        }
        internal WingPlan Copy()=>new WingPlan{port=port.Select(x=>x.Copy()).ToArray(),starboard=starboard.Select(x=>x.Copy()).ToArray()};
    }

    internal struct BerthPose
    {
        internal float x,z,wide,longitudinal;
        internal bool Across(BerthPose q)=>Abs(x-q.x)<(wide+q.wide)*.5f-.01f;
        internal Vector3 Local=>new Vector3(x,0,z);
    }

    internal static partial class Berths
    {
        internal const int Limit=24;
        // The two service walks stay in place. Allow 40 cm at each end of the
        // existing hull and do not count any wall or door mechanism as storage.
        internal const float Length=61.6f,Width=14.56f;
        internal static float Pitch(int kind)=>kind==1?10.10f:kind==3?15.29f:kind==2?14.79f:kind==0?12f:Wing.Pitch(Wing.Type(kind));
        internal static int Lanes(int kind)=>kind==1?4:kind==3?2:1;
        internal static int Count(AircraftDefinition d)
        {
            int k=d?Array.IndexOf(Wing.Types,d.jsonKey):-1;
            return k<0||!Wing.Fits(d)?0:Min(Limit,FloorToInt(Length/Pitch(k))*Lanes(k));
        }
        internal static BerthSpec[] Full(int kind)
        {
            int n=Count(Wing.Type(kind));
            var items=new BerthSpec[n];
            for(int i=0;i<n;i++)items[i]=new BerthSpec{kind=kind};
            return items;
        }
        internal static bool Same(BerthSpec[] a,BerthSpec[] b)
        {
            if(ReferenceEquals(a,b))return true;
            if(a==null||b==null||a.Length!=b.Length)return false;
            for(int i=0;i<a.Length;i++)
            {
                var l=a[i];var r=b[i];
                if(l==null||r==null||l.kind!=r.kind||l.kit!=r.kit||l.empty!=r.empty||!Presets.Same(l.custom,r.custom))return false;
            }
            return true;
        }
        internal static bool Valid(BerthSpec[] items,FactionHQ hq=null)
        {
            if(items==null||items.Length>Limit)return false;
            foreach(var item in items)
            {
                if(item==null)return false;
                var d=Wing.Type(item.kind);
                if(!Wing.Fits(d)||hq&&!Wing.Permitted(d,hq))return false;
                if(item.kit==Presets.Custom)
                {
                    if(!Presets.Valid(d,hq,item.custom))return false;
                }
                else if(item.custom!=null||item.kit<0||item.kit>=Wing.ProfileCount(d))return false;
                else if(hq&&!item.empty&&new Sortie(d,hq,item.kit).error!=null)return false;
            }
            return Pack(items,out _);
        }
        // Split a pair of full-length rails into half and quarter-lengthwise
        // lanes. Use the actual spacing of each type, including mixed lines.
        // Entries keep their manifest index even when the crew groups by span.
        internal static bool Pack(BerthSpec[] items,out BerthPose[] positions)
        {
            positions=null;
            if(items==null||items.Length>Limit||items.Any(i=>i==null||i.kind<0||i.kind>=Wing.Types.Length||i.kind>=Wing.Stock&&!Wing.Fits(Wing.Type(i.kind))))return false;
            var slots=new BerthPose[items.Length];
            var used=new float[4];
            for(int lanes=1;lanes<=4;lanes*=2)
            {
                int stripes=4/lanes;
                int rightFighters=lanes==2?FightersOnRight(items,Length-used[0]):0;
                if(rightFighters<0)return false;
                foreach(int i in Enumerable.Range(0,items.Length).Where(i=>Lanes(items[i].kind)==lanes)
                    .OrderByDescending(i=>Pitch(items[i].kind)))
                {
                    int start=0;
                    for(int j=stripes;j<4;j+=stripes)
                        if(used[j]<used[start]-.0001f)start=j;
                    if(lanes==2&&start==2)
                    {
                        if(rightFighters>0)rightFighters--;
                        else start=0;
                    }
                    float length=Pitch(items[i].kind);
                    if(used[start]+length>Length+.001f)return false;
                    slots[i]=new BerthPose{x=Width*((start+.5f*stripes)/4f-.5f),z=used[start]+length*.5f,
                        longitudinal=length,wide=Width/lanes};
                    for(int j=start;j<start+stripes;j++)used[j]+=length;
                }
            }
            float largest=used.Max();
            for(int i=0;i<slots.Length;i++)slots[i].z=largest*.5f-slots[i].z;
            // Put a deliberately empty pickup position nearest the opening.
            for(int i=0;i<slots.Length;i++)if(items[i].empty)
            {
                int best=i;
                for(int j=0;j<slots.Length;j++)
                    if(items[j].kind==items[i].kind&&!items[j].empty&&Abs(slots[j].z)<Abs(slots[best].z))best=j;
                (slots[best],slots[i])=(slots[i],slots[best]);
            }
            positions=slots;return true;
        }
        // Prefer the existing balanced split. Two 15.29 m fighters in
        // series can leave room for two extra 10.10 m drones compared with
        // one fighter on each side. Each half has two independent tracks.
        static int FightersOnRight(BerthSpec[] items,float room)
        {
            int fighters=0,drones=0;
            foreach(var item in items)
            {
                if(item.kind==3)fighters++;
                else if(item.kind==1)drones++;
            }
            for(int n=fighters/2;n>=0;n--)
            {
                float left=room+.001f-(fighters-n)*Pitch(3);
                float right=room+.001f-n*Pitch(3);
                if(left<0)break;
                if(drones<=2*(FloorToInt(left/Pitch(1))+FloorToInt(right/Pitch(1))))return n;
            }
            return -1;
        }
        internal static float Used(BerthSpec[] parts)=>parts.Sum(x=>Pitch(x.kind)/Lanes(x.kind))/Length;
        internal static float Dry(int kind)
        {
            var d=Wing.Type(kind);
            return !d?0:d.mass>0?d.mass:d.aircraftInfo.emptyWeight;
        }
    }

    internal static class Manifest
    {
        // Use catalogue keys, never object references or loose external files.
        // Restrict parsing to small data arrays and known station choices.
        internal static WingPlan Standard(int left,int right)=>new WingPlan{port=Berths.Full(left),starboard=Berths.Full(right)};
        internal static string Default()=>Encode(Standard(Plugin.Port.Value,Plugin.Starboard.Value));
        internal static string Encode(WingPlan plan)
        {
            if(plan==null)return null;
            JArray Lane(BerthSpec[] entries)
            {
                var arr=new JArray();
                foreach(var e in entries)
                {
                    var item=new JArray(Wing.Types[e.kind],e.kit,e.empty);
                    if(e.kit==Presets.Custom){item.Add(e.custom.fuel);item.Add(new JArray(e.custom.mounts));}
                    arr.Add(item);
                }
                return arr;
            }
            var json=new JArray(1,Lane(plan.port),Lane(plan.starboard)).ToString(Formatting.None);
            return json.Length<=32768?json:null;
        }
        internal static WingPlan Decode(string s)
        {
            if(string.IsNullOrEmpty(s)||s.Length>32768)return null;
            try
            {
                using var input=new System.IO.StringReader(s);
                using var reader=new JsonTextReader(input){MaxDepth=6,DateParseHandling=DateParseHandling.None};
                var doc=JArray.Load(reader);
                if(reader.Read()||doc.Count!=3||doc[0].Type!=JTokenType.Integer||(int)doc[0]!=1)return null;
                var result=new WingPlan();
                for(int n=0;n<2;n++)
                {
                    if(!(doc[n+1] is JArray lane)||lane.Count>Berths.Limit)return null;
                    var entries=new BerthSpec[lane.Count];
                    for(int i=0;i<entries.Length;i++)
                    {
                        if(!(lane[i] is JArray row)||(row.Count!=3&&row.Count!=5)||row[0].Type!=JTokenType.String||
                           row[1].Type!=JTokenType.Integer||row[2].Type!=JTokenType.Boolean)return null;
                        var e=entries[i]=new BerthSpec{kind=Array.IndexOf(Wing.Types,(string)row[0]),kit=(int)row[1],empty=(bool)row[2]};
                        if(e.kind<0||(row.Count==5)!=(e.kit==Presets.Custom))return null;
                        if(e.kit==Presets.Custom)
                        {
                            if(row[3].Type!=JTokenType.Integer||!(row[4] is JArray ids)||ids.Count>16||
                               ids.Any(x=>x.Type!=JTokenType.String||((string)x).Length>128))return null;
                            e.custom=new PresetSpec{aircraft=Wing.Types[e.kind],fuel=(int)row[3],mounts=ids.Select(x=>(string)x).ToArray()};
                        }
                    }
                    if(!Berths.Valid(entries))return null;
                    result[n]=entries;
                }
                return result;
            }
            catch(Exception e)when(e is JsonException||e is ArgumentException||e is InvalidCastException||e is OverflowException||e is FormatException)
            {return null;}
        }
        internal static string Summary(string encoded)
        {
            var p=Decode(encoded);
            if(p==null)return "Default air wing";
            string Label(BerthSpec[] items)=>items.Count(s=>!s.empty)+"/"+items.Length;
            return "Port "+Label(p.port)+"    Stbd "+Label(p.starboard);
        }
        internal static bool Apply(Palisade ship,string encoded)=>Apply(ship,Decode(encoded));
        internal static bool Apply(Palisade ship,WingPlan plan)
        {
            if(!ship||!ship.plane||plan==null||!Berths.Valid(plan.port)||!Berths.Valid(plan.starboard)||
                ship.bays.Any(b=>b==null||b.Busy))return false;
            for(int i=0;i<2;i++)
            {
                var b=ship.bays[i];
                b.LoadPlan(plan[i]);b.Paint();
            }
            return true;
        }
    }
}

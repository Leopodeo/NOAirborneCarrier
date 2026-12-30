using System;
using System.Linq;
using UnityEngine;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    internal static partial class Berths
    {
        internal static uint InitialStock(BerthSpec[] entries)
        {
            uint stock=0;
            for(int i=0;i<entries.Length;i++)if(!entries[i].empty)stock|=1u<<i;
            return stock;
        }

        // Flight supplies the reachable slots from its path cache. A draft
        // supplies all occupied slots and a scratch array to test the paths.
        // Equal distances keep the original manifest order in either case.
        internal static int FirstReady(BerthPose[] slots,uint candidates,float[] travel=null)
        {
            int best=-1;
            float distance=float.PositiveInfinity;
            for(int i=0;i<slots.Length;i++)
            {
                if((candidates&(1u<<i))==0)continue;
                float score=Abs(slots[i].z)+.12f*Abs(slots[i].x);
                if(score>=distance||travel!=null&&!Align(slots,candidates,i,travel))continue;
                best=i;distance=score;
            }
            return best;
        }
        internal static BerthSpec FirstLaunch(BerthSpec[] entries)
        {
            if(!Pack(entries,out var slots))return null;
            int first=FirstReady(slots,InitialStock(entries),new float[slots.Length]);
            return first<0?null:entries[first];
        }
    }

    internal sealed partial class Bay
    {
        internal BerthSpec[] manifest=Array.Empty<BerthSpec>();
        internal BerthPose[] berths=Array.Empty<BerthPose>();
        // A visiting type can temporarily occupy unassigned deck space.
        // Keep the sealed layout for a wave-off or a same-sortie departure.
        BerthSpec[] baseManifest;
        BerthPose[] basePoses;
        internal uint inventory;
        internal int revision;
        internal int stock
        {
            get
            {
                int n=0;uint bits=inventory;
                while(bits!=0){bits&=bits-1;n++;}
                return n;
            }
        }
        internal bool Usable(int i)=>i>=0&&i<capacity;
        internal bool Loaded(int i)=>Usable(i)&&(inventory&(1u<<i))!=0;
        internal void SetLoaded(int i,bool value)
        {
            if(!Usable(i))return;
            if(value)inventory|=1u<<i;
            else inventory&=~(1u<<i);
        }
        internal void Focus(int kind)
        {
            var next=Wing.Type(kind);
            if(!next)return;
            type=next;choice=kind;
        }
        internal void LoadPlan(BerthSpec[] entries)
        {
            if(!Berths.Pack(entries,out var locations))throw new ArgumentException("Air wing exceeds the usable bay");
            baseManifest=null;basePoses=null;
            manifest=entries;
            berths=locations;capacity=entries.Length;inventory=Berths.InitialStock(entries);revision++;
            ChooseNext();
            if(!Busy)state=stock>0?"STOWED":"EMPTY";
        }
        internal void ChooseNext()
        {
            int best=Next();
            Focus(best>=0?manifest[best].kind:capacity>0?manifest[0].kind:0);
        }
        internal void Stow(AircraftDefinition d)
        {
            if(Busy)return;
            LoadPlan(Berths.Full(d?Array.IndexOf(Wing.Types,d.jsonKey):-1));
            Paint();
        }
        internal void OpenBerth()
        {
            int i=Next();
            if(i>=0)SetLoaded(i,false);
            ChooseNext();Paint();
        }

        // A 35.8 m opening serves the longer rows. A trolley can slide toward
        // it only as far as the nearest occupied aircraft in its own track.
        // Another track never blocks that motion. Offset transfers are brought
        // to the centreline only BELOW the deck, on the four suspended cables.
        internal float Offset(int i)=>Usable(i)?berths[i].z:0;
        internal int Next(int kind=-1)
        {
            uint ready=0;
            for(int i=0;i<capacity;i++)
                if(Loaded(i)&&(kind<0||manifest[i].kind==kind)&&Gate(i,out _))ready|=1u<<i;
            return Berths.FirstReady(berths,ready);
        }
        internal int Selected=>Busy?slot:Next(choice);
        internal int Vacancy(int kind)
        {
            int best=-1;float value=float.NegativeInfinity;
            for(int i=0;i<capacity;i++)
            {
                if(Loaded(i)||manifest[i].kind!=kind||!Gate(i,out _))continue;
                float score=Abs(berths[i].z);
                if(score<=value)continue;
                best=i;value=score;
            }
            return best;
        }
        // Under-filled custom wings can receive a new type if a folded
        // aircraft fits. Re-index a closed rack only, keeping every occupied
        // berth and AI return reservation. Try vacant designated berths first.
        uint fitMask=uint.MaxValue;
        int fitRevision=-1,expandMask;
        internal bool CanAdd(int kind)
        {
            if(kind<0||kind>=Wing.Types.Length||capacity>=Berths.Limit)return false;
            if(fitMask!=inventory||fitRevision!=revision)
            {
                fitMask=inventory;fitRevision=revision;expandMask=0;
                for(int k=0;k<Wing.Types.Length;k++)
                {
                    if(!MakeSpace(k,out var positions,out _))continue;
                    expandMask|=1<<k;
                }
            }
            return (expandMask&(1<<kind))!=0;
        }
        bool MakeSpace(int kind,out BerthPose[] layout,out BerthSpec[] next)
        {
            next=new BerthSpec[capacity+1];
            Array.Copy(manifest,next,capacity);
            next[capacity]=new BerthSpec{kind=kind,empty=true};
            if(!Berths.Pack(next,out layout))return false;
            return Berths.Align(layout,inventory,capacity,new float[Berths.Limit]);
        }
        internal int RecoverySlot(int kind)
        {
            int i=Vacancy(kind);
            if(i>=0)return i;
            if(Busy||!CanAdd(kind)||!MakeSpace(kind,out var layout,out var entries))return -1;
            baseManifest=manifest;basePoses=berths;
            manifest=entries;berths=layout;capacity++;revision++;
            return capacity-1;
        }
        void FinishRecoverySpace()
        {
            if(baseManifest==null)return;
            // Keep a newly stowed airframe. Only remove the extra empty slot
            // after its carriage is home and the shutters are shut.
            if(capacity==baseManifest.Length+1&&!Loaded(capacity-1))
            {
                manifest=baseManifest;berths=basePoses;
                capacity=manifest.Length;revision++;
            }
            baseManifest=null;basePoses=null;
        }
        internal bool Supports(AircraftDefinition d)
        {
            int kind=d?Array.IndexOf(Wing.Types,d.jsonKey):-1;
            if(kind<0)return false;
            if(Busy)return type==d;
            return Vacancy(kind)>=0||CanAdd(kind)||manifest.Any(i=>i.kind==kind);
        }
        internal bool HasSpace(AircraftDefinition d)
        {
            int k=d?Array.IndexOf(Wing.Types,d.jsonKey):-1;
            return k>=0&&(Vacancy(k)>=0||CanAdd(k));
        }
        internal int MatchingSlot(int requested)
            =>requested==255?Next(choice):Loaded(requested)&&Gate(requested,out _)?requested:-1;
        internal int DefaultKit
        {
            get{int i=Selected;return Usable(i)?manifest[i].kit:0;}
        }
        internal PresetSpec DefaultCustom
        {
            get{int i=Selected;return Usable(i)?manifest[i].custom:null;}
        }
        internal string Label=>capacity==0?"EMPTY":type?type.code:"---";
        internal void StowGuest(Aircraft a)
        {
            // The same airframe returns with its chosen mounts. No free new
            // layout or equipment can be selected by an untrusted guest.
            if(!a||!Usable(slot)||a.definition!=type)return;
            var spec=Presets.FromLoadout(type,a.loadout,a.fuelLevel);
            if(spec==null||!Presets.Valid(type,carrier.NetworkHQ,spec))return;
            var stored=(BerthSpec[])manifest.Clone();
            var e=stored[slot]=manifest[slot].Copy();
            e.kit=Presets.Custom;e.custom=spec;
            manifest=stored;revision++;
        }
    }
}

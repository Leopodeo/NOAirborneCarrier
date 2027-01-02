using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    public sealed partial class Escort
    {
        internal bool autonomous;
        Unit task;
        float retryReturn;

        internal static Escort Flight(Bay b,Aircraft a)
        {
            if(!a||a.Player||a.disabled||a.NetworkHQ!=b.carrier.NetworkHQ||
                a.pilots==null||a.pilots.Length==0||!a.pilots[0]||
                !detail.TryGetValue(a.pilots[0],out var e)||!e||e.home!=b)return null;
            return e;
        }

        internal void ResetAfterApproach(float now)
        {
            // A successful restart needs the same clean descent as a first
            // launch. A missed hook can already be several kilometres away.
            if((home.Point-plane.transform.position).sqrMagnitude<100*100)start=now;
            task=null;
            retryReturn=now+45;
        }

        internal float ReturnNeed(float now,bool surplus)
        {
            if(!plane.LocalSim||crew.currentState!=crew.AICombatState||now-start<28||now<retryReturn||
                plane.GetMissileWarningSystem()?.knownMissiles.Count>0)return 0;
            float fuel=plane.GetFuelLevel();
            float reserve=Min(plane.fuelLevel*.75f,Max(.28f,plane.GetAircraftParameters().lowFuelThreshold+.1f));
            float required=Max(0,plane.fuelLevel-fuel)*Presets.Capacity(plane.definition);
            if(fuel<reserve&&home.ship.AvailableFuel>=15000+required)return 10+1-fuel;

            // Count available stores, not stations. A gun remaining after
            // both missile rails empty is not another armed intercept sortie.
            int rounds=0,external=0,available=0;
            bool canRearm=true,affordable=false;
            foreach(var station in plane.weaponStations)
            {
                if(station.Weapons.Count==0)canRearm=false;
                var info=station.WeaponInfo;
                if(!info||info.jammer||info.cargo||info.nuclear||info.energy||station.FullAmmo<=0)continue;
                int left=station.GetAmmoTotal();
                if(left<station.FullAmmo&&info.massPerRound>0&&home.ship.magazine>=info.massPerRound)affordable=true;
                if(info.missile||info.bomb||info.glideBomb)
                {
                    external+=station.FullAmmo;
                    available+=left;
                }
                if(info.gun)rounds+=left;
            }
            if(canRearm&&affordable&&(external>0?available==0:rounds==0))return 6;
            if(surplus&&forming&&now-start>90)return 1+(1-fuel);
            return 0;
        }

        bool AssignedContact(Unit unit)=>autonomous&&task==unit&&home.ship.WingAuthority&&
            home.ship.wingTracks.Contains(plane.NetworkHQ.GetTrackingData(unit.persistentID));

        // Alter only a native assessment for an automatically dispatched
        // escort. No target is sent directly to a launcher. The stock combat
        // pilot retains the firing checks, attack modes and evasive controls.
        static void ProtectCarrier(Unit __0,List<WeaponStation> __2,ref CombatAI.TargetSearchResults __result)
        {
            if(detail.Count==0||!(__0 is Aircraft a)||!a||a.Player||!a.IsServer||a.disabled||
                a.pilots==null||a.pilots.Length==0||!a.pilots[0]||
                !detail.TryGetValue(a.pilots[0],out var e)||!e)return;
            var ship=e.home?.ship;
            if(!ship||!ship.Active||!ship.LiveCrew||a.NetworkHQ!=ship.plane.NetworkHQ||
                e.crew.currentState!=e.crew.AICombatState||e.home.guest==a)return;
            if(ship.RecallPending(a))
            {
                e.task=null;
                __result=new CombatAI.TargetSearchResults(null,null,0,__result.outOfAmmo,false);
                return;
            }
            if(ship.Striking)
            {
                e.Designate(__2,ref __result);
                return;
            }
            if(!e.autonomous||!ship.WingAuthority||!ship.cover)return;
            Unit selected=null;
            WeaponStation weapon=null;
            float best=0,opportunity=0;
            foreach(var track in ship.wingTracks)
            {
                if(!track.TryGetUnit(out var unit)||!unit||unit.disabled||!unit.NetworkHQ||
                    unit.NetworkHQ==a.NetworkHQ||!a.NetworkHQ.IsTargetPositionAccurate(unit,1000))continue;
                var point=track.GetPosition().ToLocalPosition();
                float distance=Max(1,(point-a.transform.position).magnitude);
                float fromShip=(point-ship.transform.position).magnitude;
                bool air=unit is Aircraft;
                if(fromShip>(air?35000:40000))continue;
                float protection=air?1.5f:1;
                // Spread the formation across different contacts. Assignment
                // is a soft preference, so a lone threat can draw the pair.
                int assigned=0;
                foreach(var other in detail.Values)
                    if(other&&other!=e&&other.home?.ship==ship&&other.task==unit&&
                        other.plane&&!other.plane.disabled&&other.home.guest!=other.plane)assigned++;
                protection*=1f/(1+assigned*2);
                if(e.task==unit)protection*=1.25f;
                float danger=air?0:unit.GetMaxRangeAntiAir();
                foreach(var station in __2)
                {
                    var w=station.WeaponInfo;
                    if(!w||station.Ammo<=0||station.Cargo||w.nuclear||w.energy||w.mountedUnit||
                        !w.missile&&!w.gun&&!w.bomb&&!w.glideBomb&&!w.jammer)continue;
                    float reach=w.targetRequirements.maxRange;
                    // Do not chase aircraft with a short-range gun across the
                    // map, or send a gun-only escort straight into a SAM site.
                    if(air&&distance>Max(w.gun?8000:a.definition.jsonKey=="COIN"?15000:30000,reach+3500))continue;
                    if(!air&&(w.gun||w.bomb&&!w.glideBomb||reach<danger*.75f))continue;
                    var fit=CombatAI.AnalyzeTarget(station,a,track,out bool waiting,0,distance,100);
                    if(waiting||fit.opportunity<=0)continue;
                    float score=protection*Min(fit.opportunity,1f)*(1+fit.threat)/(2500+distance+.45f*fromShip);
                    if(reach<distance)score*=.6f;
                    if(w.gun)score*=.35f;
                    if(score<=best)continue;
                    best=score;opportunity=fit.opportunity;selected=unit;weapon=station;
                }
            }
            e.task=selected;
            __result=new CombatAI.TargetSearchResults(selected,weapon,opportunity,
                __result.outOfAmmo,__result.waitingForAlliedAttacks);
        }
    }
}

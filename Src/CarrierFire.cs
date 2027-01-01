using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    public sealed partial class Palisade
    {
        // Use the unit roles so third-party air defences and radar trailers
        // work too. A machine gun with incidental air effectiveness isn't a SAM.
        internal static bool IsAirDefence(Unit unit)=>AirDefenceRange(unit,out _);

        internal static bool AirDefenceRange(Unit unit,out float reach)
        {
            reach=0;
            if(!unit||unit.disabled||!unit.definition||unit is Aircraft||unit is Missile)return false;
            var def=unit.definition;
            bool threat=def.roleIdentity.antiAir>=.5f||def.typeIdentity.radar>0||unit.radar is global::Radar;
            if(unit.weaponStations==null)return threat;
            // A disabled or partially built station may have no WeaponInfo.
            // Keep the remaining stations and any radar track in the planner.
            foreach(var station in unit.weaponStations)
            {
                var info=station?.WeaponInfo;
                if(!info||info.effectiveness.antiAir<=0)continue;
                reach=Max(reach,info.targetRequirements.maxRange);
                if(info.effectiveness.antiAir>.1f&&info.targetRequirements.maxRange>=2500)threat=true;
            }
            return threat;
        }

        enum RoundRole { Intercept, Suppress, Ship, Strike, Cruise }
        struct Battery
        {
            public WeaponStation station;
            public RoundRole role;
            public bool vertical;
        }

        // Native stations group equal rounds even when they are split between
        // pylons and cells. Inspect the next actual rail, not the station name.
        readonly List<Battery> launchers=new List<Battery>(8);
        readonly List<Unit> nearbyUnits=new List<Unit>(32);
        readonly List<(Unit target,float until)> engagements=new List<(Unit,float)>(12);
        float nextFireCheck,nextRadarCheck;
        void ReadyBatteries()
        {
            launchers.Clear();
            foreach(var station in plane.weaponStations)
            {
                var info=station?.WeaponInfo;
                if(!info||!info.missile||info.nuclear||info.laserGuided||!info.weaponPrefab||
                    station.Cargo||station.SalvoInProgress||station.SafetyIsOn(plane)||!station.Ready()||
                    plane.speed<info.targetRequirements.minOwnerSpeed)continue;
                for(int i=Max(0,Native.Get<int>(station,"weaponIndex"));i<station.Weapons.Count;i++)
                {
                    var weapon=station.Weapons[i];
                    if(!weapon||weapon.GetAmmoLoaded()==0||!weapon.IsAttached())continue;
                    if(!(weapon is MountedMissile)||weapon.Safety||!weapon.gameObject.activeInHierarchy||
                        weapon.attachedUnit!=plane)break;
                    var mount=Native.Get<WeaponMount>(weapon,"mount");
                    if(!mount||string.IsNullOrEmpty(mount.jsonKey))break;
                    string key=mount.jsonKey;
                    RoundRole role;
                    if(key.StartsWith("AAM",StringComparison.Ordinal))role=RoundRole.Intercept;
                    else if(key.StartsWith("ARM",StringComparison.Ordinal))role=RoundRole.Suppress;
                    else if(key.StartsWith("AShM",StringComparison.Ordinal))role=RoundRole.Ship;
                    else if(key.StartsWith("AGM",StringComparison.Ordinal))role=RoundRole.Strike;
                    else if(key.StartsWith("CruiseMissile1_",StringComparison.Ordinal))role=RoundRole.Cruise;
                    else break;
                    launchers.Add(new Battery{station=station,role=role,vertical=Vls.IsCell(weapon)});
                    break;
                }
            }
        }

        // Friendly checks use the game's spatial grid. A grid query returns
        // whole tiles, so filter the returned objects by distance too.
        bool ClearOfFriendlies(WeaponInfo info,GlobalPosition point)
        {
            if(BattlefieldGrid.gridLookup==null||!info.weaponPrefab.GetComponent<Missile>())return false;
            float radius=Max(80,CombatAI.GetExclusionRadius(info));
            BattlefieldGrid.GetUnitsInRangeNonAlloc(point,radius+150,nearbyUnits);
            var center=point.ToLocalPosition();
            foreach(var unit in nearbyUnits)
            {
                if(!unit||unit.disabled||unit is Missile||unit.NetworkHQ!=plane.NetworkHQ)continue;
                float margin=radius+unit.maxRadius;
                if((unit.transform.position-center).sqrMagnitude<margin*margin)return false;
            }
            return true;
        }

        static bool MissionMatches(RoundRole role,Unit u,bool defence)
        {
            switch(role)
            {
                case RoundRole.Intercept:return u is Aircraft&&u.radarAlt>2;
                case RoundRole.Suppress:return defence&&u.HasRadarEmission();
                case RoundRole.Ship:return u is Ship;
                case RoundRole.Strike:return u is GroundVehicle||defence;
                case RoundRole.Cruise:return !(u is Aircraft)&&u.speed<4&&
                    (defence||u is Ship||u.definition.typeIdentity.strategic>0);
                default:return false;
            }
        }

        bool ReservedTarget(Unit target)
        {
            // Cover the ejection delay before the native seeker increments
            // missileAttacks. Other AI carriers on the same side share the hold.
            foreach(var other in Fleet)
            {
                if(!other||!other.Active||other.plane.NetworkHQ!=plane.NetworkHQ)continue;
                foreach(var entry in other.engagements)
                    if(entry.target==target&&entry.until>Time.time)return true;
            }
            return false;
        }

        void CarrierFireTick()
        {
            if(!Active||!plane.IsServer||!plane.LocalSim||plane.Player||!LiveCrew||!plane.rb||demonstrating||
                !(plane.pilots[0].currentState is CarrierPilot)||!DeckLink.Allowed||
                GameManager.gameResolution!=GameResolution.Ongoing||Time.timeScale<=0||
                Time.time<nextFireCheck||plane.radarAlt<260||plane.gearDeployed||!Powered)return;
            nextFireCheck=Time.time+.5f;
            if(Health("KEEL")<=0||Health("BOW")<=0)return;
            if(plane.radar is global::Radar radar&&radar.IsOperational()&&!radar.activated&&Time.time>=nextRadarCheck)
            {
                nextRadarCheck=Time.time+5;
                plane.CmdToggleRadar();
                // A server without a local observing client also needs the
                // new mode on the authoritative scanner.
                radar.activated=true;
            }
            if(plane.NetworkHQ.trackingDatabase.Count==0)return;
            ReadyBatteries();
            if(launchers.Count==0)return;
            for(int i=engagements.Count-1;i>=0;i--)
                if(!engagements[i].target||engagements[i].until<=Time.time)engagements.RemoveAt(i);
            var team=plane.NetworkHQ;
            var pos=transform.position;
            float best=0;
            Unit selected=null;
            WeaponStation launcher=null;
            GlobalPosition aim=default;
            foreach(var entry in team.trackingDatabase)
            {
                var track=entry.Value;
                if(track==null||!track.TryGetUnit(out var unit)||!unit||unit.disabled||!unit.definition||
                    !unit.NetworkHQ||unit.NetworkHQ==team||unit is Missile||unit==plane)continue;
                bool air=unit is Aircraft,ship=unit is Ship;
                if(!track.Observed()&&(air||ship||Time.timeSinceLevelLoad-track.lastSpottedTime>40||
                    !team.IsTargetPositionAccurate(unit,30)))continue;
                if(track.missileAttacks>=(ship?2:1)||ReservedTarget(unit))continue;
                var point=track.GetPosition();
                var delta=point.ToLocalPosition()-pos;
                float range=delta.magnitude;
                if(range<500)continue;
                var local=transform.InverseTransformDirection(delta);
                float bearing=Abs(Atan2(local.x,local.z)*Rad2Deg);
                float angle=Vector3.Angle(Vector3.forward,local);
                bool defence=IsAirDefence(unit);
                bool emitting=defence&&unit.HasRadarEmission();
                bool? visible=null;
                foreach(var battery in launchers)
                {
                    var station=battery.station;
                    var info=station.WeaponInfo;
                    var req=info.targetRequirements;
                    if(range<req.minRange||range>=req.maxRange||unit.definition.value<req.minValue||
                        !MissionMatches(battery.role,unit,defence))continue;
                    // The cell turns after it clears the lid. Wing rails still
                    // need the ordinary forward launch cone.
                    if(battery.vertical)
                    {
                        if(bearing>105||local.y<-.883f*range)continue;
                    }
                    else if(angle>req.minAlignment)continue;
                    var evaluation=CombatAI.AnalyzeTarget(station,plane,track,out bool waiting,0,range);
                    if(waiting||!(evaluation.opportunity>0))continue;
                    float rank=air?8:emitting?10:defence?7:ship?5:2;
                    if(air&&range<16000)rank+=6;
                    if(battery.role==RoundRole.Suppress||battery.role==RoundRole.Ship)rank+=2;
                    if(battery.role==RoundRole.Cruise)rank-=1;
                    // Prefer a short-range round when it can already reach.
                    float score=(rank+Clamp01(evaluation.opportunity)+Clamp01(evaluation.threat)+
                        1.5f*Clamp01(range/req.maxRange))/(1+range/52000f+Max(0,(int)track.missileAttacks));
                    if(score<=best)continue;
                    if(req.lineOfSight||!info.overHorizon)
                    {
                        if(!visible.HasValue)visible=unit.LineOfSight(pos,1000);
                        if(!visible.Value)continue;
                    }
                    if(!ClearOfFriendlies(info,point))continue;
                    selected=unit;launcher=station;aim=point;best=score;
                }
            }
            if(!selected||!selected.NetworkHQ||selected.NetworkHQ==team||selected.disabled)return;
            int before=launcher.Ammo;
            // LaunchMount dispatches exactly one native mounted missile, including
            // the normal station index, mass, RPC, and ammunition bookkeeping.
            launcher.LaunchMount(plane,selected,aim);
            if(launcher.Ammo>=before)return;
            nextFireCheck=Time.time+Max(2.5f,launcher.WeaponInfo.fireInterval);
            engagements.Add((selected,Time.time+(selected is Ship?6:selected is Aircraft?12:24)));
            Plugin.InfoLine($"AC-91 #{plane.NetId} AI launch / {launcher.WeaponInfo.weaponName} / {selected.definition.code} / {launcher.Ammo} left");
        }
    }
}

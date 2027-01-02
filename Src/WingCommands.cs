using System.Collections.Generic;
using NuclearOption.Networking;
using UnityEngine;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    // Commands belong to this airframe and its captain. A strike is an explicit
    // snapshot of the native target list. Changing the pilot's own weapon or
    // radar selection afterwards must not silently redirect an airborne flight.
    public sealed partial class Palisade
    {
        internal readonly List<Unit> strikeList=new List<Unit>();
        readonly List<Aircraft> recallQueue=new List<Aircraft>();
        Player wingCommander;
        float nextWingOrder;
        internal bool AutoWing {get;private set;}
        internal bool Striking=>strikeList.Count>0;
        internal bool RecallPending(Aircraft a)=>recallQueue.Contains(a);
        internal string WingModeLabel=>Striking?"STRIKE "+strikeList.Count:cover?"CLOSE COVER":"FACTION";
        internal bool Approved(Unit u)=>strikeList.Contains(u)&&KnownEnemy(u);

        bool KnownEnemy(Unit u)
        {
            if(!u||u.disabled||!u.definition||u is Missile||!u.NetworkHQ||
                u.NetworkHQ==plane.NetworkHQ||!plane.NetworkHQ)return false;
            var track=plane.NetworkHQ.GetTrackingData(u.persistentID);
            return track!=null&&track.TryGetUnit(out var live)&&live==u&&
                (track.Observed()||Time.timeSinceLevelLoad-track.lastSpottedTime<=(u is Aircraft?12:55))&&
                plane.NetworkHQ.IsTargetPositionAccurate(u,100);
        }

        string CommandCheck()
        {
            if(!Operations.Local(out var captain)||!CanDirect(captain)||plane.Player!=captain||!LiveCrew)
                return "CAPTAIN REQUIRED";
            if(!plane.IsServer||!plane.LocalSim)return "HOST PILOT REQUIRED";
            if(bays[0]==null||bays[1]==null)return "WING OFFLINE";
            if(wingCommander!=captain)ResetCommands();
            wingCommander=captain;
            return null;
        }
        void ResetCommands()
        {
            wingCommander=null;
            AutoWing=false;
            strikeList.Clear();
            recallQueue.Clear();
        }
        internal string StrikeSelected()
        {
            string reason=CommandCheck();
            if(reason!=null)return reason;
            var accepted=new List<Unit>();
            if(plane.weaponManager)
                foreach(var unit in plane.weaponManager.GetTargetList())
                    if(KnownEnemy(unit)&&!accepted.Contains(unit))accepted.Add(unit);
            if(accepted.Count==0)return "SELECT TRACKED ENEMIES";
            strikeList.Clear();
            strikeList.AddRange(accepted);
            cover=true;
            nextWingCheck=0;
            return "STRIKE / "+strikeList.Count+" ASSIGNED";
        }

        internal string CycleWingMode(int direction)
        {
            string reason=CommandCheck();
            if(reason!=null)return reason;
            int mode=Striking?2:cover?0:1;
            int next=(mode+(direction<0?2:1))%3;
            if(next==2)
            {
                string result=StrikeSelected();
                if(Striking)return result;
                // With no selection the pilot can still cycle the two original orders.
                cover=!cover;
                return WingModeLabel+" / SELECT TARGETS FOR STRIKE";
            }
            strikeList.Clear();
            cover=next==0;
            return WingModeLabel;
        }

        internal string ToggleAutoWing()
        {
            string reason=CommandCheck();
            if(reason!=null)return reason;
            AutoWing=!AutoWing;
            nextWingCheck=0;
            return AutoWing?"AUTO WING ON":"AUTO WING OFF";
        }

        internal List<Aircraft> WingRoster()
        {
            var result=new List<Aircraft>();
            foreach(var b in bays)
                if(b!=null)foreach(var a in b.wing)
                    if(Crewed(b,a))result.Add(a);
            return result;
        }

        static bool Crewed(Bay b,Aircraft a)
        {
            var e=Escort.Flight(b,a);
            return e&&a.LocalSim&&a.rb&&!a.pilots[0].dead&&!a.pilots[0].ejected;
        }
        Bay HomeOf(Aircraft a)
        {
            foreach(var b in bays)if(b!=null&&Crewed(b,a))return b;
            return null;
        }
        internal string WingAssignment(Aircraft a)
        {
            var b=HomeOf(a);
            if(b==null)return "NO LINK";
            if(b.guest==a)return b.state;
            if(recallQueue.Contains(a))return "RTB QUEUED";
            if(a.GetMissileWarningSystem()?.knownMissiles.Count>0)return "EVADING";
            var e=Escort.Flight(b,a);
            if(Striking)return e.StrikeStatus;
            return e.forming?"FORMATION":cover?"COVER":"FACTION";
        }

        internal string RecallFlight(Aircraft a)
        {
            string reason=CommandCheck();
            if(reason!=null)return reason;
            var b=HomeOf(a);
            if(b==null)return "NO AI ESCORT";
            if(b.guest==a)return "ALREADY INBOUND";
            if(recallQueue.Remove(a))return "RECALL CANCELLED";
            if(b.Damaged)return "HANGAR DAMAGED";
            if(!b.HasSpace(a.definition))return "HOME BAY FULL";
            recallQueue.Add(a);
            ProcessRecalls();
            return b.guest==a?"RECOVERING "+a.definition.code:"RTB QUEUED";
        }

        internal string RecallAllFlights()
        {
            string reason=CommandCheck();
            if(reason!=null)return reason;
            var roster=WingRoster();
            if(roster.Count==0)return "NO AI ESCORTS";
            // Avoid launching immediate replacements for the flights just recalled.
            AutoWing=false;
            strikeList.Clear();
            cover=true;
            int unavailable=0;
            foreach(var a in roster)
            {
                var b=HomeOf(a);
                if(b.guest==a||recallQueue.Contains(a))continue;
                if(b.Damaged||!b.HasSpace(a.definition)){unavailable++;continue;}
                recallQueue.Add(a);
            }
            ProcessRecalls();
            return "RTB "+(roster.Count-unavailable)+(unavailable>0?" / NO BERTH "+unavailable:"");
        }

        void ProcessRecalls()
        {
            // Reserve at most one hook per side. The normal deck controller
            // retains all clearance, recovery speed and parking decisions.
            for(int i=0;i<recallQueue.Count;)
            {
                var a=recallQueue[i];
                var b=HomeOf(a);
                if(b==null||b.guest==a||b.Damaged||!b.HasSpace(a.definition))
                {recallQueue.RemoveAt(i);continue;}
                if(!b.Busy&&!b.Deploying&&!(a.GetMissileWarningSystem()?.knownMissiles.Count>0)&&
                    b.Recover(a,true)==null)
                {
                    recallQueue.RemoveAt(i);
                    continue;
                }
                i++;
            }
        }

        void WingCommandsTick()
        {
            if(ReferenceEquals(wingCommander,null))return;
            if(!wingCommander||plane.Player!=wingCommander||!CanDirect(wingCommander))
            {
                ResetCommands();
                cover=true;
                return;
            }
            if(Time.time<nextWingOrder)return;
            nextWingOrder=Time.time+.5f;
            for(int i=strikeList.Count-1;i>=0;i--)
                if(!KnownEnemy(strikeList[i]))strikeList.RemoveAt(i);
            if(recallQueue.Count!=0)ProcessRecalls();
            // A service already in progress may still need a relaunch or
            // retraction after automation was turned off.
            if(!AutoWing)foreach(var b in bays)b?.ObserveOrders(Time.time);
        }
    }

    public sealed partial class Escort
    {
        internal string StrikeStatus=>task&&home.ship.Approved(task)?"ATK "+task.definition.code:"STANDBY";
        readonly List<Unit> exclusion=new List<Unit>();
        bool ClearForStrike(Unit unit,WeaponInfo info)
        {
            if(!info||info.nuclear||!home.ship.Approved(unit)||BattlefieldGrid.gridLookup==null)return false;
            var point=plane.NetworkHQ.GetTrackingData(unit.persistentID).GetPosition();
            float limit=info.weaponPrefab&&info.weaponPrefab.GetComponent<Missile>()
                ?Max(80,CombatAI.GetExclusionRadius(info)):info.gun?80:180;
            exclusion.Clear();
            BattlefieldGrid.GetUnitsInRangeNonAlloc(point,limit+160,exclusion);
            foreach(var other in exclusion)
            {
                if(!other||other.disabled||other is Missile||other.NetworkHQ!=plane.NetworkHQ)continue;
                float r=limit+other.maxRadius;
                if((other.transform.position-point.ToLocalPosition()).sqrMagnitude<r*r)return false;
            }
            return true;
        }

        void Designate(List<WeaponStation> stations,ref CombatAI.TargetSearchResults result)
        {
            Unit pick=null;
            WeaponStation chosen=null;
            float best=0,opportunity=0;
            bool waiting=false;
            foreach(var unit in home.ship.strikeList)
            {
                if(!home.ship.Approved(unit))continue;
                var track=plane.NetworkHQ.GetTrackingData(unit.persistentID);
                float distance=Max(1,(track.GetPosition().ToLocalPosition()-plane.transform.position).magnitude);
                int assigned=0;
                foreach(var e in detail.Values)
                    if(e&&e!=this&&e.home?.ship==home.ship&&e.task==unit&&e.plane&&!e.plane.disabled&&
                        !e.plane.Player&&e.home.guest!=e.plane)assigned++;
                foreach(var station in stations)
                {
                    var w=station?.WeaponInfo;
                    if(!w||station.Ammo<=0||station.Cargo||w.nuclear||w.mountedUnit||
                        !w.missile&&!w.bomb&&!w.glideBomb&&!w.gun&&!w.energy)continue;
                    var fit=CombatAI.AnalyzeTarget(station,plane,track,out bool pending,0,distance,100);
                    waiting|=pending;
                    if(pending||fit.opportunity<=0||!ClearForStrike(unit,w))continue;
                    float score=Min(fit.opportunity,1f)*(task==unit?1.2f:1)/(1+assigned*2);
                    score/=5000+distance;
                    if(w.gun)score*=.25f;
                    if(w.targetRequirements.maxRange<distance)score*=.55f;
                    if(!(score>best))continue;
                    best=score;pick=unit;chosen=station;opportunity=fit.opportunity;
                }
            }
            task=pick;
            result=new CombatAI.TargetSearchResults(pick,chosen,opportunity,result.outOfAmmo,waiting&&!pick);
        }

        // The native AI can expand a salvo to adjacent contacts after target
        // assessment. Retain the game's firing decision but remove off-list
        // targets and re-check the friendly exclusion immediately before fire.
        static bool ConfirmStrike(Pilot __instance)
        {
            if(detail.Count==0||!__instance||!detail.TryGetValue(__instance,out var e)||!e||
                !e.plane||e.plane.Player||!e.plane.IsServer||e.home==null||!e.home.ship||
                !e.home.ship.Active)return true;
            if(e.home.guest==e.plane||e.home.ship.RecallPending(e.plane))return false;
            if(!e.home.ship.Striking)return true;
            if(Time.time-e.start<5||e.plane.NetworkHQ!=e.home.carrier.NetworkHQ)return false;
            var wm=e.plane.weaponManager;
            var info=wm.currentWeaponStation?.WeaponInfo;
            if(!e.ClearForStrike(e.task,info))return false;
            var targets=wm.GetTargetList();
            int previous=targets.Count;
            for(int i=targets.Count-1;i>=0;i--)
                if(!e.ClearForStrike(targets[i],info))targets.RemoveAt(i);
            if(targets.Count!=previous)wm.TargetListChanged();
            return targets.Count>0||info.gun||info.energy;
        }
    }
}

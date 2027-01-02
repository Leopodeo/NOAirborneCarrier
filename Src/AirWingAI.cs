using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    // One air boss per AI or delegated carrier, on the host. An order reserves a single
    // real berth. Never own a batch, invent an aircraft, or grab a player.
    public sealed partial class Palisade
    {
        float nextWingCheck,firstWingCheck=-1,alertUntil,nextLaunch;
        int scramble,previousSide=1;
        internal readonly List<TrackingInfo> wingTracks=new List<TrackingInfo>();
        internal bool WingAuthority=>Active&&plane.IsServer&&plane.LocalSim&&LiveCrew&&(plane.Player?AutoWing:guided)&&
            plane.rb&&DeckLink.Allowed&&GameManager.gameResolution==GameResolution.Ongoing&&!demonstrating;
        internal int WingGoal {get;private set;}

        void AirWingUpdate()
        {
            float now=Time.time;
            if(now<nextWingCheck||bays[0]==null||bays[1]==null||!WingAuthority)return;
            nextWingCheck=now+.8f;
            if(firstWingCheck<0)firstWingCheck=now;
            try{ManageWing(now);}
            catch(Exception e)
            {
                nextWingCheck=now+15;
                Plugin.Fault("AC-91 air wing order deferred. "+e);
            }
        }

        void ManageWing(float now)
        {
            bool alert=ScanWingTracks(now,out bool strike);
            if(Striking)
            {
                alert=true;
                strike=false;
                foreach(var unit in strikeList)if(!(unit is Aircraft)){strike=true;break;}
            }
            // Maintain a pair on station in quiet air. Scale to the detected
            // raid instead of spending both magazines on the first contact.
            WingGoal=alert?Max(scramble,Striking?Clamp(strikeList.Count,2,8):2):2;
            int up=0,aboard=0;
            foreach(var b in bays)
            {
                b.ObserveOrders(now);
                up+=b.FlightsOut();
                if(!b.Damaged)aboard+=b.stock;
            }
            if(!Powered||plane.radarAlt<260||gear>.01f||plane.gearDeployed||recallQueue.Count!=0)return;
            // Keep a human pilot's approach corridor open before the normal
            // hand-flying cue appears. Physical clearance still belongs to Bay.
            foreach(var a in plane.NetworkHQ.GetActiveAircraft(false))
            {
                if(!a||!a.Player||a.disabled||!Wing.Fits(a.definition)||a.gearDeployed)continue;
                var d=transform.InverseTransformDirection(a.transform.position-transform.position);
                if(d.z>0||d.z< -3500||Abs(d.x)>Max(70,-d.z*.48f)||Abs(d.y)>Max(150,-d.z*.38f)||
                    Vector3.Dot(a.transform.forward,transform.forward)<.6f)continue;
                Bay closest=null;
                foreach(var b in bays)
                    if(!b.Busy&&!b.Damaged&&b.HasSpace(a.definition)&&
                        (closest==null||Abs(d.x-b.center.x)<Abs(d.x-closest.center.x)))closest=b;
                if(closest!=null)closest.yieldUntil=Max(closest.yieldUntil,now+3);
            }

            // Review both lifts every pass. A serviced guest returns on its
            // own hook. Surplus sorties stow when their task has ended.
            foreach(var b in bays)
            {
                if(!b.FreeForAI(now)||Evading)continue;
                bool surplus=up>WingGoal&&!alert;
                if(b.RotateFlight(now,surplus,out bool parked)&&parked)up--;
            }
            if(up>=WingGoal||aboard==0||now<nextLaunch)return;
            // Leave time to take a seat on a newly purchased map patrol.
            if(now-firstWingCheck<(alert?1f:sponsor?12f:5f))return;
            if(!alert&&sponsor&&!sponsor.Aircraft&&aboard==1&&up>0)return;
            if(!alert&&(bays[0].Busy||bays[1].Busy))return;
            Bay selected=null;
            int rail=-1;
            float best=float.NegativeInfinity;
            foreach(var b in bays)
            {
                if(!b.FreeForAI(now)||b.stock==0)continue;
                // Prefer a free opposite lift, then short carriage travel.
                float bonus=(b.side!=previousSide?3:0)-2*b.FlightsOut();
                b.PickSortie(bonus,alert,strike,ref best,ref selected,ref rail);
            }
            if(selected==null)return;
            if(selected.LaunchEscort(rail,now))
            {
                previousSide=selected.side;
                nextLaunch=now+(alert?3:12);
            }
        }

        bool ScanWingTracks(float now,out bool strike)
        {
            wingTracks.Clear();
            int raid=0;
            strike=false;
            bool warning=plane.GetMissileWarningSystem()?.knownMissiles.Count>0;
            var hq=plane.NetworkHQ;
            foreach(var track in hq.trackingDatabase.Values)
            {
                if(track==null||!track.TryGetUnit(out var unit)||!unit||unit.disabled||!unit.definition||
                    !unit.NetworkHQ||unit.NetworkHQ==hq||unit is Missile)continue;
                bool air=unit is Aircraft;
                if(Time.timeSinceLevelLoad-track.lastSpottedTime>(air?12:55))continue;
                float rangeSq=(track.GetPosition().ToLocalPosition()-transform.position).sqrMagnitude;
                if(rangeSq>(air?35000f*35000f:40000f*40000f))continue;
                if(air)
                {
                    if(unit.radarAlt<35)continue;
                    raid++;
                }
                else
                {
                    if(!IsAirDefence(unit))continue;
                    strike=true;
                }
                wingTracks.Add(track);
            }
            if(raid>0||strike||warning||Evading)
            {
                int demand=Clamp(2+raid+(strike?2:0)+(warning?2:0),4,8);
                scramble=now<alertUntil?Max(scramble,demand):demand;
                alertUntil=now+55;
            }
            return now<alertUntil;
        }
    }

    internal sealed partial class Bay
    {
        Sortie aiOrder;
        Aircraft returningEscort;
        float retryAt;
        int storedCount;
        int plannedSerial;
        int lastAutoRelease=-1;
        internal float yieldUntil;
        internal bool LaunchedByCarrier=>aiOrder!=null&&ReferenceEquals(aiOrder,plan);
        // A sponsor's five-second manual follow-up belongs to the sponsor.
        internal bool FreeForAI(float now)=>!Busy&&!Damaged&&now>=yieldUntil&&
            (stage!=Stage.Standby||duration<=0||lastAutoRelease==serial);

        internal void ObserveOrders(float now)
        {
            if(aiOrder!=null&&!LaunchedByCarrier)
            {
                // A manual cancellation should not instantly restart the same lift.
                if(serial==plannedSerial)yieldUntil=now+45;
                else lastAutoRelease=serial;
                aiOrder=null;
            }
            if(storedCount!=recovered)
            {
                storedCount=recovered;
                yieldUntil=now+50;
            }
            if(!returningEscort)return;
            if(guest!=returningEscort||returningEscort.Player||returningEscort.disabled)
            {
                var old=Escort.Flight(this,returningEscort);
                if(old)old.ResetAfterApproach(now);
                returningEscort=null;
                return;
            }
            if(stage==Stage.Approach&&(ship.Evading||guest.GetMissileWarningSystem()?.knownMissiles.Count>0))
            {
                WaveOff("Abort approach / threat");
                yieldUntil=now+12;
                return;
            }
            // A retracted automatic redeployment waits in Inside. A human
            // would press Gear here. Recheck clearance before every attempt.
            if(stage==Stage.Inside&&now>=retryAt)
            {
                retryAt=now+3;
                Finish(duration>60);
            }
        }

        internal int FlightsOut()
        {
            int n=stage>=Stage.Traverse&&stage<=Stage.Hold&&automatic?1:0;
            foreach(var a in wing)
            {
                if(!a||a.disabled||a.Player||a.NetworkHQ!=carrier.NetworkHQ||!a.LocalSim||a==guest&&park||
                    a.pilots==null||a.pilots.Length==0||
                    !a.pilots[0]||a.pilots[0].dead||a.pilots[0].ejected)continue;
                if(a.pilots[0].currentState==a.pilots[0].AICombatState||a==guest)n++;
            }
            return n;
        }

        internal bool RotateFlight(float now,bool surplus,out bool parked)
        {
            parked=false;
            Escort candidate=null;
            float urgency=0;
            foreach(var a in wing)
            {
                var e=Escort.Flight(this,a);
                if(!e||!e.autonomous&&!ship.AutoWing)continue;
                float score=e.ReturnNeed(now,surplus);
                if(score<=urgency||CanReceive(a)!=null)continue;
                urgency=score;candidate=e;
            }
            if(!candidate)return false;
            parked=surplus;
            if(Recover(candidate.plane,parked)!=null)return false;
            returningEscort=candidate.plane;
            return true;
        }

        internal void PickSortie(float bonus,bool alert,bool strike,
            ref float best,ref Bay selected,ref int rail)
        {
            for(int i=0;i<capacity;i++)
            {
                if(!Loaded(i)||Ready(i)!=null)continue;
                var entry=manifest[i];
                var type=Wing.Type(entry.kind);
                // Classify the actual stores rather than guessing by the
                // aircraft name. Do not edit the preset, fuel or station list.
                var fit=entry.custom??(entry.kit==0?Presets.From(type,carrier.NetworkHQ,0):Presets.Recipe(type,entry.kit));
                if(fit==null||fit.mounts==null||ship.AvailableFuel<15000+Presets.Capacity(type)*fit.fuel*.01f)continue;
                bool intercept=false,attack=false,gun=false;
                foreach(var key in fit.mounts)
                {
                    if(string.IsNullOrEmpty(key)||!Encyclopedia.WeaponLookup.TryGetValue(key,out var m)||!m||!m.info)continue;
                    var w=m.info;
                    if(w.gun)gun=true;
                    if(w.missile&&w.effectiveness.antiAir>.05f)intercept=true;
                    if(w.bomb||w.glideBomb||w.missile&&w.effectiveness.antiAir<=.05f)attack=true;
                }
                if(!gun&&!intercept&&!attack)continue;
                float score=bonus-Abs(Offset(i))*.045f+(entry.kind==3?1.5f:entry.kind==0?0:1);
                if(intercept)score+=strike?2:5;
                if(attack&&strike)score+=6;
                if(alert&&entry.kind!=0)score+=1;
                if(score<=best)continue;
                selected=this;rail=i;best=score;
            }
        }

        internal bool LaunchEscort(int rail,float now)
        {
            string reason=Reserve(null,requested:rail);
            if(reason!=null){yieldUntil=now+8;return false;}
            aiOrder=plan;plannedSerial=serial;
            Plugin.InfoLine($"{label} automatic escort / {type.code} / rail {rail+1} / {ship.WingGoal} requested");
            return true;
        }
    }
}

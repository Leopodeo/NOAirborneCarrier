using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    // One aircrew, one clearance. Flying into the approach cone arms a pickup,
    // but leaves the pilot in charge right up to the winch capture envelope.
    internal static class Arrival
    {
        internal static Bay lane;
        internal static Aircraft plane;
        internal static bool assigned=>plane&&lane!=null&&lane.ship&&lane.guest==plane;
        internal static bool Present=>cue!=null&&cue.Visible;
        internal static float ejectHold;
        internal const float HoldTime=1.35f;
        static ApproachCue cue;
        static float askAt,avoidUntil,showUntil,teachAt;
        static bool briefed;
        static string caution;
        static Bay avoided;
        const CursorFlags Block=CursorFlags.GameMenu|CursorFlags.Chat|CursorFlags.Loading|CursorFlags.Dialogue|CursorFlags.SelectionMenu;
        static bool Playing=>Time.timeScale>0&&!GameplayUI.UIHidden&&!DynamicMap.mapMaximized&&!CursorManager.GetFlag(Block)&&!Operations.Visible;
        internal static void Clear()
        {
            cue?.Dispose();cue=null;
            avoided=lane=null;plane=null;
            askAt=showUntil=avoidUntil=ejectHold=teachAt=0;caution=null;
        }
        static void Hide()
        {
            cue?.Hide();ejectHold=0;
        }
        internal static void Launched(Bay bay,Aircraft guest)
        {
            if(!guest||!GameManager.IsLocalAircraft(guest))return;
            if(plane==guest&&avoided==bay&&Time.time<avoidUntil)return;
            Clear();plane=guest;
            avoided=bay;avoidUntil=Time.time+32;
            if(!briefed)teachAt=Time.time+1.25f;
        }
        internal static void Released(Bay bay,Aircraft guest)
        {
            if(!guest||!GameManager.IsLocalAircraft(guest))return;
            avoidUntil=Time.time+16;avoided=bay;lane=null;
            askAt=Time.time+2;
            Hide();
        }
        static Bay Assigned(Aircraft a)
        {
            for(int i=0;i<Palisade.Fleet.Count;i++)
            {
                var ship=Palisade.Fleet[i];
                if(!ship||!ship.plane)continue;
                foreach(var b in ship.bays)if(b!=null&&b.guest==a)return b;
            }
            return null;
        }
        internal static Bay Find(Aircraft a,out bool approach)
        {
            approach=false;
            if(!a.rb||a.radarAlt<80||!a.definition||!Wing.Fits(a.definition))return null;
            Bay best=null;float metric=float.MaxValue;
            foreach(var ship in Palisade.Fleet)
            {
                if(!ship||!ship.Active||!ship.LiveCrew||ship.plane.NetworkHQ!=a.NetworkHQ||
                   !ship.plane.rb||DeckLink.Client&&!ship.linked)continue;
                var tr=ship.transform;
                if((tr.position-a.transform.position).sqrMagnitude>3100*3100)continue;
                if(avoided!=null&&avoided.ship==ship&&Time.time<avoidUntil)continue;
                float align=Vector3.Dot(a.transform.forward,tr.forward);
                if(align<.69f)continue;
                foreach(var b in ship.bays)
                {
                    if(b==null||!b.Supports(a.definition))continue;
                    var error=tr.InverseTransformDirection(a.transform.position-b.Point);
                    float aft=-error.z;
                    if(aft< -15||aft>2850||Abs(error.x)>Max(40,aft*.40f)||error.y>Min(100,5+aft*.075f)||
                        error.y< -Max(75,aft*.36f))continue;
                    float score=error.sqrMagnitude+Abs(error.x)*12;
                    if(b.Damaged||b.Busy||!b.HasSpace(a.definition))score+=9500000;
                    if(b==lane)score-=150;
                    if(score>=metric)continue;
                    metric=score;best=b;
                    approach=aft> -4&&aft<1850&&align>.88f&&!a.gearDeployed&&error.y<=6&&
                        Abs(error.x)<Max(22,aft*.31f)&&error.y>=-Max(65,aft*.25f);
                }
            }
            return best;
        }
        static string Request(Bay b,Order action)
        {
            if(b==null||!b.ship||!b.carrier||!plane||!GameManager.IsLocalAircraft(plane))return "No lift";
            if(DeckLink.Client)return DeckLink.Ask(new DeckRequest(action,b.carrier.NetId,b.side));
            switch(action)
            {
                case Order.Recover:
                    if(b.guest==plane)return b.Engage();
                    return b.Recover(plane,false,true);
                case Order.HandFly:return b.Recover(plane,false,false);
                case Order.WaveOff:
                    if(b.guest!=plane)return "No clearance";
                    b.WaveOff("Wave off");return null;
                case Order.Redeploy:case Order.Secure:
                    if(b.guest!=plane)return "No clearance";
                    return b.Finish(action==Order.Secure);
                default:return "Unavailable";
            }
        }
        static void Act(Order action)
        {
            askAt=Time.time+1.25f;
            var b=lane;
            caution=Request(b,action);
            if(action!=Order.HandFly&&b!=null&&b.ship&&plane&&GameManager.IsLocalAircraft(plane))
            {
                if(caution!=null)b.ship.Indicate(Fx.Reject);
                else if(action==Order.Recover||action==Order.WaveOff&&b.stage<Stage.Hoist)b.ship.Indicate(Fx.Tick);
            }
            showUntil=Time.time+2.5f;
        }
        static void Detect(bool approach)
        {
            if(!assigned&&approach&&Time.time>=askAt&&lane.CanReceive(plane)==null)Act(Order.HandFly);
        }
        internal static void Read(bool assist,bool gear,bool eject,float dt)
        {
            var b=lane;
            if(b==null||!b.ship||!plane)return;
            if(!assigned)
            {
                if(assist)Act(Order.Recover);
                return;
            }
            if(b.stage==Stage.Inside)
            {
                ejectHold=eject?Min(HoldTime,ejectHold+dt):0;
                if(ejectHold>=HoldTime)
                {
                    ejectHold=0;Act(Order.Secure);
                }
                else if(!eject&&(gear||assist))Act(Order.Redeploy);
                return;
            }
            ejectHold=0;
            if(b.stage==Stage.Depart)return;
            if(assist)
            {
                if(b.stage==Stage.Approach&&!b.Coupled)Act(Order.Recover);
                else Act(Order.WaveOff);
            }
            else if(gear&&b.stage==Stage.Approach)Act(Order.WaveOff);
            else if(eject&&b.stage==Stage.Approach&&b.Coupled)
            {
                var a=plane;
                Act(Order.WaveOff);
                if(a&&a.LocalSim)a.StartEjectionSequence();
            }
        }
        internal static void Update()
        {
            if(!Operations.Mission)briefed=false;
            if(!Operations.Mission||!DeckLink.CanRequest||!GameManager.GetLocalAircraft(out var a)||!a||
                !a.LocalSim||a.disabled||!a.networked||!a.Player||Plugin.IsOurs(a)||!a.rb||!a.pilots[0]||
                a.pilots[0].dead||a.pilots[0].ejected||Palisade.Fleet.Count==0)
            {
                if(plane||cue!=null)Clear();
                return;
            }
            if(plane!=a)
            {
                Clear();plane=a;
                foreach(var ship in Palisade.Fleet)if(ship&&ship.plane&&ship.Active)
                    foreach(var b in ship.bays)if(b!=null&&(b.released==a||
                        (b.stage==Stage.Return||b.stage==Stage.Seal)&&(b.Point-a.transform.position).sqrMagnitude<45*45))
                        Launched(b,a);
            }
            if(!Playing){Hide();return;}
            if(teachAt>0&&Time.time>=teachAt)
            {
                teachAt=0;
                if(avoided!=null&&avoided.ship&&Time.time<avoidUntil)
                {
                    briefed=true;
                    int seconds=CeilToInt(avoidUntil-Time.time);
                    GameplayUI.i.GameMessage($"Return in {seconds} s   Join behind and below, gear up   {Plugin.Assist.Value} for assist");
                }
            }
            if(SupplyCargo.IsDonor(plane))
            {
                lane=null;
                if(Input.GetKeyDown(Plugin.Assist.Value))SupplyLift.Nearby(plane)?.PilotCommand(plane);
                return;
            }
            bool approach=false;
            var old=lane;
            lane=Assigned(a)??Find(a,out approach);
            if(lane==null){Hide();return;}
            if(old!=lane){ejectHold=0;caution=null;}
            // Paused, chat and map input never commands the system.
            var input=GameManager.playerInput;
            bool assist=Input.GetKeyDown(Plugin.Assist.Value);
            bool gear=input!=null&&input.GetButtonDown("Gear");
            bool eject=input!=null&&input.GetButton("Eject");
            if(!assist&&!gear&&!eject)Detect(approach);
            Read(assist,gear,eject,Time.unscaledDeltaTime);
        }
        internal static void Draw()
        {
            if(plane&&Playing&&plane.rb&&CameraStateManager.i&&CameraStateManager.i.followingUnit==plane&&
               SupplyLift.Nearby(plane) is SupplyLift lift)
            {
                if(cue==null||!cue.Exists)cue=new ApproachCue();
                cue.Delivery(lift,plane);return;
            }
            if(lane==null||!plane||!lane.ship||!lane.carrier||!lane.carrier.rb||!Playing||
               !CameraStateManager.i||CameraStateManager.i.followingUnit!=plane||
               (!assigned&&lane.guest&&lane.guest!=plane&&lane.stage>=Stage.Hoist))
            {Hide();return;}
            if(cue==null||!cue.Exists)cue=new ApproachCue();
            cue.Show(lane,plane,assigned,Time.time<showUntil?caution:null,ejectHold/HoldTime);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Mirage;
using NuclearOption.Networking;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    // The host never accepts a player identity or a free-form position
    // from a mod message. Resolve the authenticated owner on each request.
    internal static partial class DeckLink
    {
        internal static bool Online=>GameManager.gameState==GameState.Multiplayer;
        internal static bool Allowed=>!Online||Plugin.Private.Value&&!faulted;
        internal static bool Client=>Online&&Spawner.i&&!Spawner.i.IsServer;
        internal static bool Joined=>!Client||connected&&Protocol.Matches(accepted);
        internal static bool CanRequest=>Allowed&&Joined;
        static bool faulted,connected;
        static Guid accepted;
        static IMessageReceiver serverBus,clientBus;
        static float connectAt,nextSend,expire,lastAck;
        static string status;
        internal static string ConnectionStatus=>status??"Connecting to carrier operations";
        static uint tick;
        static ushort sequence;
        static readonly Dictionary<ushort,DeckRequest> pending=new Dictionary<ushort,DeckRequest>();
        internal sealed class Peer
        {
            internal Guid catalogue;
            internal ushort last;
            internal bool known;
            internal float sampleAt;
            float since,credit=10;
            internal bool Admit(DeckRequest r,float now)
            {
                credit=Min(10,credit+Max(0,now-since)*6);
                since=now;
                if(credit<1)return false;
                credit--;
                int delta=unchecked((ushort)(r.sequence-last));
                if(known&&(delta==0||delta>32767))return false;
                known=true;last=r.sequence;return true;
            }
        }
        static readonly Dictionary<INetworkPlayer,Peer> clients=new Dictionary<INetworkPlayer,Peer>();
        internal static bool Subscribed(INetworkPlayer peer)=>peer!=null&&peer.IsConnected&&peer.IsAuthenticated&&
            clients.TryGetValue(peer,out var slot)&&Protocol.Matches(slot.catalogue);
        internal static void Clear()
        {
            serverBus?.UnregisterHandler<DeckRequest>();
            serverBus?.UnregisterHandler<TankReading>();
            nextReading=0;
            clientBus?.UnregisterHandler<DeckReply>();clientBus?.UnregisterHandler<DeckFrame>();
            if(clientBus!=null)SupplyCargo.Stop(clientBus);
            if(clientBus!=null)
                foreach(var ship in Palisade.Fleet)if(ship&&ship.plane&&!ship.plane.IsServer)ship.DropLink();
            leaving=null;serverBus=null;clientBus=null;clients.Clear();pending.Clear();
            // Keep the sequence across handler swaps on the same connection.
            // Otherwise a fresh greeting appears to replay an older order.
            connectAt=nextSend=expire=waitUntil=lastAck=0;status=null;
            connected=false;accepted=default;tick=0;waiting=default;
            Protocol.ResetCatalogue();
        }
        internal static void Tick()
        {
            if(!Online||!Allowed)
            {
                if(clientBus!=null||serverBus!=null)Clear();
                return;
            }
            try
            {
                var net=NetworkManagerNuclearOption.i;
                if(!net||!Spawner.i)return;
                float now=Time.unscaledTime;
                if(net.Server.Active)
                {
                    if(net.Server.MessageHandler!=null&&!ReferenceEquals(net.Server.MessageHandler,serverBus))
                    {
                        Clear();Protocol.Register();
                        serverBus=net.Server.MessageHandler;
                        serverBus.RegisterHandler<DeckRequest>(Receive,false);
                        serverBus.RegisterHandler<TankReading>(ReadTanks,false);
                    }
                    if(clients.Count==0||now<nextSend)return;
                    nextSend=now+.115f;
                    tick++;
                    foreach(var c in clients.Keys.Where(c=>!Subscribed(c)).ToArray())clients.Remove(c);
                    foreach(var ship in Palisade.Fleet)
                    {
                        if(!ship||!ship.plane||!ship.plane.NetworkHQ||ship.bays[0]==null||
                            !ship.Active&&!ship.bays[0].Busy&&!ship.bays[1].Busy)continue;
                        if(tick%8!=0&&ship.bays[0].stage==Stage.Stowed&&ship.bays[1].stage==Stage.Stowed&&
                            !CramBattery.Firing(ship)&&LaserBattery.TargetId(ship)==0&&
                            (ship.supply==null||ship.supply.DonorId==0&&ship.supply.Level==0))continue;
                        Publish(ship);
                    }
                }
                else if(net.Client.IsConnected&&net.Client.Player!=null&&net.Client.Player.IsAuthenticated)
                {
                    if(net.Client.MessageHandler!=null&&!ReferenceEquals(net.Client.MessageHandler,clientBus))
                    {
                        Clear();Protocol.Register();
                        clientBus=net.Client.MessageHandler;
                        clientBus.RegisterHandler<DeckReply>(Reply,false);
                        clientBus.RegisterHandler<DeckFrame>(Snapshot,false);
                        SupplyCargo.Listen(clientBus);
                    }
                    if(connected&&!Protocol.Matches(accepted))
                    {
                        RefuseLink(Protocol.CatalogueError);
                        connectAt=now;
                    }
                    if(pending.Count>0&&now>expire)
                    {
                        bool greeting=pending.Values.Any(m=>m.order==Order.Connect);
                        pending.Clear();leaving=null;
                        if(greeting||now-lastAck>5)
                        {
                            connected=false;connectAt=now;
                            if(status==null)
                            {
                                status="No host reply. Check PrivateDeckLink and matching AC-91 versions.";
                                Operations.Message(status);
                            }
                        }
                        if(!greeting)Operations.Message("Carrier request timed out");
                    }
                    // Restore registration if the host reloaded just its
                    // handlers. Never replay a purchase, seat or release.
                    if(pending.Count==0&&now>connectAt&&(!connected||now-lastAck>2.5f)&&Operations.Local(out _))
                    {
                        connectAt=now+2.5f;
                        var problem=Ask(new DeckRequest(Order.Connect));
                        if(problem==Protocol.CatalogueError)RefuseLink(problem);
                    }
                    if(connected&&Operations.Local(out var owner))SendReading(owner);
                    ResolveReply();
                }
            }
            catch(Exception e)
            {
                faulted=true;Plugin.Fault("Private deck link stopped. "+e);
                Clear();
            }
        }
        internal static Player PlayerById(uint id)
        {
            if(id==0||!NetworkManagerNuclearOption.i)return null;
            if(!Operations.Local(out var local))return null;
            if(local.NetId==id)return local;
            foreach(var p in local.HQ.GetPlayers(false))if(p&&p.NetId==id)return p;
            return null;
        }
        static Player Owner(INetworkPlayer peer)
        {
            if(peer==null||!peer.IsConnected||!peer.IsAuthenticated||!NetworkManagerNuclearOption.i)return null;
            return peer.TryGetPlayer<Player>(out var player)&&player&&player.Owner==peer?player:null;
        }
        static void Publish(Palisade ship)
        {
            var frame=new DeckFrame(ship,++frameSerial);
            foreach(var peer in clients.Keys)
            {
                var player=Owner(peer);
                if(player&&player.HQ==ship.plane.NetworkHQ&&Subscribed(peer))peer.Send(frame,Channel.Reliable);
            }
        }
        static uint frameSerial;
        internal static string Ask(DeckRequest r)
        {
            if(!Allowed||!Client||(!Joined&&r.order!=Order.Connect)||clientBus==null)return "Private host link unavailable";
            if(!Protocol.Matches(r.catalogue))return Protocol.CatalogueError;
            if(pending.Count>=6)return "Awaiting host";
            if(pending.Values.Any(w=>w.order==r.order&&w.lane==r.lane&&w.unit==r.unit))return "Request pending";
            if(!Operations.Local(out var owner))return "No assigned crew";
            var invalid=ValidateChoices(r,owner.HQ);
            if(invalid!=null)return invalid;
            r.sequence=unchecked(++sequence);
            if(r.order==Order.Secure)leaving=owner.Aircraft;
            pending.Add(r.sequence,r);expire=Time.unscaledTime+5;
            try{NetworkManagerNuclearOption.i.Client.Send(r,Channel.Reliable);}
            catch
            {
                pending.Remove(r.sequence);
                if(r.order==Order.Secure)leaving=null;
                throw;
            }
            return null;
        }
        static void Receive(INetworkPlayer sender,DeckRequest request)
        {
            if(!Online||!Allowed||!Spawner.i||!Spawner.i.IsServer)return;
            Dispatch(sender,request);
        }
        internal static void Dispatch(INetworkPlayer sender,DeckRequest request)
        {
            var pilot=Owner(sender);
            if(!pilot||!pilot.IsServer)return;
            if(request.order==Order.Connect&&(request.version!=Protocol.Version||!Protocol.Matches(request.catalogue)))
            {
                clients.Remove(sender);
                sender.Send(new DeckReply{order=Order.Connect,sequence=request.sequence,version=Protocol.Version,
                    denial=request.version!=Protocol.Version?"Requires the same Palisade version":Protocol.CatalogueError},Channel.Reliable);
                return;
            }
            if(!clients.TryGetValue(sender,out var peer))
            {
                if(request.order!=Order.Connect)return;
                peer=new Peer();
            }
            if(!peer.Admit(request,Time.unscaledTime))return;
            if(request.order!=Order.Connect&&peer.catalogue!=request.catalogue)
            {
                clients.Remove(sender);
                sender.Send(new DeckReply{order=request.order,sequence=request.sequence,version=Protocol.Version,
                    denial=Protocol.CatalogueError},Channel.Reliable);
                return;
            }
            var reply=Process(pilot,request,out var ship);
            // Only a successful greeting subscribes a client to deck frames.
            if(request.order==Order.Connect&&reply.denial==null)
            {
                peer.catalogue=request.catalogue;clients[sender]=peer;
            }
            sender.Send(reply,Channel.Reliable);
            if(ship&&ship.Active&&ship.bays[0]!=null)Publish(ship);
        }
        internal static DeckReply Process(Player p,DeckRequest r,out Palisade ship)
        {
            var reply=new DeckReply{order=r.order,version=Protocol.Version,sequence=r.sequence,lane=r.lane};
            ship=null;
            try
            {
                reply.denial=Check(p,r,out ship);
                if(r.order==Order.Connect&&reply.denial==null)reply.catalogue=Protocol.Catalogue.identity;
                if(ship)reply.unit=ship.plane.NetId;
                if(reply.denial==null)nextSend=0;
            }
            catch(Exception e){Plugin.Fault(e);reply.denial="Deck action failed";}
            return reply;
        }
        static bool ValidKit(AircraftDefinition d,FactionHQ hq,byte kit,PresetSpec custom)
            =>d&&(kit==Presets.Custom?Presets.Valid(d,hq,custom):custom==null&&kit<Wing.ProfileCount(d));
        // The sender's checks prevent malformed local choices entering the
        // outbox. The host repeats them against the authenticated pilot's HQ.
        static string ValidateChoices(DeckRequest r,FactionHQ hq)
        {
            bool deploy=r.order==Order.Patrol||r.order==Order.Fly;
            bool launch=r.order==Order.Seat||r.order==Order.Dispatch;
            if(!deploy&&r.manifest!=null)return "Unexpected manifest";
            if(!launch&&r.slot!=255)return "Unexpected berth";
            if((r.order==Order.DeployAll||r.order==Order.StopDeployment)&&r.extra!=0)return "Unexpected deployment option";
            if(deploy)
            {
                if(r.lane>=Wing.Types.Length||r.extra>=Wing.Types.Length)return "Unknown manifest";
                if(r.manifest!=null&&(r.manifest.port==null||r.manifest.starboard==null||
                    !Berths.Valid(r.manifest.port,hq)||!Berths.Valid(r.manifest.starboard,hq)))return "Invalid wing plan";
                if(!ValidKit(Plugin.Type,hq,r.kit,r.custom))return "Invalid carrier loadout";
            }
            else if(launch)
            {
                if(r.slot!=255&&r.slot>=Berths.Limit)return "Unknown berth";
                if(r.extra>=Wing.Types.Length||!ValidKit(Wing.Type(r.extra),hq,r.kit,r.custom))return "Invalid flight loadout";
            }
            else if(r.kit!=0||r.custom!=null)return "Unexpected loadout";
            return null;
        }
        static bool OwnFlight(Player p)=>p.Aircraft&&p.Aircraft.Player==p&&p.Aircraft.NetworkHQ==p.HQ&&
            p.Owner!=null&&p.Aircraft.Owner==p.Owner&&!p.Aircraft.disabled;
        static string Check(Player p,DeckRequest r,out Palisade ship)
        {
            ship=null;
            if(r.version!=Protocol.Version)return "Requires the same Palisade version";
            if(!Protocol.Matches(r.catalogue))return Protocol.CatalogueError;
            if(!p||!p.IsServer||!p.HQ||!Spawner.i||!Spawner.i.IsServer)return "No assigned crew";
            var invalid=ValidateChoices(r,p.HQ);
            if(invalid!=null)return invalid;
            if(r.order==Order.Connect)return null;
            if(!Allowed||GameManager.gameResolution!=GameResolution.Ongoing)return "Mission unavailable";
            if(r.order==Order.Patrol||r.order==Order.Fly)
            {
                var field=Operations.Fields(p.HQ).FirstOrDefault(f=>f.NetId==r.unit);
                return Operations.Deploy(p,field,r.order==Order.Patrol,r.lane,r.extra,r.kit,out ship,r.manifest,r.custom);
            }
            if(r.lane>1)return "Unknown lift";
            ship=Palisade.Friendly(p.HQ).FirstOrDefault(x=>x.plane.NetId==r.unit);
            if(!ship||ship.bays[r.lane]==null)return "Carrier unavailable";
            var bay=ship.bays[r.lane];
            bool captain=ship.CanDirect(p);
            if(r.extra==1&&(r.order==Order.Cancel||r.order==Order.WaveOff)&&
                (!captain||!ship.CanAbortEscort(bay,r.order)))return "Escort cycle changed";
            switch(r.order)
            {
                case Order.Seat:case Order.Dispatch:
                    if(r.order==Order.Dispatch&&!captain)return "Carrier command required";
                    // A specific berth cannot silently fall back to another
                    // airframe if an intervening launch emptied it.
                    int slot=r.slot==255?bay.Next(r.extra):r.slot;
                    if(slot<0||slot>=bay.capacity||bay.manifest[slot].kind!=r.extra)return "Manifest changed";
                    if(!bay.Loaded(slot))return "Berth empty";
                    return bay.Reserve(r.order==Order.Seat?p:null,r.kit,r.custom,slot);
                case Order.DeployAll:return bay.DeployAll(p);
                case Order.StopDeployment:return bay.StopDeployment(p);
                case Order.Cancel:
                    if(bay.Deploying||(!captain&&bay.pilot!=p)||bay.stage<Stage.Traverse||bay.stage>Stage.Hold)return "Cannot cancel";
                    bay.Cancel("Launch cancelled");return null;
                case Order.WaveOff:
                    if(bay.stage<Stage.Approach||!bay.guest||!captain&&(!OwnFlight(p)||bay.guest!=p.Aircraft))return "Cannot wave off";
                    bay.WaveOff("Wave off");return null;
                case Order.Recall:
                    if(!captain||!bay.Recallable)return "No escort available";
                    return bay.Recover(bay.Recallable,true);
                case Order.Recover:case Order.HandFly:
                    if(!OwnFlight(p))return "Not flying";
                    if(bay.guest==p.Aircraft&&r.order==Order.Recover)return bay.Engage();
                    if((p.Aircraft.transform.position-bay.Point).sqrMagnitude>4200f*4200f)return "Outside the approach area";
                    return bay.Recover(p.Aircraft,false,r.order!=Order.HandFly);
                case Order.Secure:case Order.Redeploy:
                    if(!OwnFlight(p)||bay.guest!=p.Aircraft)return "Not docked";
                    return bay.Finish(r.order==Order.Secure);
                case Order.Cover:
                    if(!captain||r.extra>1)return "Carrier command required";
                    ship.cover=r.extra==1;return null;
            }
            if(!captain||ship.plane.Player||ship.plane.radarAlt<=60||r.extra>1)return "AI patrol command required";
            int step=r.extra==0?-1:1;
            switch(r.order)
            {
                case Order.Orbit:case Order.Heading:ship.Guide(r.order==Order.Orbit);break;
                case Order.Altitude:ship.targetAltitude=Clamp(Round(ship.targetAltitude*.01f)*100+step*100,650,8000);break;
                case Order.Course:ship.course=Repeat(ship.course+step*5,360);break;
                case Order.Speed:ship.targetSpeed=Clamp(ship.targetSpeed+step*5,100,178);break;
                default:return "Unknown order";
            }
            ship.PatrolOrder();
            return null;
        }
    }
}

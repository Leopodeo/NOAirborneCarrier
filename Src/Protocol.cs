using System;
using System.Text;
using Mirage.Serialization;
using UnityEngine;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    // Private games only. Requested catalogue choices are rechecked on the
    // host, which resolves the actual stores, price, crew and spawn pose.
    internal enum Order:byte
    {
        Connect,Fly,Patrol,Seat,Dispatch,Cancel,WaveOff,Recall,
        Heading,Orbit,Altitude,Course,Speed,Cover,Recover,Secure,HandFly,Redeploy,
        DeployAll,StopDeployment
    }
    internal struct DeckRequest
    {
        internal ushort version,sequence;
        internal Order order;
        internal uint unit;
        internal byte lane,extra,kit,slot;
        internal PresetSpec custom;
        internal WingPlan manifest;
        internal DeckRequest(Order command,uint target=0,int side=0,int other=0,int profile=0,
            int slot=255,PresetSpec custom=null,WingPlan manifest=null)
        {
            version=Protocol.Version;sequence=0;
            order=command;unit=target;
            lane=checked((byte)side);extra=checked((byte)other);kit=checked((byte)profile);
            this.slot=checked((byte)slot);this.custom=custom;this.manifest=manifest;
        }
    }
    internal struct DeckReply
    {
        internal ushort sequence,version;
        internal Order order;
        internal uint unit;
        internal byte lane;
        internal string denial;
    }
    internal struct LaneInfo
    {
        internal Stage stage;
        internal byte choice,index,open,depth,slot,kit,mode,time;
        internal BerthSpec[] manifest;
        internal PresetSpec custom;
        internal uint mask;
        internal float fuel,stores;
        internal uint player,guest,recall;
        internal string notice;
        internal LaneInfo(Bay b)
        {
            stage=b.stage;choice=(byte)b.choice;manifest=b.manifest;mask=0;
            for(int i=0;i<b.capacity;i++)if(b.Loaded(i))mask|=1u<<i;
            index=Protocol.Byte(b.index);open=Protocol.Byte(b.open);depth=Protocol.Byte(b.depth);
            slot=(byte)(b.slot+1);
            kit=(byte)(b.plan?.profile??0);
            custom=kit==Presets.Custom?b.plan.spec:null;
            mode=(byte)((b.park?1:0)|(b.Coupled?2:0)|(b.Retracting?4:0)|(b.kick?8:0)|(b.Evacuating?16:0)|
                (b.Deploying?Protocol.Batch:0));
            fuel=b.fuelTransferred;stores=b.ordnance;
            player=b.pilot?b.pilot.NetId:0;
            guest=b.guest?b.guest.NetId:0;
            var companion=b.Recallable;recall=companion?companion.NetId:0;
            time=(byte)Clamp(stage==Stage.Standby?CeilToInt(b.duration*10):RoundToInt(b.duration*10),0,255);
            notice=b.message;
        }
    }
    internal struct DeckFrame
    {
        internal uint unit,sponsor,tick,laserTarget;
        internal byte laserMode,patrolMode;
        internal ulong guns;
        internal GlobalPosition station;
        internal float issued,available,ammo;
        internal byte flag;
        internal ushort alt,speed,course;
        internal LaneInfo left,right;
        internal DeckFrame(Palisade ship,uint number)
        {
            unit=ship.plane.NetId;sponsor=ship.sponsor?ship.sponsor.NetId:0;
            tick=number;
            guns=CramBattery.Frame(ship);
            laserMode=LaserBattery.Mode(ship);laserTarget=LaserBattery.TargetId(ship);
            patrolMode=(byte)ship.patrolMode;
            station=ship.station;issued=ship.issuedFuel;available=ship.AvailableFuel;
            flag=(byte)((ship.guided?1:0)|(ship.turning?2:0)|(ship.cover?4:0)|(ship.isolated<<3)|(ship.Powered?0:128));
            ammo=ship.magazine;
            alt=(ushort)Clamp(RoundToInt(ship.targetAltitude),0,65535);
            speed=(ushort)Clamp(RoundToInt(ship.targetSpeed),0,65535);
            course=(ushort)RoundToInt(Repeat(ship.course,360));
            left=new LaneInfo(ship.bays[0]);right=new LaneInfo(ship.bays[1]);
        }
    }
    internal static class Protocol
    {
        // v7 adds the larger kits, fire state and AI patrol indication.
        // v6 adds an open, unoccupied lift stage and the per-bay batch bit.
        // Earlier peers would misread recovery stages or discard both lifts.
        internal const ushort Version=7;
        internal const byte Batch=32;
        internal static byte Byte(float f)=>(byte)RoundToInt(Clamp01(f)*255);
        static bool ready;
        static void Set<T>(Action<NetworkWriter,T> writer,Func<NetworkReader,T> reader)
        {
            int id=MessagePacker.GetId<T>();
            if(MessagePacker.MessageTypes.TryGetValue(id,out var t)&&t!=typeof(T))
                throw new InvalidOperationException("AC-91 message conflict with "+t.FullName);
            Writer<T>.Write=writer;Reader<T>.Read=reader;
            MessagePacker.RegisterMessage<T>();
        }
        static void Notice(NetworkWriter w,string s,int limit=96)
        {
            if(string.IsNullOrEmpty(s)){w.WriteByte(0);return;}
            var data=Encoding.UTF8.GetBytes(s);
            int length=Min(limit,data.Length);
            while(length<data.Length&&length>0&&(data[length]&192)==128)length--;
            w.WriteByte((byte)length);w.WriteBytes(data,0,length);
        }
        static string Notice(NetworkReader r)
        {
            int size=r.ReadByte();
            if(size==0)return null;
            if(size>96)throw new FormatException("Invalid deck message length");
            var data=r.ReadBytesSegment(size);
            return Encoding.UTF8.GetString(data.Array,data.Offset,size);
        }
        // A berth usually takes one byte. Low two bits identify the family,
        // bit 2 is the *initial* vacancy and the remaining bits select the kit.
        // The live occupancy mask is independent of the original wing plan.
        const int RepeatCustom=29, Extended=30, Custom=31;
        static void Manifest(NetworkWriter w,BerthSpec[] items)
        {
            if(items==null||items.Length>Berths.Limit)throw new FormatException("Invalid berth count");
            w.WriteByte((byte)items.Length);
            BerthSpec previous=null;
            foreach(var item in items)
            {
                if(item==null||(uint)item.kind>=4||(uint)item.kit>255||
                    (item.kit==Presets.Custom)!=(item.custom!=null))
                    throw new FormatException("Invalid berth");
                int code=item.kit;
                if(code==Presets.Custom)
                    code=previous!=null&&previous.kind==item.kind&&previous.kit==Presets.Custom&&
                        Presets.Same(previous.custom,item.custom)?RepeatCustom:Custom;
                else if(code>=RepeatCustom)code=Extended;
                w.WriteByte((byte)(item.kind|(item.empty?4:0)|(code<<3)));
                if(code==Extended)w.WriteByte((byte)item.kit);
                else if(code==Custom)Presets.Write(w,item.custom);
                previous=item;
            }
        }
        static BerthSpec[] Manifest(NetworkReader r)
        {
            int count=r.ReadByte();
            if(count>Berths.Limit)throw new FormatException("Invalid berth count");
            if(count==0)return Array.Empty<BerthSpec>();
            var items=new BerthSpec[count];
            for(int i=0;i<count;i++)
            {
                int value=r.ReadByte(),code=value>>3;
                var item=new BerthSpec{kind=value&3,empty=(value&4)!=0,kit=code};
                if(code==Extended)
                {
                    item.kit=r.ReadByte();
                    if(item.kit<RepeatCustom||item.kit>=Presets.Custom)throw new FormatException("Invalid preset number");
                }
                else if(code==Custom)
                {
                    item.kit=Presets.Custom;item.custom=Presets.Read(r);
                }
                else if(code==RepeatCustom)
                {
                    if(i==0||items[i-1].kind!=item.kind||items[i-1].custom==null)
                        throw new FormatException("Invalid repeated preset");
                    item.kit=Presets.Custom;item.custom=items[i-1].custom.Clone();
                }
                items[i]=item;
            }
            return items;
        }
        static void Request(NetworkWriter w,DeckRequest m)
        {
            // Leave the v3 greeting and rejection envelope intact so peers
            // with different versions can still explain the mismatch.
            w.WriteUInt16(m.version);w.WriteUInt16(m.sequence);w.WriteByte((byte)m.order);
            w.WriteUInt32(m.unit);w.WriteByte(m.lane);w.WriteByte(m.extra);w.WriteByte(m.kit);
            if(m.version!=Version)return;
            if(m.order==Order.Seat||m.order==Order.Dispatch)w.WriteByte(m.slot);
            if(m.kit==Presets.Custom)Presets.Write(w,m.custom);
            if(m.order!=Order.Patrol&&m.order!=Order.Fly)return;
            w.WriteByte((byte)(m.manifest==null?0:1));
            if(m.manifest==null)return;
            Manifest(w,m.manifest.port);Manifest(w,m.manifest.starboard);
        }
        static DeckRequest Request(NetworkReader r)
        {
            var m=new DeckRequest{version=r.ReadUInt16(),sequence=r.ReadUInt16(),order=(Order)r.ReadByte(),
                unit=r.ReadUInt32(),lane=r.ReadByte(),extra=r.ReadByte(),kit=r.ReadByte(),slot=255};
            if(m.version!=Version)return m;
            if(m.order==Order.Seat||m.order==Order.Dispatch)m.slot=r.ReadByte();
            if(m.kit==Presets.Custom)m.custom=Presets.Read(r);
            if(m.order==Order.Patrol||m.order==Order.Fly)
            {
                byte layout=r.ReadByte();
                if(layout>1)throw new FormatException("Invalid manifest marker");
                if(layout!=0)m.manifest=new WingPlan{port=Manifest(r),starboard=Manifest(r)};
            }
            return m;
        }
        static void Write(NetworkWriter w,LaneInfo l)
        {
            w.WriteByte((byte)l.stage);w.WriteByte(l.choice);
            w.WriteUInt16((ushort)(l.mask&65535));w.WriteByte((byte)(l.mask>>16));
            w.WriteByte(l.index);w.WriteByte(l.open);w.WriteByte(l.depth);
            w.WriteByte(l.slot);w.WriteByte(l.kit);w.WriteByte(l.mode);w.WriteByte(l.time);
            w.WriteUInt32(l.player);w.WriteUInt32(l.guest);w.WriteUInt32(l.recall);
            w.WriteSingleConverter(l.fuel);w.WriteSingleConverter(l.stores);Notice(w,l.notice,40);
            if(l.kit==Presets.Custom)Presets.Write(w,l.custom);
            Manifest(w,l.manifest);
        }
        static LaneInfo Lane(NetworkReader r)
        {
            var l=new LaneInfo{
                stage=(Stage)r.ReadByte(),choice=r.ReadByte(),mask=(uint)r.ReadUInt16()|((uint)r.ReadByte()<<16),
                index=r.ReadByte(),open=r.ReadByte(),depth=r.ReadByte(),slot=r.ReadByte(),kit=r.ReadByte(),mode=r.ReadByte(),time=r.ReadByte(),
                player=r.ReadUInt32(),guest=r.ReadUInt32(),recall=r.ReadUInt32(),
                fuel=r.ReadSingleConverter(),stores=r.ReadSingleConverter(),notice=Notice(r)};
            if(l.kit==Presets.Custom)l.custom=Presets.Read(r);
            l.manifest=Manifest(r);
            return l;
        }
        internal static void Register()
        {
            if(ready)return;
            Set<TankReading>((w,m)=>{
                w.WriteUInt32(m.aircraft);w.WriteUInt32(m.carrier);w.WriteByte(m.contact);
                w.WriteSingleConverter(m.kg);w.WriteSingleConverter(m.ack);w.WriteByte(m.mode);w.WriteByte(m.speed);
                w.WriteUInt16(m.altitude);w.WriteUInt16(m.course);w.WriteUInt16(m.bearing);w.WriteUInt16(m.distance);
            },r=>new TankReading{aircraft=r.ReadUInt32(),carrier=r.ReadUInt32(),contact=r.ReadByte(),kg=r.ReadSingleConverter(),
                ack=r.ReadSingleConverter(),mode=r.ReadByte(),speed=r.ReadByte(),altitude=r.ReadUInt16(),course=r.ReadUInt16(),
                bearing=r.ReadUInt16(),distance=r.ReadUInt16()});
            Set<DeckRequest>(Request,Request);
            Set<DeckReply>((w,m)=>{
                w.WriteUInt16(m.version);w.WriteUInt16(m.sequence);w.WriteByte((byte)m.order);
                w.WriteUInt32(m.unit);w.WriteByte(m.lane);Notice(w,m.denial);
            },r=>new DeckReply{version=r.ReadUInt16(),sequence=r.ReadUInt16(),order=(Order)r.ReadByte(),
                unit=r.ReadUInt32(),lane=r.ReadByte(),denial=Notice(r)});
            Set<DeckFrame>((w,m)=>{
                w.WriteUInt32(m.unit);w.WriteUInt32(m.sponsor);w.WriteUInt32(m.tick);w.WriteByte(m.flag);
                w.WriteSingleConverter(m.ammo);w.WriteUInt16(m.alt);w.WriteUInt16(m.speed);w.WriteUInt16(m.course);
                w.WriteSingleConverter(m.station.x);w.WriteSingleConverter(m.station.y);w.WriteSingleConverter(m.station.z);
                w.WriteSingleConverter(m.issued);w.WriteSingleConverter(m.available);
                w.WriteUInt32((uint)m.guns);w.WriteUInt32((uint)(m.guns>>32));
                w.WriteUInt32(m.laserTarget);w.WriteByte(m.laserMode);w.WriteByte(m.patrolMode);
                Write(w,m.left);Write(w,m.right);
            },r=>new DeckFrame{unit=r.ReadUInt32(),sponsor=r.ReadUInt32(),tick=r.ReadUInt32(),flag=r.ReadByte(),
                ammo=r.ReadSingleConverter(),alt=r.ReadUInt16(),speed=r.ReadUInt16(),course=r.ReadUInt16(),
                station=new GlobalPosition(r.ReadSingleConverter(),r.ReadSingleConverter(),r.ReadSingleConverter()),
                issued=r.ReadSingleConverter(),available=r.ReadSingleConverter(),
                guns=r.ReadUInt32()|((ulong)r.ReadUInt32()<<32),laserTarget=r.ReadUInt32(),
                laserMode=r.ReadByte(),patrolMode=r.ReadByte(),left=Lane(r),right=Lane(r)});
            ready=true;
        }
    }
}

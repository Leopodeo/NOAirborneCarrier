using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static AirborneCarrier.Native;

namespace AirborneCarrier
{
    // Only the two indices and the section reference are serialized into the template.
    public sealed class MovingPiece:MonoBehaviour
    {
        public int index,slot;
        public AeroPart owner;
        internal Assets.Shape Shape=>Assets.Shapes[index];
        [NonSerialized] internal Renderer surface;
        [NonSerialized] internal MeshFilter filter;
        [NonSerialized] internal Vector3 partCenter;
        [NonSerialized] internal Quaternion neutral;
        [NonSerialized] internal Vector3 origin;
        internal void Initialize(Transform root)
        {
            surface=GetComponent<MeshRenderer>();filter=GetComponent<MeshFilter>();
            partCenter=root.InverseTransformPoint(owner.transform.position);
            neutral=transform.localRotation;
            origin=transform.localPosition;
        }
        internal void Sample(float amount,float roll=0,float compression=0,float steer=0)
        {
            var k=Shape.keys;
            if(k.Length==0)return;
            float f=Mathf.Clamp01(amount)*(k.Length-1);
            int i=Mathf.Min((int)f,k.Length-2);
            var position=Vector3.Lerp(k[i].position,k[i+1].position,f-i)-partCenter;
            var rotation=Quaternion.Slerp(k[i].rotation,k[i+1].rotation,f-i);
            if(Shape.radius>0||Shape.name.Contains("levelling joint"))
            {
                position.y+=compression;
                if(Shape.radius>0)
                {
                    if(steer!=0)
                    {
                        var center=new Vector3(0,position.y,0);
                        position=center+Quaternion.AngleAxis(steer,Vector3.up)*(position-center);
                    }
                    rotation=Quaternion.Euler(roll,steer,0)*rotation;
                }
            }
            transform.SetLocalPositionAndRotation(position,rotation);
        }
    }

    public sealed partial class Palisade:MonoBehaviour
    {
        internal Aircraft plane;
        internal bool bound,internalView;
        internal readonly Dictionary<string,AeroPart> parts=new Dictionary<string,AeroPart>();
        internal readonly List<MovingPiece> pieces=new List<MovingPiece>();
        internal readonly List<Turbofan> engines=new List<Turbofan>();
        readonly Dictionary<AeroPart,List<MovingPiece>> visuals=new Dictionary<AeroPart,List<MovingPiece>>();
        readonly Dictionary<AeroPart,(LandingGear controller,List<MovingPiece> pieces)> trucks=new Dictionary<AeroPart,(LandingGear,List<MovingPiece>)>();
        readonly HashSet<string> torn=new HashSet<string>();
        internal float gear;
        void Awake()
        {
            plane=GetComponent<Aircraft>();
            foreach(var part in GetComponentsInChildren<AeroPart>(true))
            {
                string key=part.gameObject==gameObject?"KEEL":part.name;
                parts.Add(key,part);
                visuals.Add(part,new List<MovingPiece>());
                part.OnDetach+=Separate;
            }
            engines.AddRange(GetComponentsInChildren<Turbofan>(true).OrderBy(f=>f.name));
            foreach(var item in GetComponentsInChildren<MovingPiece>(true))
            {
                item.Initialize(transform);
                pieces.Add(item);visuals[item.owner].Add(item);
                var shape=item.Shape;
                if(shape.follows=="TF91/shaft"||shape.follows=="TF91/liner")LinkFan(item);
                if(shape.part.StartsWith("GEAR.")&&shape.keys.Length>=2)
                {
                    if(!trucks.ContainsKey(item.owner))trucks.Add(item.owner,(item.owner.GetComponentInChildren<LandingGear>(true),new List<MovingPiece>()));
                    trucks[item.owner].pieces.Add(item);
                }
            }
            plane.onSetGear+=OnGear;
            plane.onInitialize+=ConnectGroundPower;
            plane.onInitialize+=PrepareStartup;
        }
        void OnGear(Aircraft.OnSetGear e)
        {
            if(e.gearState==LandingGear.GearState.LockedExtended||e.gearState==LandingGear.GearState.LockedRetracted)
            {
                gear=e.gearState==LandingGear.GearState.LockedExtended?1:0;
                UpdateGear();
            }
        }
        void UpdateGear()
        {
            foreach(var entry in trucks)
            {
                var wheel=entry.Value.controller;
                if(!wheel||!entry.Key||entry.Key.IsDetached())continue;
                float extension=1-Get<float>(wheel,"foldAmount");
                if(plane.gearState==LandingGear.GearState.LockedExtended)extension=1;
                if(plane.gearState==LandingGear.GearState.LockedRetracted)extension=0;
                gear=extension;
                float angle=Get<Transform[]>(wheel,"wheels")[0].localEulerAngles.x;
                float compression=extension>.975f?Get<float>(wheel,"compressionDistance"):0;
                float steer=extension>.975f?Get<float>(wheel,"steeringAngle"):0;
                foreach(var piece in entry.Value.pieces)if(piece)piece.Sample(extension,angle,compression,steer);
            }
        }
        internal void Bind()
        {
            if(bound)return;
            bound=true;
            LinkAvionics();
            LinkDeck();
            LinkGearHealth();
            LinkSound();
            UpdateGear();
            Plugin.InfoLine("AC-91 online "+plane.NetId+" "+parts.Count+" sections / "+engines.Count+" engines / "+trucks.Count+" trucks");
        }
        internal void InternalView(bool cabin)
        {
            internalView=cabin;
            if(plane&&plane.pilots!=null)
                for(int i=0;i<plane.pilots.Length;i++)if(plane.pilots[i])plane.pilots[i].TogglePilotVisibility(!cabin||i!=0);
        }
        bool rebalance;
        MaterialPropertyBlock skinDamage;
        static readonly int hpId=Shader.PropertyToID("_HitPoints");
        void PaintDamage(MovingPiece item,float hp)
        {
            if(!item.Shape.coating)return;
            var skins=item.Shape.materials;
            for(int i=0;i<skins.Length;i++)
            {
                if(!skins[i]||!skins[i].HasProperty(hpId))continue;
                if(skinDamage==null)skinDamage=new MaterialPropertyBlock();
                item.surface.GetPropertyBlock(skinDamage,i);
                skinDamage.SetFloat(hpId,hp);
                item.surface.SetPropertyBlock(skinDamage,i);
            }
        }
        internal void Hit(AeroPart part)
        {
            if(part&&!part.IsDetached())StrikeSound(part,false);
            if(!part.IsDetached()&&part.HasSimplePhysics()&&part.Joints!=null&&part.Joints.Length>0)
            {
                // In compound mode there are no live joints from which to
                // recompute shock resistance. Use the same remaining-HP curve.
                var info=Get<object>(part,"attachInfo");
                var threshold=Get<float>(part,"structuralThreshold");
                float rating=part.Joints.Sum(j=>j.breakForce+j.breakTorque);
                Set(info,"Strength",rating*Mathf.Clamp01((part.hitPoints-threshold)/(100-threshold)));
                Set(part,"attachInfo",info);
            }
            if(!visuals.TryGetValue(part,out var set))return;
            bool open=part.IsDetached()||torn.Contains(part.name);
            foreach(var item in set)
            {
                if(!item||!item.surface)continue;
                if(item.Shape.group=="21")item.surface.enabled=part.hitPoints<69||open;
                PaintDamage(item,open?0:part.hitPoints);
            }
        }
        void Separate(UnitPart source)
        {
            if(!(source is AeroPart part)||!visuals.ContainsKey(part))return;
            Hit(part);
            StrikeSound(part,true);
            if(plane)
            {
                var cell=part.GetComponent<FuelTank>();
                if(cell&&plane.GetFuelTanks().Remove(cell))plane.RecalcFuelCapacity();
                rebalance=true;
            }
            var key=part.name;
            if(!key.StartsWith("OUT."))return;
            var side=key.Substring(4);
            foreach(string prefix in new[]{"MID.","OUT."})
            {
                string id=prefix+side;
                if(!parts.TryGetValue(id,out var p)||!p||!torn.Add(id))continue;
                foreach(var item in visuals[p])
                {
                    if(!item||!item.surface)continue;
                    if(item.Shape.torn)item.filter.sharedMesh=item.Shape.torn;
                    if(item.Shape.group=="21"||item.Shape.group=="22")item.surface.enabled=true;
                    PaintDamage(item,0);
                }
            }
        }
        void LateUpdate()
        {
            if(!plane)return;
            BalanceCargo();
            if(rebalance&&plane.rb&&plane.simplePhysics&&!plane.disabled)
            {
                rebalance=false;
                plane.RecalcInertiaTensor();
            }
            if(bound)EngineeringTick();
            InstrumentUpdate();
            StartupUpdate();
            PracticeStart();
            Watch();
            PatrolUpdate();
            Defend();
            CarrierFireTick();
            ShipUpdate();
            Controls();
            if(departure!=null&&(plane.disabled||plane.radarAlt>14||!departure.AircraftOnRunway(plane)))ReleaseRunway();
            if(gear>.001f||plane.gearState!=LandingGear.GearState.LockedRetracted)UpdateGear();
            AirframeSound();
            foreach(var fan in fanDrives)fan.Tick(Time.deltaTime,bound);
        }
        void OnDestroy()
        {
            foreach(var fan in fanDrives)fan.Release();
            UnlinkGearHealth();
            flightSound?.Detach();flightSound=null;
            if(plane)plane.onInitialize-=PrepareStartup;
            startup?.Dispose();
            DropPanels();
            Depart();
            ReleaseRunway();
            if(plane)plane.onSetGear-=OnGear;
            if(plane)plane.onRadarWarning-=Illumination;
            foreach(var p in parts.Values)if(p)p.OnDetach-=Separate;
        }
    }
}

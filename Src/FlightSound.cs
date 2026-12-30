using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;
using static AirborneCarrier.Native;

namespace AirborneCarrier
{
    // Use the game's own six directional buses and the two emitters on each
    // individual turbofan. Aircraft.UpdateAudio and Turbofan.Animate still own
    // their gains, detail bands, Doppler, throttle, RPM, cockpit and failure state.
    internal sealed class FlightSound
    {
        internal readonly struct Voice
        {
            internal readonly AudioSource source;
            internal readonly Fx outside,inside;
            internal readonly AudioClip exterior,interior;
            internal readonly float phase;
            internal readonly float exteriorBlend;
            readonly float radius;
            readonly int priority;
            internal Voice(Component owner,string field,Fx primary,Fx alternate,float start)
            {
                source=Get<AudioSource>(owner,field);
                outside=primary;inside=alternate;
                exterior=Mechanics.Clip(primary);
                interior=primary==alternate?exterior:Mechanics.Clip(alternate);
                phase=start;
                exteriorBlend=source?source.spatialBlend:1;
                priority=source?source.priority:128;
                radius=primary switch
                {
                    Fx.Core=>85,
                    Fx.Spool=>92,
                    Fx.Fan=>owner is Turbofan?35:76,
                    Fx.Idle=>72,
                    Fx.Exhaust=>95,
                    Fx.FarIntake or Fx.FarExhaust=>170,
                    _=>0
                };
            }
            internal Fx Current=>source&&source.clip==interior?inside:outside;
            internal void Perspective(bool cabin)
            {
                if(!source||outside==inside)return;
                // The captain sits 66 m ahead of AircraftAudio. Cabin recordings
                // already include the filtering expected at that seat.
                source.spatialBlend=cabin?(outside==Fx.Core?0:.18f*exteriorBlend):exteriorBlend;
                source.priority=cabin?Min(priority,outside==Fx.Core?90:117):priority;
            }
            internal void Stagger()
            {
                if(source&&source.clip)
                    source.timeSamples=(int)(Repeat(phase,1f)*source.clip.samples);
            }
            internal void Install(bool cabin)
            {
                bool wasPlaying=source.isPlaying;
                if(wasPlaying)source.Stop();
                source.clip=cabin?interior:exterior;
                if(!source.outputAudioMixerGroup&&SoundManager.i)
                    source.outputAudioMixerGroup=SoundManager.i.EffectsMixer;
                source.loop=true;
                source.playOnAwake=true;
                // Scale the near field to the size of the carrier. Keep authored
                // custom rolloff curves and the native directional crossovers.
                if(source.rolloffMode==AudioRolloffMode.Logarithmic&&radius>source.minDistance)
                {
                    bool distant=outside==Fx.FarIntake||outside==Fx.FarExhaust;
                    source.maxDistance=Max(source.maxDistance,distant?8400:radius*20);
                    source.minDistance=radius;
                }
                if(outside==Fx.Core&&source.rolloffMode==AudioRolloffMode.Custom)
                    source.maxDistance=Max(source.maxDistance,735f);
                if(outside==Fx.Spool&&source.rolloffMode==AudioRolloffMode.Custom)
                {
                    // The stock spool curve was at 10% at the normal 270 m
                    // orbit camera. Keep the shaft audible over the aft plume,
                    // reaching zero inside the normal distant crossover.
                    source.maxDistance=Max(source.maxDistance,552f);
                    source.SetCustomCurve(AudioSourceCurveType.CustomRolloff,new AnimationCurve(
                        new Keyframe(0,1),new Keyframe(.12f,.96f,-.64f,-.64f),
                        new Keyframe(.32f,.66f,-1.45f,-1.45f),new Keyframe(.52f,.414f,-.91f,-.91f),
                        new Keyframe(.81f,.23f,-.77f,-.77f),new Keyframe(1,0)));
                }
                Perspective(cabin);
                // Keep independently located fans from stacking in perfect phase.
                Stagger();
                if(source.isActiveAndEnabled)source.Play();
            }
            internal void Report()
            {
                if(source&&source.enabled&&source.volume>0&&source.clip&&source.isPlaying)
                    Mechanics.Record(source,Current,source.volume*Mechanics.Trim(Current),true);
            }
        }
        internal readonly List<Voice> voices=new List<Voice>(22);
        readonly List<(Turbofan engine,Action disabled)> listeners=new List<(Turbofan,Action)>(8);
        const float SpoolLevel=.23f;
        bool interior,fansActive;
        internal FlightSound(Palisade ship)
        {
            var a=ship.plane;
            foreach(var engine in ship.engines)
            {
                if(!engine)continue;
                Action handler=()=>ship.EngineFailure(engine);
                engine.OnEngineDisable+=handler;
                listeners.Add((engine,handler));
            }
            if(Mechanics.Flight<=0||!Get<bool>(a,"useDirectionalAudio"))return;
            void Register(Component owner,string slot,Fx id,float phase=0,Fx? cabin=null)
                =>voices.Add(new Voice(owner,slot,id,cabin??id,phase));
            Register(a,"turbineAirAudio",Fx.Core,.53f,Fx.CockpitCore);
            Register(a,"intakeAirAudio",Fx.Fan,.41f);
            Register(a,"intakeAirDistantAudio",Fx.FarIntake,.08f);
            Register(a,"exhaustAirMinAudio",Fx.Idle,.38f);
            Register(a,"exhaustAirMaxAudio",Fx.Exhaust,.62f);
            Register(a,"exhaustAirDistantAudio",Fx.FarExhaust,.76f);
            for(int i=0;i<ship.engines.Count;i++)
            {
                var fan=ship.engines[i];
                if(!fan)continue;
                Register(fan,"turbineSpoolAudio",Fx.Spool,.119f+i*.381966f,Fx.CockpitSpool);
                Register(fan,"turbineIntakeAudio",Fx.Fan,.013f+i*.618034f);
            }
            // Never mutate an emitter in the encyclopedia or another aircraft.
            foreach(var v in voices)
            {
                if(v.source&&v.exterior&&v.interior&&v.source.transform.IsChildOf(a.transform))continue;
                Plugin.InfoLine("AC-91 kept original flight sounds. Source unavailable for "+v.outside);
                voices.Clear();return;
            }
            Set(a,"turbineAirExteriorSound",Mechanics.Clip(Fx.Core));
            Set(a,"turbineAirInteriorSound",Mechanics.Clip(Fx.CockpitCore));
            Set(a,"turbineAirBasePitch",.62f);
            Set(a,"turbineAirPitchRange",.43f);
            foreach(var fan in ship.engines)
            {
                if(!fan)continue;
                Set(fan,"exteriorSpoolSound",Mechanics.Clip(Fx.Spool));
                Set(fan,"interiorSpoolSound",Mechanics.Clip(Fx.CockpitSpool));
                Set(fan,"turbineAudioBasePitch",.72f);
                Set(fan,"turbineAudioPitchRange",.46f);
                Set(fan,"turbineAudioVolume",SpoolLevel);
            }
            interior=Get<bool>(a,"usingCockpitSounds");
            foreach(var voice in voices)voice.Install(interior);
            fansActive=FansActive();
        }
        bool FansActive()=>voices.Count>6&&voices[6].source&&voices[6].source.isActiveAndEnabled;
        internal void Perspective()
        {
            if(voices.Count==0)return;
            // All eight play-on-awake fans can restart on the same sample
            // after crossing the native distance cutoff on a second pass.
            bool near=FansActive();
            if(near&&!fansActive)for(int i=6;i<voices.Count;i++)voices[i].Stagger();
            fansActive=near;
            bool cabin=voices[0].Current==Fx.CockpitCore;
            if(!cabin&&near)
            {
                // At high power the standard spool envelope drops almost to
                // zero. Keep a turbine note through the broadband exhaust.
                // Each shaft follows its own RPM and the native distance gate.
                float full=.149f*Lerp(1,.24f,seal);
                for(int i=0;i<listeners.Count;i++)
                {
                    var motor=listeners[i].engine;
                    var shaft=voices[6+i*2].source;
                    if(!motor||!shaft||!shaft.isActiveAndEnabled||!shaft.isPlaying||motor.GetMaxRPM()<=0)continue;
                    float rpm=Clamp01(motor.GetRPMRatio());
                    float tone=full*rpm*rpm;
                    if(shaft.volume<tone)shaft.volume=tone;
                }
            }
            if(cabin==interior)return;
            interior=cabin;
            foreach(var v in voices)v.Perspective(cabin);
        }
        // Only change the participating ship for the local visitor. Filters stay
        // off for the captain, a second carrier, observers and exterior cameras.
        readonly List<AudioLowPassFilter> liners=new List<AudioLowPassFilter>(10);
        bool filterReady;
        float outsideLevel;
        internal float seal;
        internal void Enclose(Aircraft a,float target)
        {
            if(voices.Count==0||target==seal)return;
            if(!filterReady)
            {
                filterReady=true;
                outsideLevel=Get<float>(a,"flightSoundVolume");
                foreach(var v in voices)
                {
                    if(!v.source||v.source.GetComponent<AudioLowPassFilter>())continue;
                    var f=v.source.gameObject.AddComponent<AudioLowPassFilter>();
                    f.lowpassResonanceQ=1;
                    liners.Add(f);
                }
            }
            seal=MoveTowards(seal,target,Min(.1f,Time.unscaledDeltaTime)*2.65f);
            float cutoff=Lerp(21900,710,1-Pow(1-seal,2.4f));
            foreach(var f in liners)
            {
                if(!f)continue;
                f.enabled=seal>0;
                f.cutoffFrequency=cutoff;
            }
            float gain=Lerp(1,.24f,seal);
            Set(a,"flightSoundVolume",outsideLevel*gain);
            foreach(var pair in listeners)if(pair.engine)Set(pair.engine,"turbineAudioVolume",SpoolLevel*gain);
        }
        internal void Report()
        {
            foreach(var v in voices)v.Report();
        }
        internal void Detach()
        {
            foreach(var pair in listeners)if(pair.engine)pair.engine.OnEngineDisable-=pair.disabled;
            listeners.Clear();voices.Clear();
            foreach(var f in liners)if(f)UnityEngine.Object.Destroy(f);
            liners.Clear();
        }
    }

    public sealed partial class Palisade
    {
        internal FlightSound flightSound;
        AudioSource cabinAir,wind,gearMotor,runway,gearNoise,structure,failure,relay;
        bool hearing,weighted,poweredLast,brakes;
        float lastLand,damageAt,failureAt,brokenAt,strainAt,lastSink,brakeAt;
        LandingGear.GearState previousGear;
        int previousSupply;
        bool InSeat=>internalView&&plane&&GameManager.IsLocalAircraft(plane);
        bool Ears(float range)=>bound&&plane&&bays[0]!=null&&!GameManager.IsHeadless&&Time.timeScale>0&&
            CameraStateManager.i&&(CameraStateManager.i.transform.position-transform.position).sqrMagnitude<range*range;

        void LinkSound()
        {
            if(bays[0]==null||GameManager.IsHeadless)return;
            try
            {
                flightSound=new FlightSound(this);
                // Each truck plays the same fold and latch clips in sync.
                // Share one level between them. Preserve tire, skid and failure audio.
                float perTruck=Mechanics.Gain/Max(1,trucks.Count);
                foreach(var truck in trucks.Values)
                {
                    var leg=truck.controller;
                    if(!leg)continue;
                    Set(leg,"foldVolume",Get<float>(leg,"foldVolume")*perTruck);
                    Set(leg,"latchVolume",Get<float>(leg,"latchVolume")*perTruck);
                }
            }
            catch(Exception e){Plugin.Fault("AC-91 flight audio. "+e);}
        }
        void GroundNoise(Fx id,Vector3 position,float volume,float pitch)
        {
            if(!Ears(285)||Mechanics.Gain<=0)return;
            if(!gearNoise)gearNoise=Mechanics.Source(plane,"Undercarriage",true,32,320);
            gearNoise.transform.localPosition=position;
            Mechanics.Once(gearNoise,id,volume*Mechanics.Gain,pitch);
        }
        internal void EngineFailure(Turbofan engine)
        {
            if(!engine||!Ears(390)||Time.time<failureAt||Mechanics.Gain<=0)return;
            failureAt=Time.time+.47f;
            if(!failure)failure=Mechanics.Source(plane,"Compressor",true,44,420);
            failure.transform.localPosition=transform.InverseTransformPoint(engine.transform.position);
            Mechanics.Once(failure,Fx.Surge,.45f*Mechanics.Gain,.91f);
        }
        void StrikeSound(AeroPart part,bool split)
        {
            if(!part||!Ears(400)||Mechanics.Gain<=0||!plane.networked)return;
            if(part.hitPoints>=100&&!split)return;
            bool spar=split&&(part.name.StartsWith("OUT.")||part.name.StartsWith("MID.")||part.name=="BOW");
            // Child panels break in groups. Play one body reaction for the hit,
            // then at most one major tear even if many fasteners detach.
            if(spar&&Time.time<brokenAt||!spar&&Time.time<damageAt)return;
            if(spar)brokenAt=Time.time+1.6f;
            if(!structure)structure=Mechanics.Source(plane,"Bulkhead",true,52,425);
            structure.transform.localPosition=transform.InverseTransformPoint(part.transform.position);
            Fx cue=spar?Fx.Tear:split||part.hitPoints<1?Fx.Crush:Fx.Strike;
            if(!split&&part.hitPoints>=1&&part.hitPoints<45&&Time.time>=strainAt)
            {
                cue=Fx.Strain;strainAt=Time.time+3;
            }
            damageAt=Time.time+(spar?1.2f:split?.52f:.27f);
            Mechanics.Once(structure,cue,Mechanics.Gain*(spar?.47f:split?.355f:.30f),.8f+.044f*(part.name.Length%6));
        }
        void Airflow(bool seat,float coverage)
        {
            // CameraStateManager.Update writes this frame's speed/density gain.
            // Use one wind layer in the seat. The camera resumes normal control
            // on its next Update, including after a change of aircraft.
            var cam=CameraStateManager.i;
            if(!cam||!cam.isActiveAndEnabled||!LevelInfo.i)
            {
                Mechanics.Quiet(wind);
                return;
            }
            var stock=cam.windNoiseExternal;
            if(cam.followingUnit!=plane)
            {
                // Only the local visitor looking from inside this closed lift.
                if(coverage>0&&stock)stock.volume*=Lerp(1,.1f,coverage);
                Mechanics.Quiet(wind);
                return;
            }
            // Third-person follow has engines and mechanical sounds only.
            // Free flight cameras retain the game's own listener behaviour.
            if(cam.currentState==cam.freeState||PalisadeAudio.Exterior(cam))
            {
                Mechanics.Quiet(wind);
                if(stock&&cam.currentState!=cam.freeState)stock.volume=0;
                return;
            }
            float gain=Mechanics.Wind;
            bool cockpit=seat&&CameraStateManager.cameraMode==CameraMode.cockpit&&gain>0&&Mechanics.Flight>0;
            if(cockpit&&(!stock||!stock.mute))
            {
                float air=InverseLerp(26,214,plane.speed);
                float speed=stock&&stock.isActiveAndEnabled?Min(stock.volume,air):air*.65f;
                float level=speed*gain*Mechanics.Flight*(.82f+.18f*gear);
                Mechanics.Loop(ref wind,plane,Fx.Wind,Vector3.zero,level,.71f+.43f*air,seed:.205f);
                if(stock&&wind&&stock.outputAudioMixerGroup&&wind.outputAudioMixerGroup!=stock.outputAudioMixerGroup)
                    wind.outputAudioMixerGroup=stock.outputAudioMixerGroup;
            }
            else Mechanics.Quiet(wind);
            if(stock)stock.volume=wind&&wind.isPlaying?0:stock.volume*gain;
        }
        void AirframeSound()
        {
            if(!bound||bays[0]==null||GameManager.IsHeadless)return;
            float coverage=0;
            if(CameraStateManager.i&&CameraStateManager.cameraMode==CameraMode.cockpit)
                foreach(var b in bays)
                    if(b!=null&&b.stage>=Stage.Hoist&&b.guest&&CameraStateManager.i.followingUnit==b.guest&&GameManager.IsLocalAircraft(b.guest))
                        coverage=(1-b.open)*Clamp01(1-b.depth*2f);
            flightSound?.Perspective();
            flightSound?.Enclose(plane,coverage);
            if(Mechanics.Monitoring)flightSound?.Report();
            bool near=Ears(310)&&plane.rb;
            bool seat=near&&InSeat&&!plane.disabled;
            Airflow(seat,coverage);
            if(!near)
            {
                if(hearing)
                {
                    Mechanics.Quiet(cabinAir);
                    Mechanics.Quiet(runway);Mechanics.Quiet(gearMotor);
                    hearing=false;
                }
                return;
            }
            float rpm=0;
            foreach(var f in engines)if(f&&f.GetMaxRPM()>0)rpm+=Clamp01(f.GetRPMRatio());
            rpm/=8;
            float extras=seat?Mechanics.Flight:0;
            bool power=Powered&&!plane.disabled;
            var here=Vector3.zero;
            // Small equipment fans need power. Slipstream survives total engine loss.
            float bed=seat?extras*(.055f+rpm*.022f):Mechanics.Flight*coverage*.075f;
            if(!seat&&coverage<=0)Mechanics.Quiet(cabinAir);
            else Mechanics.Loop(ref cabinAir,plane,Fx.Cabin,here,power?bed:0,seat?.93f+.13f*rpm:.82f,seed:.36f);
            if(seat&&hearing&&(poweredLast!=power||isolated!=previousSupply)&&Mechanics.Gain>0)
            {
                if(!relay)relay=Mechanics.Source(plane,"Electrical contactor",false);
                Mechanics.Once(relay,Fx.Relay,.42f*Mechanics.Gain,power?.78f:.62f);
            }
            previousSupply=isolated;poweredLast=power;
            var mode=plane.gearState;
            bool moving=mode==LandingGear.GearState.Extending||mode==LandingGear.GearState.Retracting;
            var position=new Vector3(0,-3,8);
            int wheels=0;Vector3 wheelAt=Vector3.zero;
            if(gear>.88f)
                foreach(var pair in trucks)
                {
                    var item=pair.Value.controller;
                    if(!pair.Key||pair.Key.IsDetached()||!item||!item.WeightOnWheel(.003f))continue;
                    wheelAt+=transform.InverseTransformPoint(item.transform.position);wheels++;
                }
            bool down=wheels>0;
            float road=plane.rb.linearVelocity.magnitude;
            if(down)position=wheelAt/wheels;
            if(hearing&&previousGear!=mode)
            {
                if(moving)GroundNoise(mode==LandingGear.GearState.Extending?Fx.Uplock:Fx.Downlock,position,.25f,.79f);
                else if(previousGear==LandingGear.GearState.Extending||previousGear==LandingGear.GearState.Retracting)
                    GroundNoise(gear>.5f?Fx.Downlock:Fx.Uplock,position,.34f,gear>.5f?.72f:.88f);
            }
            if(hearing&&down&&!weighted&&road>7&&Time.time>=lastLand)
            {
                lastLand=Time.time+2.2f;
                GroundNoise(Fx.Touchdown,position,Lerp(.18f,.43f,InverseLerp(.25f,4,lastSink)),.86f);
            }
            var input=plane.GetInputs();
            bool braking=down&&input!=null&&input.brake>.28f;
            if(hearing&&braking&&!brakes&&road>8&&Time.time>brakeAt&&Time.time>lastLand-.95f)
            {
                brakeAt=Time.time+3;
                GroundNoise(Fx.Vent,position,.135f,.72f);
            }
            brakes=braking;weighted=down;previousGear=mode;
            lastSink=-plane.rb.linearVelocity.y;
            float gain=Mechanics.Gain;
            Mechanics.Loop(ref gearMotor,plane,Fx.Hydraulic,new Vector3(0,-3,8),moving?gain*.165f:0,
                mode==LandingGear.GearState.Retracting?.91f:.78f,32,330,.18f);
            float load=Clamp01(wheels*.22f);
            float ground=down?InverseLerp(.8f,68,road):0;
            Mechanics.Loop(ref runway,plane,Fx.Roll,position,gain*load*Sqrt(ground)*(braking?.27f:.225f),.63f+.54f*ground,37,335,.117f);
            hearing=true;
        }
    }
}

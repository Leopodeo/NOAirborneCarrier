using System;
using System.IO;
using UnityEngine;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    internal enum Fx
    {
        Switch,Latch,Shutter,Hoist,Release,
        Fan,Exhaust,Cabin,Wind,
        Uplock,Hydraulic,Downlock,Touchdown,Roll,
        Coupler,Pump,Transfer,Loader,Vent,Seal,
        Push,Detent,Guard,Toggle,Relay,Lever,
        Tick,Confirm,Reject,Strike,Strain,Tear,Crush,Surge,
        FarIntake,FarExhaust,Idle,Core,CockpitCore,Spool,CockpitSpool
    }

    // Only the Palisade's recordings are here. Let the game apply master gain,
    // effects mixing, radio ducking, camera occlusion and speaker output.
    internal static class Mechanics
    {
        internal const int Count=(int)Fx.CockpitSpool+1;
        static readonly AudioClip[] clips=new AudioClip[Count];
        static readonly int[] sizes=new int[Count];
        static readonly long[] offsets=new long[Count];
        static bool failed,indexed;
        static float Level(float gain)=>float.IsNaN(gain)?0:Clamp01(gain);
        internal static float Gain=>GameManager.IsHeadless||failed?0:Level(Plugin.Mechanical.Value);
        internal static float Signals=>GameManager.IsHeadless||failed?0:Level(Plugin.Signals.Value);
        internal static float Flight=>GameManager.IsHeadless||failed?0:Level(Plugin.Flight.Value);
        internal static float Wind=>Level(Plugin.Wind.Value);
        internal static float GearVoice=>Level(Plugin.GearVoice.Value);

        // The small optional test assembly observes only Palisade sound events.
        // No callback, file, timer or sample tap is installed for regular play.
        internal static event Action<AudioSource,Fx,float,bool> Monitor;
        internal static bool Monitoring=>Monitor!=null;
        internal static void Record(AudioSource s,Fx id,float level,bool loop)
        {
            if(level>.00005f&&s&&s.isActiveAndEnabled&&!s.mute)Monitor?.Invoke(s,id,level,loop);
        }
        internal static bool NativeVoice(Fx id)=>id==Fx.Fan||id==Fx.Exhaust||id>=Fx.FarIntake;
        internal static float Trim(Fx id)
        {
            if(!NativeVoice(id))return 1;
            // Adjust the recordings once at decode. The game continues to
            // drive every source's gain, even during spool-down and failure.
            // Each factor leaves more than 4 dB of PCM headroom at Flight=1.
            float scale=id switch
            {
                Fx.CockpitCore=>1.84f,
                Fx.CockpitSpool=>1.55f,
                Fx.Core=>1.38f,
                Fx.Spool=>1.62f,
                Fx.Fan=>.96f,
                Fx.Idle=>.88f,
                Fx.Exhaust=>.93f,
                Fx.FarIntake=>1.14f,
                Fx.FarExhaust=>1.07f,
                _=>1f
            };
            return scale*Flight;
        }
        static void Index(BinaryReader read)
        {
            if(new string(read.ReadChars(8))!="AC91FX02"||read.ReadInt32()!=48000||read.ReadInt32()!=Count)
                throw new InvalidDataException("Sound bank header");
            for(int i=0;i<Count;i++)
            {
                if(read.ReadString()!=((Fx)i).ToString())throw new InvalidDataException("Sound order at "+i);
                int n=read.ReadInt32();
                if(n<1920||n>480000)throw new InvalidDataException("Sound length at "+i);
                sizes[i]=n;offsets[i]=read.BaseStream.Position;
                read.BaseStream.Seek(2*n,SeekOrigin.Current);
            }
            if(read.BaseStream.Position!=read.BaseStream.Length)throw new InvalidDataException("Sound bank length");
            indexed=true;
        }
        internal static AudioClip Clip(Fx name)=>Clip((int)name);
        internal static AudioClip Clip(int index)
        {
            if(GameManager.IsHeadless||failed||(uint)index>=Count)return null;
            if(clips[index])return clips[index];
            try
            {
                using var input=typeof(Mechanics).Assembly.GetManifestResourceStream("AC91.Mechanics");
                using var bank=new BinaryReader(input);
                if(!indexed)Index(bank);
                var id=(Fx)index;
                input.Position=offsets[index];
                int count=sizes[index];
                byte[] bytes=bank.ReadBytes(2*count);
                var samples=new float[count];
                float scale=Trim(id)/32768f;
                for(int j=0;j<count;j++)samples[j]=(short)(bytes[j*2]|bytes[j*2+1]<<8)*scale;
                var sound=AudioClip.Create("AC-91 / "+id,count,1,48000,false);
                sound.hideFlags=HideFlags.HideAndDontSave;
                if(!sound.SetData(samples,0))
                {
                    UnityEngine.Object.Destroy(sound);
                    throw new InvalidDataException("Sound data at "+id);
                }
                return clips[index]=sound;
            }
            catch(Exception e)
            {
                failed=true;Plugin.Fault("Palisade sound bank unavailable. "+e);return null;
            }
        }
        internal static AudioSource Source(Aircraft a,string name,bool spatial,float near=12,float far=205)
        {
            var obj=new GameObject("AC-91 / "+name);
            obj.transform.SetParent(a.transform,false);
            var result=obj.AddComponent<AudioSource>();
            result.playOnAwake=false;
            result.dopplerLevel=0;
            result.priority=spatial?164:100;
            result.spatialBlend=spatial?1:0;
            result.rolloffMode=AudioRolloffMode.Logarithmic;
            result.minDistance=near;result.maxDistance=far;
            if(SoundManager.i)result.outputAudioMixerGroup=SoundManager.i.EffectsMixer;
            return result;
        }
        internal static void Once(AudioSource source,Fx id,float gain,float pitch=1)
        {
            if(!source||gain<=0||Time.timeScale<=0||!source.isActiveAndEnabled)return;
            var clip=Clip(id);
            if(!clip)return;
            source.pitch=pitch;
            gain=Clamp01(gain);
            source.PlayOneShot(clip,gain);
            if(Monitoring)Record(source,id,gain*source.volume,false);
        }
        static AudioSource map;
        static float mapAt;
        internal static void MapClick()
        {
            if(Gain<=0||!GameplayUI.i||!SoundManager.i||PlayerSettings.cinematicMode||Time.unscaledTime<mapAt)return;
            if(!map)
            {
                var obj=new GameObject("AC-91 / Map selection");
                obj.transform.SetParent(GameplayUI.i.transform,false);
                map=obj.AddComponent<AudioSource>();map.playOnAwake=false;
                map.outputAudioMixerGroup=SoundManager.i.InterfaceMixer;
                map.spatialBlend=0;map.dopplerLevel=0;
            }
            mapAt=Time.unscaledTime+.081f;
            Once(map,Fx.Push,.26f*Gain,1.12f);
        }
        internal static void Quiet(AudioSource s)
        {
            if(!s)return;
            s.volume=0;
            if(s.isPlaying)s.Stop();
        }
        // One voice per continuously moving component. Sustain only while
        // motion is real and ramp both edges before starting or stopping.
        internal static void Loop(ref AudioSource s,Aircraft a,Fx id,Vector3 position,float volume,float pitch,
                                  float near=0,float far=250,float seed=0,float ramp=.88f)
        {
            if(Time.timeScale<=0){Quiet(s);return;}
            if(!s)
            {
                if(volume<=.0001f||!a)return;
                var clip=Clip(id);if(!clip)return;
                s=Source(a,id.ToString(),near>0,Max(1,near),far);
                s.clip=clip;s.loop=true;s.volume=0;s.pitch=pitch;
            }
            if(!s.clip||!s.isActiveAndEnabled)return;
            s.transform.localPosition=position;
            float dt=Min(Time.unscaledDeltaTime,.1f);
            s.volume=MoveTowards(s.volume,Clamp01(volume),dt*ramp);
            if(s.volume<=0){if(s.isPlaying)s.Stop();return;}
            if(!s.isPlaying)
            {
                s.pitch=pitch;
                s.timeSamples=FloorToInt(Repeat(seed,1f)*s.clip.samples);
                s.Play();
            }
            else s.pitch=MoveTowards(s.pitch,pitch,dt*1.25f);
            if(Monitoring)Record(s,id,s.volume,true);
        }
        internal static void Clear()
        {
            Monitor=null;
            if(map)UnityEngine.Object.Destroy(map.gameObject);map=null;
            for(int i=0;i<Count;i++)if(clips[i])UnityEngine.Object.Destroy(clips[i]);
            Array.Clear(clips,0,Count);
        }
    }
}

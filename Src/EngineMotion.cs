using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    public sealed partial class Palisade
    {
        readonly List<FanDrive> fanDrives=new List<FanDrive>(8);

        void LinkFan(MovingPiece piece)
        {
            var tag=piece.Shape.follows;
            FanDrive drive=null;
            foreach(var current in fanDrives)if(current.mount==piece.owner){drive=current;break;}
            if(drive==null)
            {
                drive=new FanDrive(piece.owner,fanDrives.Count);
                fanDrives.Add(drive);
            }
            if(tag=="TF91/shaft")drive.shaft=piece;
            else drive.duct=piece;
        }

        // A shaft and its fixed liner share a native damage section. The rotor
        // origin is the centre of its blade circle, never the swept lip normal.
        sealed class FanDrive
        {
            internal readonly AeroPart mount;
            internal MovingPiece shaft,duct;
            readonly Turbofan fan;
            readonly Assets.FanMeshes stages;
            static readonly int baseColor=Shader.PropertyToID("_BaseColor");
            bool initialized,damaged,failed,running;
            int finish;
            float phase,n1;
            Mesh shown;
            internal FanDrive(AeroPart part,int index)
            {
                mount=part;
                stages=Assets.FanStages[part.name];
                phase=Repeat(137.508f*(index+1),360f);
                fan=part.GetComponentInChildren<Turbofan>(true);
                if(fan)
                {
                    fan.OnEngineDamage+=Damage;
                    fan.OnEngineDisable+=Fail;
                }
            }

            void Damage()=>damaged=true;
            void Fail()=>failed=true;
            internal void Release()
            {
                if(!fan)return;
                fan.OnEngineDamage-=Damage;
                fan.OnEngineDisable-=Fail;
            }

            static void Darken(MovingPiece piece,MaterialPropertyBlock block,Color tint)
            {
                if(!piece||!piece.surface)return;
                piece.surface.GetPropertyBlock(block);
                block.SetColor(baseColor,tint);
                piece.surface.SetPropertyBlock(block);
            }
            void DamageFinish(int state)
            {
                if(state==finish)return;
                finish=state;
                var block=new MaterialPropertyBlock();
                var tint=state==2?new Color(.49f,.41f,.36f):state==1?new Color(.79f,.74f,.70f):Color.white;
                Darken(duct,block,tint);
                Darken(shaft,block,state==2?new Color(.66f,.61f,.56f):tint);
            }

            internal void Tick(float dt,bool bound)
            {
                if(!mount||!shaft||!shaft.filter)return;
                float input=fan&&fan.GetRPM()>0?Clamp01(fan.GetRPMRatio()):0;
                if(!initialized&&bound)
                {
                    initialized=true;
                    failed|=!fan||!Native.Get<bool>(fan,"operable");
                    damaged|=fan&&Native.Get<float>(fan,"condition")<.999f;
                    n1=input;
                }
                bool outOfService=failed||!fan||mount.hitPoints<=0||mount.IsDetached();
                DamageFinish(outOfService?2:damaged||mount.hitPoints<65?1:0);
                if(outOfService)
                    n1=MoveTowards(n1,0f,.38f*dt);
                else
                    // Native Turbofan already integrates the throttle response.
                    // Filter jumps from replicated RPM samples, not the throttle.
                    n1=MoveTowards(n1,input,1.65f*dt);

                // Above the blade-passage sampling limit the rendered geometry
                // represents the shutter integral. Hysteresis prevents popping
                // on the transition, including wind-down after engine loss.
                running=n1>(running?.038f:.064f);
                var mesh=running?stages.running:outOfService?stages.failed:shaft.Shape.regular;
                if(shown!=mesh)
                {
                    shaft.filter.sharedMesh=mesh;
                    shown=mesh;
                }
                // A geared, roughly three-metre fan at 1450 RPM has a tip speed
                // around 230 m/s. Bound the visible angular step so neither the
                // 23 low-speed blades nor the spinner stripe run backwards.
                float advance=1450f*6f*n1*dt;
                float limit=running?46f+48f*n1:360f/23f*.365f;
                phase=Repeat(phase-Min(advance,limit),360f);
                shaft.transform.localRotation=shaft.neutral*Quaternion.AngleAxis(phase,Vector3.forward);
            }
        }
    }
}

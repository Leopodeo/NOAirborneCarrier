using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace AirborneCarrier
{
    internal sealed partial class Bay
    {
        LiftPreview preview;
        LiftPreview[] models=new LiftPreview[Wing.Types.Length];
        Sortie displayed;
        bool Showing
        {
            get
            {
                if(!ship||open<.002f&&!guest&&!ship.LiftVisible(side)||GameManager.IsHeadless||!ship.parts[wall]||ship.parts[wall].IsDetached())return false;
                var cm=CameraStateManager.i;
                return !cm||(cm.transform.position-ship.transform.position).sqrMagnitude<1000000f;
            }
        }
        Light[] workLights;
        void Illuminate(bool show)
        {
            if(!show||Damaged||!ship.Active||!ship.Powered)
            {
                if(workLights!=null)foreach(var lamp in workLights)if(lamp)lamp.enabled=false;
                return;
            }
            if(workLights==null)
            {
                workLights=new Light[3];
                for(int k=0;k<workLights.Length;k++)
                {
                    var socket=new GameObject(label+" lift flood "+k);
                    var t=socket.transform;
                    t.SetParent(ship.parts[wall].transform,false);
                    int sign=k==1?-1:1;
                    if(side==1)sign=-sign;
                    t.position=ship.transform.TransformPoint(center+new Vector3(sign*7.9f,k==1?-2.4f:-3.15f,(k-1)*14));
                    t.rotation=ship.transform.rotation*Quaternion.LookRotation(new Vector3(-sign*.95f,k==1?-.46f:.28f,(1-k)*.31f),Vector3.up);
                    var spot=socket.AddComponent<Light>();
                    spot.type=LightType.Spot;spot.spotAngle=109;spot.innerSpotAngle=64;
                    spot.shadows=LightShadows.None;spot.range=k==1?32:22;
                    spot.color=new Color(.9f,.955f,1);
                    workLights[k]=spot;
                }
            }
            for(int i=0;i<workLights.Length;i++)
                if(workLights[i])
                {
                    workLights[i].enabled=true;
                    workLights[i].intensity=(i==1?765:506)*Mathf.SmoothStep(0,1,guest||ship.LiftVisible(side)?1:open);
                }
        }
        internal void DrawAircraft()
        {
            FoldGuest();
            HangarUpdate();
            bool show=Showing;
            Illuminate(show);
            if(!show)return;
            if(models.Length<Wing.Types.Length)Array.Resize(ref models,Wing.Types.Length);
            for(int i=0;i<capacity;i++)
                if(Loaded(i)&&models[manifest[i].kind]==null)models[manifest[i].kind]=new LiftPreview(Wing.Type(manifest[i].kind));
            preview=models[choice];
            if(preview!=null&&displayed!=plan)
            {
                displayed=plan;preview.Prepare(plan);
            }
            foreach(var model in models)model?.Begin();
            for(int i=0;i<capacity;i++)
            {
                if(!Loaded(i))continue;
                bool selected=slot==i;
                float down=selected?Ease(depth):0;
                var position=Axis(i)-Vector3.up*(1-down)*.36f;
                models[manifest[i].kind].Show(ship.transform,position,selected&&plan!=null,2.4f*down,FoldProfile.AtDrop(Length*down));
            }
            foreach(var model in models)model?.End();
        }
    }
}

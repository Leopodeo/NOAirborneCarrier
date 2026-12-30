using System;
using System.Collections.Generic;
using UnityEngine;
using static AirborneCarrier.Native;

namespace AirborneCarrier
{
    // NavLights toggles each socket with the native key, gear and break events.
    // Bind only the lens submesh so adjacent hardware keeps its finish.
    public sealed class Lens:MonoBehaviour
    {
        public Renderer target;
        public int slot;
        public Color glow;
        public UnitPart section;
        public Light beam;
        MaterialPropertyBlock block;
        void SetLens(bool lit)
        {
            if(!target||slot<0)return;
            if(block==null)block=new MaterialPropertyBlock();
            block.Clear();
            if(lit&&section&&!section.IsDetached())block.SetColor("_EmissionColor",glow);
            else block.SetColor("_EmissionColor",Color.black);
            target.SetPropertyBlock(block,slot);
        }
        void OnEnable()=>SetLens(true);
        void OnDisable()=>SetLens(false);
        void LateUpdate()
        {
            if(!section||section.IsDetached()||section.hitPoints<=0){gameObject.SetActive(false);return;}
            if(beam)
            {
                bool deployed=Vector3.Dot(transform.forward,section.transform.forward)>.975f;
                beam.enabled=deployed;
            }
        }
    }

    internal sealed partial class Airframe
    {
        void Lighting()
        {
            var nav=a.gameObject.AddComponent<NavLights>();
            Set(nav,"aircraft",a);Set(a,"navLights",nav);
            var field=Field(nav,"navLights");
            var type=field.FieldType.GetElementType();
            var lamps=new List<object>();
            foreach(var item in a.GetComponentsInChildren<MovingPiece>(true))
            {
                var m=item.Shape.materials;
                if(m==null||item.Shape.hull)continue;
                for(int i=0;i<m.Length;i++)
                {
                    var mat=m[i];
                    if(!mat)continue;
                    bool landing=mat.name.EndsWith("Landing lens");
                    if(!landing&&!mat.name.EndsWith("Port")&&!mat.name.EndsWith("Starboard")&&!mat.name.EndsWith("Formation strips"))continue;
                    var obj=new GameObject("AC-91 / "+(landing?"Taxi light":"Position light"));
                    obj.transform.SetParent(item.transform,false);
                    var lens=obj.AddComponent<Lens>();
                    lens.section=item.owner;
                    lens.target=item.GetComponent<Renderer>();lens.slot=i;
                    lens.glow=Assets.NoGraphics?Color.black:mat.GetColor("_EmissionColor");
                    if(landing)
                    {
                        obj.transform.SetLocalPositionAndRotation(new Vector3(0,-.8f,0),Quaternion.Euler(96,0,0));
                        var beam=lens.beam=obj.AddComponent<Light>();
                        beam.type=LightType.Spot;
                        beam.range=175;beam.intensity=3100;beam.spotAngle=37;beam.innerSpotAngle=17;
                        beam.color=new Color(.91f,.95f,1);beam.shadows=LightShadows.None;
                    }
                    var light=Activator.CreateInstance(type,true);
                    Set(light,"objects",new[]{obj});
                    Set(light,"part",item.owner);
                    if(landing)Set(light,"gear",item.owner.GetComponentInChildren<LandingGear>(true));
                    Set(light,"controlState",Enum.ToObject(Field(light,"controlState").FieldType,landing?0:1));
                    lamps.Add(light);
                }
            }
            var entries=Array.CreateInstance(type,lamps.Count);
            for(int i=0;i<lamps.Count;i++)entries.SetValue(lamps[i],i);
            field.SetValue(nav,entries);
        }
    }
}

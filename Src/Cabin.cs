using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using U=UnityEngine.Object;
using static AirborneCarrier.Native;

namespace AirborneCarrier
{
    internal sealed partial class Airframe
    {
        void StatusOverlay(Transform library)
        {
            var atlas=new Texture2D(2,2,TextureFormat.RGBA32,false){name="AC-91 damage overlay"};
            if(!atlas.LoadImage(File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(Plugin.Instance.Info.Location),"Palisade.zones")))||atlas.width!=2048||atlas.height!=1792)
                throw new InvalidDataException("AC-91 status atlas");
            Display.MapAirframe(atlas);
            var obj=new GameObject("AC-91 Status",typeof(RectTransform));
            obj.transform.SetParent(library,false);
            var sizing=reference.GetAircraftParameters().StatusDisplay.GetComponent<RectTransform>();
            var panel=(RectTransform)obj.transform;
            panel.anchorMin=sizing.anchorMin;panel.anchorMax=sizing.anchorMax;
            panel.pivot=sizing.pivot;panel.sizeDelta=sizing.sizeDelta;
            Image Layer(string key,Sprite icon,Color color)
            {
                var image=new GameObject(key,typeof(RectTransform),typeof(CanvasRenderer),typeof(Image)).GetComponent<Image>();
                image.rectTransform.SetParent(panel,false);
                var rect=image.rectTransform;
                rect.anchorMax=Vector2.one;rect.anchorMin=Vector2.zero;
                rect.offsetMin=rect.offsetMax=Vector2.zero;
                image.sprite=icon;image.raycastTarget=false;image.color=color;
                return image;
            }
            var display=obj.AddComponent<StatusDisplay>();
            var outline=Sprite.Create(atlas,new Rect(1024,0,256,256),Vector2.one*.5f,100,0,SpriteMeshType.FullRect);
            Set(display,"aircraftBackground",Layer("AC-91 plan",outline,Color.white));
            var status=Get<List<PartStatusDisplay>>(display,"statusDisplays");
            int i=0;
            foreach(var section in Assets.Sections)
            {
                var sprite=Sprite.Create(atlas,new Rect((i%8)*256,(i/8)*256,256,256),Vector2.one*.5f,100,0,SpriteMeshType.FullRect);
                sprite.name=section.key;
                var layer=Layer(section.key,sprite,new Color(1,1,0,0));
                status.Add(new PartStatusDisplay{partImage=layer,redStatusThreshold=15});
                i++;
            }
            // The display already cached the mask pixels. All UI sprites
            // now sample from the GPU copy of this 2048 x 1792 atlas.
            atlas.Apply(false,true);
            def.aircraftParameters.StatusDisplay=obj;
        }
        Material liner;
        void Liner(Transform holder,Mesh outer)
        {
            if(Assets.NoGraphics)return;
            if(!liner)
            {
                var original=Assets.Shapes.First(x=>x.name=="Cabin / Instrument binnacle").materials[0];
                liner=new Material(original.shader){name="AC-91 | pressure shell"};
                liner.SetColor("_BaseColor",new Color(.174f,.203f,.226f));
                liner.SetFloat("_Smoothness",.21f);liner.SetFloat("_Metallic",.17f);
            }
            var mesh=U.Instantiate(outer);
            var idx=mesh.triangles;
            for(int j=0;j<idx.Length;j+=3){var a=idx[j];idx[j]=idx[j+2];idx[j+2]=a;}
            mesh.subMeshCount=1;mesh.triangles=idx;
            var normals=mesh.normals;
            for(int i=0;i<normals.Length;i++)normals[i]=-normals[i];
            mesh.normals=normals;
            mesh.UploadMeshData(true);
            var obj=Point(holder,"Inside facing",holder.position).gameObject;
            obj.AddComponent<MeshFilter>().sharedMesh=mesh;
            var r=obj.AddComponent<MeshRenderer>();r.sharedMaterial=liner;
            r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            r.enabled=false;inside.Add(r);
        }
    }
}

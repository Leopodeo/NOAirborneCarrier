using UnityEngine;
using UnityEngine.UI;

namespace AirborneCarrier
{
    // Diagram of the rack seen from above. Draw our own plan symbols on
    // the UI mesh, independent of map atlas alpha and texture settings.
    // Forward is always left, just like +Z in the packing diagram.
    internal sealed class BerthGlyph:MaskableGraphic
    {
        int type;
        internal void Display(int aircraft,Color tint)
        {
            color=tint;
            if(type!=aircraft){type=aircraft;SetVerticesDirty();}
        }
        protected override void OnPopulateMesh(VertexHelper v)
        {
            v.Clear();
            var r=GetPixelAdjustedRect();
            var shade=(Color32)color;
            void Pt(float x,float y)
                =>v.AddVert(new Vector3(r.xMin+.01f*x*r.width,r.center.y+.01f*y*r.height),shade,Vector2.zero);
            void Band(float from,float to,float a,float b,float c,float d)
            {
                for(int s=-1;s<=1;s+=2)
                {
                    int n=v.currentVertCount;
                    Pt(a,s*from);Pt(b,s*to);Pt(c,s*to);Pt(d,s*from);
                    if(s==1){v.AddTriangle(n,n+1,n+2);v.AddTriangle(n,n+2,n+3);}
                    else{v.AddTriangle(n,n+2,n+1);v.AddTriangle(n,n+3,n+2);}
                }
            }
            switch(type)
            {
                case 0:
                    Band(0,7,3,15,66,79);
                    Band(6,43,26,30,46,48);
                    Band(42,49,30,33,42,46);
                    Band(13,21,17,20,91,92);
                    Band(17,29,79,85,96,98);
                    Pt(78,-18);Pt(78,18);Pt(90,18);Pt(90,-18);
                    int n=v.currentVertCount-4;
                    v.AddTriangle(n,n+1,n+2);v.AddTriangle(n,n+2,n+3);
                    break;
                case 1:
                    Band(0,11,0,26,85,75);
                    Band(9,43,23,70,83,86);
                    Band(41,49,69,76,83,83);
                    Band(19,24,66,73,98,90);
                    break;
                case 2:
                    Band(0,7,1,25,95,97);
                    Band(6,14,24,41,84,86);
                    Band(11,46,34,57,72,65);
                    Band(45,48,57,61,72,72);
                    Band(5,28,69,85,98,90);
                    break;
                default:
                    Band(0,6,0,18,98,89);
                    Band(5,15,16,40,89,98);
                    Band(14,39,39,73,86,75);
                    Band(38,42,71,77,85,86);
                    Band(12,26,68,85,99,90);
                    break;
            }
        }
    }
}

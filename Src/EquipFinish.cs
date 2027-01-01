using UnityEngine;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    // One small material set shared by every aircraft. Albedo lives in sRGB,
    // the packed metal/smoothness and tangent-space normal maps are linear.
    internal static class EquipFinish
    {
        const int N=512;
        const float Tile=2.56f;
        static readonly Texture2D[] colour=new Texture2D[3], metal=new Texture2D[3], normal=new Texture2D[3];

        internal static void Map(Mesh mesh)
        {
            var p=mesh.vertices;
            var ns=mesh.normals;
            var uv=new Vector2[p.Length];
            for(int i=0;i<p.Length;i++)
            {
                var v=p[i];var n=ns[i];
                float x=Abs(n.x),y=Abs(n.y),z=Abs(n.z);
                // Project the independent hard faces at a common world scale.
                var t=y>=x&&y>=z?new Vector2(v.x,v.z):
                    x>z?new Vector2(v.z,v.y):new Vector2(v.x,v.y);
                uv[i]=t/Tile+new Vector2(.328f,.414f);
            }
            mesh.uv=uv;
            mesh.RecalculateTangents();
        }

        internal static void Apply(Material mat,int id)
        {
            if(Assets.NoGraphics)return;
            if(!colour[id])Bake(id);
            mat.SetColor("_BaseColor",Color.white);
            mat.SetTexture("_BaseMap",colour[id]);
            mat.SetTexture("_MetallicGlossMap",metal[id]);
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            mat.SetFloat("_Metallic",1);
            mat.SetFloat("_Smoothness",1);
            mat.SetTexture("_BumpMap",normal[id]);
            mat.EnableKeyword("_NORMALMAP");
            mat.SetFloat("_BumpScale",.8f);
        }

        static Texture2D Sheet(int id,string label,Color32[] texels,bool linear)
        {
            var t=new Texture2D(N,N,TextureFormat.RGBA32,true,linear){
                name="AC-91 / defence "+id+" / "+label,wrapMode=TextureWrapMode.Repeat,
                filterMode=FilterMode.Trilinear,anisoLevel=6};
            t.SetPixels32(texels);t.Apply(true,true);return t;
        }
        static byte Byte(float value)=>(byte)Clamp(RoundToInt(value),0,255);

        // Add periodic layers of brushed grain, sun fading and oil stains.
        // Generate the texture once at template construction without per-frame work.
        static void Layer(float[] dest,System.Random rng,int dx,int dy,float strength)
        {
            var field=new float[dx*dy];
            for(int i=0;i<field.Length;i++)field[i]=strength*((float)rng.NextDouble()*2-1);
            for(int y=0;y<N;y++)
            {
                float v=y*dy/(float)N;
                int a=(int)v,b=(a+1)%dy;
                v-=a;v=v*v*(3-2*v);
                for(int x=0;x<N;x++)
                {
                    float u=x*dx/(float)N;
                    int c=(int)u,d=(c+1)%dx;
                    u-=c;u=u*u*(3-2*u);
                    dest[y*N+x]+=LerpUnclamped(LerpUnclamped(field[a*dx+c],field[a*dx+d],u),
                        LerpUnclamped(field[b*dx+c],field[b*dx+d],u),v);
                }
            }
        }

        static void Bake(int id)
        {
            bool painted=id==0;
            var rng=new System.Random(625+id);
            var baseMap=new Color32[N*N];var mask=new Color32[N*N];
            var bumps=new Color32[N*N];
            var tint=new float[N*N];var height=new float[N*N];
            Layer(tint,rng,6,6,6);
            Layer(tint,rng,24,17,5);
            Layer(tint,rng,76,88,4);
            Layer(tint,rng,painted?118:12,358,painted?3:7);
            Layer(height,rng,99,90,1.3f);
            Layer(height,rng,15,192,1.2f);
            for(int y=0;y<N;y++)for(int x=0;x<N;x++)
            {
                int i=y*N+x;
                float variation=tint[i],grain=rng.Next(-5,6);
                float alloy=painted?45:id==1?165:205;
                float gloss=painted?77:id==1?96:125;
                float shade=(painted?111:id==1?48:82)+variation+grain;
                if(painted)
                {
                    // Stagger the seam lines and their rows of countersunk screws.
                    int row=y>>8,px=(x+row*128)&511,py=y&255;
                    int edge=Min(Min(px,511-px),Min(py,255-py));
                    float dirt=Clamp01(1-edge/13f);
                    shade+=((row==0?1:-1)*3)-dirt*10;
                    if(edge==0){height[i]-=16;shade-=38;gloss-=39;}
                    else if(edge==1){height[i]+=3;shade+=10;}
                    int du=((px+32)&63)-32,dv=Min(py,255-py)-6;
                    int df=((py+32)&63)-32,dg=Min(px,511-px)-6;
                    int r=Min(du*du+dv*dv,df*df+dg*dg);
                    if(r<=4){height[i]-=r>1?8:3;shade+=r>1?-43:-8;alloy=145;}
                    if(dirt>.32f&&variation+grain>8){shade+=13;alloy=165;gloss+=16;}
                }
                baseMap[i]=new Color32(Byte(shade-4),Byte(shade+1),Byte(shade+4),255);
                mask[i]=new Color32(Byte(alloy+variation*1.6f),0,0,Byte(gloss-variation*2+grain));
                height[i]+=.36f*grain;
            }
            for(int y=0;y<N;y++)for(int x=0;x<N;x++)
            {
                int i=y*N+x;
                float a=height[y*N+((x+N-1)%N)]-height[y*N+((x+1)%N)];
                float b=height[((y+N-1)%N)*N+x]-height[((y+1)%N)*N+x];
                var n=new Vector3(a,b,58).normalized;
                bumps[i]=new Color32(Byte(128+n.x*127),Byte(128+n.y*127),Byte(128+n.z*127),255);
            }
            colour[id]=Sheet(id,"coating",baseMap,false);
            metal[id]=Sheet(id,"surface",mask,true);
            normal[id]=Sheet(id,"relief",bumps,true);
        }
    }
}

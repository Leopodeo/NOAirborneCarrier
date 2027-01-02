using UnityEngine;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    public sealed partial class SupplyLiftArt
    {
        // Distances along the conveyor are positive aft. Geometry is in keel
        // space, with the origin under the landing datum and forward along +Z.
        // Keep the 7.3 m table inside the current keel. The donor's wings,
        // rotors and fuselage stay above the ship during the shallow stroke.
        const float DropDistance=.90f, TransferHeight=Upper-DropDistance;
        const float Stow=2.76f, RollStart=6.07f, RollEnd=17.88f, StoreHeight=4.08f;
        [SerializeField] Transform portHatch,starboardHatch,receivingShaft,conveyor,ram,parcel;
        [SerializeField] Transform twinLocks,lightLocks;
        bool docked;

        // The VL-49 forward wheels touch at Z=6.94, beyond the original nose
        // of the cargo pallet. Extend just the working surface and guide rails.
        static void NoseApron(Part pad)
        {
            pad.Box(0,-.132f,7.10f,7.30f,.263f,2.2f,chassis);
            pad.Box(0,-.305f,7.055f,7.12f,.09f,2.29f,seal);
            pad.Face(new Vector3(0,.001f,7.10f),X*7.26f,Z*2.166f,panel);
            pad.Face(new Vector3(0,.008f,7.98f),X*6.936f,Z*.152f,band);
            pad.Face(new Vector3(0,.009f,7.19f),X*1.6f,Z*.31f,keep);
            for(int i=-1;i<=1;i+=2)
            {
                pad.Box(i*3.012f,.002f,7.02f,.306f,.012f,1.868f,shadow);
                pad.Face(new Vector3(i*3.012f,.01f,7.02f),X*.25f,Z*1.8f,track,Steel);
                pad.Face(new Vector3(i*2.665f,.011f,7.02f),X*.055f,Z*1.84f,amber);
                for(int s=-1;s<=1;s+=2)
                    pad.Face(new Vector3(i*2.13f,.01f,6.94f+s*.525f),X*.72f,Z*.076f,white);
                pad.Face(new Vector3(i*3.654f,-.132f,7.10f),i*Z*1.85f,Y*.124f,band);
                pad.Face(new Vector3(i*1.99f,-.135f,8.205f),-X*1.46f,Y*.12f,band);
            }
        }

        void FitRestraints(Finish paint)
        {
            // Stow both sets inside the deck. Only the matching chocks rise,
            // once the landing joint has aligned the actual wheel positions.
            void Axle(Part locks,float x,float z,float radius,float width,float pair=0)
            {
                for(int s=-1;s<=1;s+=2)
                {
                    float k=z+s*(radius*.99f+pair);
                    float height=radius*.425f;
                    locks.Box(x,height*.49f,k,width,height,.16f,rubber);
                    locks.Box(x,height,k,width+.018f,.024f,.174f,amber);
                    locks.Face(new Vector3(x,height*.56f,k+s*.082f),-s*X*(width-.058f),Y*(height*.65f),band);
                    for(int side=-1;side<=1;side+=2)
                        locks.Box(x+side*width*.47f,.056f,k,.062f,.135f,.211f,rail,Steel);
                }
            }
            var large=new Part();var light=new Part();
            Axle(light,0,4.01f,.26f,.472f);
            for(int s=-1;s<=1;s+=2)
            {
                Axle(light,s*1.70f,-1.82f,.45f,.579f);
                Axle(large,s*2.13f,6.94f,.48f,.735f);
                Axle(large,s*2.96f,-3.865f,.48f,.735f,.535f);
            }
            twinLocks=large.Fit(table,"VL-49 bogie locks",paint).transform;
            lightLocks=light.Fit(table,"UH-90 wheel locks",paint).transform;
            twinLocks.gameObject.SetActive(false);
            lightLocks.gameObject.SetActive(false);
        }

        void FitReceiver(Crown roof,Transform mount,Part rim,Part windows,Part[] lids,Finish paint)
        {
            for(int i=-1;i<=1;i+=2)
            {
                var leaf=lids[i<0?2:3];
                float l=i<0?-Throat:0,r=i<0?0:Throat;
                leaf.Roof(roof,r,l,-Receiver,-Aft,-.092f,slate,8,24);
                leaf.Roof(roof,i*.024f-.023f,i*.024f+.023f,-Receiver,-Aft,.013f,seal,1,24);
                leaf.Roof(roof,i*.074f-.015f,i*.074f+.015f,-Receiver,-Aft,.017f,rail,1,24);
                // Seal the vertical edge on both sides of each lid.
                for(int j=0;j<20;j++)
                {
                    float a=Lerp(-Receiver,-Aft,j*.05f),b=Lerp(-Receiver,-Aft,(j+1)*.05f);
                    foreach(float u in new[]{l,r})
                    {
                        var p=new Vector3(u,roof.Top(u,a),a);
                        var q=new Vector3(u,roof.Top(u,b),b);
                        if(u==l)leaf.Quad(q-Y*.09f,q,p,p-Y*.09f,shadow);
                        else leaf.Quad(p-Y*.09f,p,q,q-Y*.09f,shadow);
                    }
                }
                float x=(Throat+.12f)*i;
                rim.Roof(roof,x-.12f,x+.12f,-Receiver,-Aft,.017f,seal,2,24);
                rim.Roof(roof,x-.096f,x+.096f,-Receiver,-Aft,.029f,edge,2,24);
                for(int j=0;j<8;j++)
                {
                    float z=-Aft-(j+.5f)*(Receiver-Aft)/8;
                    rim.Roof(roof,x-.07f,x+.07f,z-.316f,z+.316f,.039f,shadow);
                    if(j%2==0)windows.Roof(roof,x-.041f,x+.041f,z-.228f,z+.228f,.051f,white,1,1,Lens);
                    else rim.Roof(roof,x-.055f,x+.055f,z-.256f,z+.256f,.051f,grille);
                    float k=i*(Throat-.18f);
                    leaf.Roof(roof,k-.07f,k+.07f,z-.129f,z+.129f,.015f,seal);
                    leaf.Roof(roof,k-.034f,k+.034f,z-.082f,z+.082f,.025f,rail,1,1,Steel);
                }
                float stripe=1.135f*i;
                leaf.Roof(roof,stripe-.75f,stripe+.75f,-Aft-.182f,-Aft-.049f,.018f,band,5);
                leaf.Roof(roof,stripe-.684f,stripe+.684f,-Receiver+.082f,-Receiver+.284f,.018f,keep,5);
                for(int k=1;k<=2;k++)
                {
                    float z=-Aft-k*(Receiver-Aft)/3;
                    leaf.Roof(roof,l,r,z-.02f,z+.02f,.015f,seal,7);
                    leaf.Roof(roof,l,r,z+.023f,z+.05f,.015f,edge,7);
                }
                var leafTransform=leaf.Fit(mount,i<0?"Port freight shutter":"Starboard freight shutter",paint).transform;
                if(i<0)portHatch=leafTransform;else starboardHatch=leafTransform;
            }
            rim.Roof(roof,-Throat,Throat,-Receiver-.198f,-Receiver,.015f,seal,20);
            rim.Roof(roof,-Throat,Throat,-Receiver-.178f,-Receiver-.023f,.029f,edge,20);
            var shaft=new Part();
            var belt=new Part();
            var feet=new Part();
            ReceiverWell(roof,shaft);
            RollerBed(belt,feet);
            receivingShaft=shaft.Fit(mount,"Aft cargo intake",paint).transform;
            conveyor=belt.Fit(receivingShaft,"Transfer rollers",paint).transform;
            ram=feet.Fit(receivingShaft,"Transfer struts",paint).transform;
            var load=new Part();
            Container(load);
            parcel=load.Fit(receivingShaft,"Supply canister",paint).transform;
            parcel.gameObject.SetActive(false);
            receivingShaft.gameObject.SetActive(false);
        }

        static void ReceiverWell(Crown roof,Part shaft)
        {
            shaft.Box(0,.52f,-(Receiver+Aft)*.5f,4.72f,.08f,Receiver-Aft,shadow);
            shaft.Box(0,3.98f,-Aft-.041f,4.72f,6.96f,.065f,slate);
            // Stowage tunnel below the trailing lip, with a dark frame around
            // its mouth so the pallet disappears completely before retrieval.
            shaft.Box(0,3.32f,-Receiver-2.85f,4.72f,6.30f,.20f,shadow);
            shaft.Box(0,6.14f,-Receiver,4.72f,.86f,.17f,slate);
            shaft.Face(new Vector3(0,6.13f,-Receiver+.09f),-X*3.01f,Y*.28f,keep);
            shaft.Box(0,3.85f,-Receiver-1.10f,4.72f,.43f,3.48f,rail,Steel);
            for(int s=-1;s<=1;s+=2)
            {
                float x=s*(Throat+.013f);
                shaft.Box(x,3.33f,-Receiver-1.38f,.06f,6.20f,2.82f,seal);
                for(int j=0;j<12;j++)
                {
                    float a=-Aft-j*(Receiver-Aft)/12,b=-Aft-(j+1)*(Receiver-Aft)/12;
                    var p=new Vector3(x,roof.Top(x,a)-.448f,a);
                    var q=new Vector3(x,roof.Top(x,b)-.448f,b);
                    if(s<0){var tmp=p;p=q;q=tmp;}
                    shaft.Quad(new Vector3(x,.52f,p.z),p,q,new Vector3(x,.52f,q.z),panel);
                    float k=(a+b)*.5f,top=Min(p.y,q.y);
                    shaft.Box(x-.056f*s,top*.5f,k,.094f,top,.079f,shadow);
                    shaft.Box(x-.075f*s,top-.096f,k,.139f,.117f,.91f,rail,Steel);
                    // Offset recess behind the two small sliding covers.
                    shaft.Box(x+1.23f*s,top-.075f,k,2.49f,.096f,1.04f,shadow);
                    shaft.Box(x+2.42f*s,top+.137f,k,.096f,.65f,1.04f,shadow);
                }
            }
        }

        // A straight run under both donor ramps, eased slope down to the
        // internal conveyor and a level run into the stores compartment.
        static float DeckHeight(float distance)
        {
            const float entry=11.42f,exit=17.46f,radius=.96f;
            float t=Clamp(distance-entry,0,exit-entry);
            if(t<radius)t=t*t/(2*radius);
            else if(t>exit-entry-radius)
            {
                float end=exit-entry-t;
                t=exit-entry-radius-end*end/(2*radius);
            }
            else t-=radius*.5f;
            return Lerp(TransferHeight-.053f,StoreHeight,t/(exit-entry-radius));
        }
        static void RollerBed(Part belt,Part feet)
        {
            const int count=36;
            for(int j=0;j<count;j++)
            {
                float a=Lerp(RollStart,RollEnd,(float)j/count),b=Lerp(RollStart,RollEnd,(float)(j+1)/count);
                var p=new Vector3(0,DeckHeight(a),-a);
                var q=new Vector3(0,DeckHeight(b),-b);
                var c=(p+q)*.5f;
                belt.Face(c-Y*.113f,X*4.02f,p-q,shadow);
                belt.Tube(c-X*1.508f-Y*.089f,c+X*1.508f-Y*.089f,.089f,silver);
                for(int s=-1;s<=1;s+=2)
                {
                    var dx=X*(1.71f*s);
                    belt.Face(c+dx-Y*.037f,X*.37f,p-q,j%3==0?rail:slate,Steel);
                    var d=X*(2.001f*s);
                    belt.Face(c+d,X*.168f,p-q,j%4==0?amber:edge);
                    belt.Face(c+d+X*(.084f*s)-Y*.166f,s*(p-q),Y*.332f,rail);
                    belt.Face(c+d-X*(.084f*s)-Y*.166f,-s*(p-q),Y*.332f,shadow);
                    if(j%4==1)belt.Box(1.82f*s,c.y-.32f,c.z,.19f,.44f,.14f,seal);
                }
            }
            for(int i=0;i<3;i++)
            {
                float z=7.24f+i*2.08f;
                belt.Box(0,TransferHeight-.316f,-z,4.07f,.226f,.26f,rail,Steel);
                for(int s=-1;s<=1;s+=2)
                {
                    float x=1.539f*s;
                    feet.Tube(new Vector3(x,0,-z),new Vector3(x,1,-z),.101f,silver);
                    belt.Box(x,TransferHeight-.436f,-z,.334f,.105f,.316f,bronze);
                }
            }
        }
        // One reusable cargo shell for the short, guided transfer. The host
        // alone accounts for the native containers at the end of the run.
        static void Container(Part load)
        {
            load.Slab(1.108f,1.37f,.12f,.012f,.118f,chassis,rail);
            load.Box(0,.736f,0,2.066f,1.19f,2.548f,olive);
            load.Slab(1.062f,1.31f,.066f,1.31f,1.389f,caseEdge,rubber);
            load.Face(Y*1.392f,X*1.996f,Z*2.414f,crate);
            load.Face(Y*1.398f,X*1.134f,Z*.238f,label);
            for(int s=-1;s<=1;s+=2)
            {
                load.Face(new Vector3(1.039f*s,.732f,0),s*Z*2.468f,Y*1.066f,crate);
                load.Face(new Vector3(0,.732f,1.28f*s),-s*X*1.982f,Y*1.066f,crate);
                load.Face(new Vector3(0,.629f,1.284f*s),-s*X*1.235f,Y*.26f,label);
                load.Box(0,1.416f,.841f*s,2.171f,.041f,.097f,strap);
                for(int i=-1;i<=1;i+=2)
                {
                    load.Box(1.039f*i,.762f,1.259f*s,.108f,1.338f,.091f,rail,Steel);
                    load.Box(1.024f*i,1.379f,1.254f*s,.144f,.082f,.112f,bronze);
                    load.Box(1.063f*i,.762f,.841f*s,.043f,1.326f,.091f,strap);
                    load.Box(1.092f*i,.544f,.841f*s,.056f,.188f,.14f,strapLock,Steel);
                }
            }
        }

        internal void Landing(float depth,float slide,bool ibis,bool active)
        {
            if(!table||(!active&&!docked))return;
            docked=active;
            float down=active?Clamp01(depth):0;
            float y=Lerp(Lower,Upper,lastHigh)-DropDistance*down;
            table.localPosition=Y*y;
            stems.localScale=new Vector3(1,.21f+y-Lower,1);
            var locks=ibis?lightLocks:twinLocks;
            if(lightLocks.gameObject.activeSelf!=(ibis&&down>0))lightLocks.gameObject.SetActive(ibis&&down>0);
            if(twinLocks.gameObject.activeSelf!=(!ibis&&down>0))twinLocks.gameObject.SetActive(!ibis&&down>0);
            locks.localPosition=Y*Lerp(-.238f,0,SmoothStep(0,1,down/.14f));
            float unlock=Clamp01(down/.13f),clear=SmoothStep(0,1,(down-.13f)/.32f);
            float raised=SmoothStep(0,1,(down-.45f)/.55f);
            var retract=new Vector3((Throat+.072f)*clear,-.293f*unlock,0);
            starboardHatch.localPosition=retract;
            portHatch.localPosition=Vector3.Scale(retract,new Vector3(-1,1,1));
            if(receivingShaft.gameObject.activeSelf!=(down>0))receivingShaft.gameObject.SetActive(down>0);
            float sink=Stow*(1-raised);
            conveyor.localPosition=-Y*sink;
            ram.localPosition=Y*4.32f;
            ram.localScale=new Vector3(1,TransferHeight-.42f-4.32f-sink,1);
            bool moving=active&&slide>0&&slide<1;
            if(parcel.gameObject.activeSelf!=moving)parcel.gameObject.SetActive(moving);
            if(!moving)return;
            float hinge=ibis?3.61f:6.04f;
            float endpoint=ibis?7.53f:11.42f;
            float datum=ibis?.77f:.91f;
            float d=Lerp(hinge-.77f,20.18f,slide);
            float Path(float z)=>z<endpoint?Lerp(TransferHeight+datum,DeckHeight(endpoint),InverseLerp(hinge,endpoint,z)):DeckHeight(z);
            float front=Path(d-1.33f),rear=Path(d+1.33f);
            float pitch=Atan2(rear-front,2.66f)*Rad2Deg;
            float foot=Max(Path(d),(front+rear)*.5f)+.018f;
            parcel.localPosition=new Vector3(0,foot,-d);
            parcel.localRotation=Quaternion.AngleAxis(pitch,X);
            parcel.localScale=ibis?Vector3.one*.73f:Vector3.one;
        }
    }
}

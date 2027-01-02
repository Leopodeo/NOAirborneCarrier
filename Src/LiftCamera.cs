using UnityEngine;
using static UnityEngine.Mathf;
using static AirborneCarrier.Display;

namespace AirborneCarrier
{
    public sealed partial class Palisade
    {
        Camera liftCamera;
        RenderTexture liftImage;
        Texture routedFeed;
        bool cameraUnavailable;
        internal bool LiftVisible(int side)=>internalView&&page==3&&feedMode<=1&&lane==side&&liftCamera&&liftCamera.enabled;

        // The two bridge consoles share one monitor feed. Only render on an
        // instrument tick, after the lift crew have submitted this frame's meshes.
        // An ordinary render pass lets the game's own render pipeline service it.
        Texture LiftFeed()
        {
            var bay=bays[lane];
            if(bay==null||feedMode<=1&&bay.Damaged||!Active||GameManager.IsHeadless||cameraUnavailable)return null;
            if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)return null;
            if(!liftCamera||!liftImage||!liftImage.IsCreated())
            {
                DropLift();
                liftImage=new RenderTexture(384,256,16,RenderTextureFormat.ARGB32)
                {
                    name="AC-91 lift monitor",useMipMap=false,autoGenerateMips=false,
                    filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp
                };
                if(!liftImage.Create())
                {
                    cameraUnavailable=true;
                    DropLift();
                    return null;
                }
                var head=new GameObject("AC-91 / Lift camera");
                head.transform.SetParent(transform,false);
                var cam=liftCamera=head.AddComponent<Camera>();
                cam.enabled=false;
                cam.targetTexture=liftImage;
                cam.clearFlags=CameraClearFlags.SolidColor;
                cam.backgroundColor=new Color(.085f,.117f,.15f);
                cam.allowHDR=false;cam.allowMSAA=false;cam.allowDynamicResolution=false;
                cam.useOcclusionCulling=false;cam.depth=-20;
                cam.nearClipPlane=.16f;cam.farClipPlane=85;
                cam.aspect=1.5f;
            }
            int mask=1<<PhysicsLayers.Default|1<<PhysicsLayers.CockpitAndExternal|1<<gameObject.layer;
            mask|=1<<parts[bay.wall].gameObject.layer;
            if(bay.type&&bay.type.unitPrefab)mask|=1<<bay.type.unitPrefab.layer;
            liftCamera.cullingMask=mask&~(1<<PhysicsLayers.Cockpit|1<<PhysicsLayers.HUD|1<<PhysicsLayers.UI);
            // Fixed forward jamb, pan down the lift axis as the carriage descends.
            float lower=SmoothStep(0,1,bay.depth);
            var offset=new Vector3(lane==0?-5.7f:5.7f,-2.65f,10.6f);
            var aim=new Vector3(0,-.55f-Bay.Length*lower,0);
            liftCamera.transform.SetLocalPositionAndRotation(bay.center+offset,Quaternion.LookRotation(aim-offset,Vector3.up));
            liftCamera.fieldOfView=Lerp(70,49,lower);
            liftCamera.farClipPlane=feedMode<=1?130:3500;
            if(feedMode>0)
            {
                Vector3 from,to;
                switch(feedMode)
                {
                    case 1:from=bay.center+new Vector3(0,-7.3f,-11f);to=bay.center+new Vector3(0,-24,2);break;
                    case 2:from=new Vector3(11,21,-23);to=new Vector3(0,11,-5);break;
                    case 3:from=new Vector3(0,-4,69);to=new Vector3(0,-27,146);break;
                    case 4:from=new Vector3(0,7,-66);to=new Vector3(0,-10,-180);break;
                    default:from=new Vector3(46,27,-37);to=new Vector3(0,8,14);break;
                }
                liftCamera.transform.SetLocalPositionAndRotation(from,Quaternion.LookRotation(to-from,Vector3.up));
                liftCamera.fieldOfView=feedMode==2?49:65;
                liftCamera.backgroundColor=RenderSettings.fogColor;
            }
            liftCamera.enabled=true;
            return liftImage;
        }
        void DropLift()
        {
            if(liftCamera)
            {
                liftCamera.enabled=false;
                liftCamera.targetTexture=null;
                Destroy(liftCamera.gameObject);
            }
            if(liftImage){liftImage.Release();Destroy(liftImage);}
            liftCamera=null;liftImage=null;
        }
        void Video(bool power)
        {
            Texture next=null;
            if(power&&page==3)next=LiftFeed();
            else if(power&&page==5&&plane.targetCam&&plane.targetCam.isActiveAndEnabled)
            {
                if(!targetDisplay)targetDisplay=Native.Get<Camera>(plane.targetCam,"cam");
                if(targetDisplay&&targetDisplay.isActiveAndEnabled)next=targetDisplay.targetTexture;
            }
            if(page==5&&next==null)page=0;
            if(power&&page==4&&command!=null)next=command.d.texture;
            bool active=next!=null;
            if(active!=video||next!=routedFeed)
            {
                video=active;routedFeed=next;
                foreach(var feed in feeds)
                    if(feed.renderer)Project(feed.renderer,feed.index,video?next:scope.texture,video&&page!=4?1:1.55f);
            }
            if(!active||next!=liftImage)DropLift();
        }
        void OnDisable()
        {
            if(bays!=null)foreach(var bay in bays)bay?.RestoreWings();
            if(flight!=null)Video(false);
        }
        void LiftOffline(Display d)
        {
            d.Banner(lane==0?"PORT  /  LIFT CAMERA":"STBD  /  LIFT CAMERA","VID");
            var bay=bays[lane];
            d.Text(256,126,"NO VIDEO",amber,4);
            d.Text(256,192,bay==null?"NO HANGAR":bay.Damaged?"BAY OFFLINE":"CAMERA OFFLINE",paper,3);
            d.Text(256,330,"SELECT A BAY OR NAV",cyan);
        }
    }
}

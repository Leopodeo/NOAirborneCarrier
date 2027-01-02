using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;
using TMPro;
using static AirborneCarrier.Native;
using U=UnityEngine.Object;

namespace AirborneCarrier
{
    public sealed partial class Palisade
    {
        [SerializeField] internal BootHandler bootLayout;
        Startup startup;

        // Subscribe at the same point in aircraft creation as Cockpit. Waiting
        // for the first MFD refresh can miss the pilot's first throttle event.
        void PrepareStartup()
        {
            if(startup!=null||!bootLayout||Assets.NoGraphics||GameManager.IsHeadless||
                !plane.LocalSim||!plane.IsLanded()||!plane.Player||!plane.Player.IsLocalPlayer||
                !GameManager.IsLocalAircraft(plane)||!plane.NetworkHQ||plane.countermeasureManager==null)return;
            startup=new Startup(this);
            try{startup.Create(bootLayout);}
            catch(Exception e)
            {
                Plugin.Fault("AC-91 console unavailable. "+e);
                startup.Dispose();startup=null;
            }
        }

        void StartupUpdate()
        {
            if(startup==null)return;
            try
            {
                if(!plane.disabled&&LiveCrew&&GameManager.IsLocalAircraft(plane)&&startup.Tick())return;
            }
            catch(Exception e){Plugin.Fault("AC-91 console interrupted. "+e);}
            startup.Dispose();startup=null;
            Repaint();
        }

        internal void RepaintAfterBoot()
        {
            Repaint();
            nextAux=0;
        }

        internal void StartupPanels(Texture console,CanvasGroup[] groups)
        {
            if(flight==null||!internalView)return;
            foreach(var p in displays)
            {
                if(!p.renderer)continue;
                int group=p.screen==scope||p.screen==systems?0:p.screen==propulsion||p.screen==energy?2:1;
                if(console)
                    Project(p.renderer,p.index,p.screen==scope?console:p.screen==command?.d&&Powered?command.d.texture:Texture2D.blackTexture,1.35f);
                else
                    Project(p.renderer,p.index,p.screen.texture,1.5f*groups[group].alpha);
            }
        }
    }

    // Only the installed game's BootHandler performs ignition, text and
    // audio sequencing, HUD handoff and screen pulses. Render its layout into
    // our own local screen, without spawning another tactical computer.
    internal sealed class Startup:IDisposable
    {
        readonly Palisade ship;
        readonly CanvasGroup[] groups=new CanvasGroup[3];
        static Startup local;
        GameObject root;
        Camera camera;
        RenderTexture screen,sink;
        BootHandler handler;
        TacScreenAudioSource speaker;
        RawImage image;
        GameObject title;
        Turntable film;
        int created;
        bool started,finished;
        internal bool Complete=>finished;
        float firstFrame=-1,pulseStart=-1;

        internal Startup(Palisade owner){ship=owner;}
        internal static void Install(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(BootHandler),"Start"),
                prefix:new HarmonyMethod(typeof(Startup),nameof(ConfirmPilot)));
            h.Patch(AccessTools.DeclaredMethod(typeof(TacScreenAudioSource),"TryGetLocalAudioSource"),
                prefix:new HarmonyMethod(typeof(Startup),nameof(ConsoleAudio)));
        }

        // A queued Start runs one frame later on some spawn paths. Never
        // toggle ignition off if the pilot already advanced the hardware lever.
        static bool ConfirmPilot(BootHandler __instance)
        {
            if(local==null||__instance!=local.handler)return true;
            var plane=local.ship.plane;
            return plane&&GameManager.IsLocalAircraft(plane)&&!plane.disabled&&plane.IsLanded()&&
                plane.TryGetPilotPlayerState(out var pilot)&&!Get<bool>(pilot,"hasUsedThrottle");
        }
        // Every AI transport registers an audio source too. Resolve the
        // local cockpit explicitly without changing the global registration.
        static bool ConsoleAudio(ref AudioSource __0,ref bool __result)
        {
            if(local==null||local.finished||!local.ship||!local.speaker||!local.speaker.source||
                !GameManager.IsLocalAircraft(local.ship.plane))return true;
            __0=local.speaker.source;__result=true;
            return false;
        }

        internal void Create(BootHandler template)
        {
            speaker=ship.GetComponentInChildren<TacScreenAudioSource>(true);
            film=new Turntable();
            root=new GameObject("AC-91 / Power on");
            root.SetActive(false);
            root.transform.SetParent(ship.transform,false);
            screen=new RenderTexture(1120,772,24,RenderTextureFormat.ARGB32)
            {
                name="AC-91 startup console",useMipMap=false,filterMode=FilterMode.Bilinear,
                wrapMode=TextureWrapMode.Clamp
            };
            if(!screen.Create())throw new InvalidOperationException("Startup display allocation failed");
            camera=root.AddComponent<Camera>();
            camera.targetTexture=screen;
            camera.depth=-21;
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=Color.black;
            camera.orthographic=true;
            camera.orthographicSize=193;
            camera.allowHDR=camera.allowMSAA=camera.useOcclusionCulling=false;
            camera.cullingMask=1<<template.gameObject.layer;
            camera.nearClipPlane=.1f;camera.farClipPlane=2;
            var face=new GameObject("AC-91 / Console",typeof(RectTransform),typeof(Canvas));
            face.layer=template.gameObject.layer;
            face.transform.SetParent(root.transform,false);
            var canvas=face.GetComponent<Canvas>();
            canvas.renderMode=RenderMode.ScreenSpaceCamera;
            canvas.worldCamera=camera;canvas.planeDistance=1;canvas.scaleFactor=2;
            // Keep the installed transport's boot title, glyphs, line mask,
            // theme and animation settings. Pack just this panel onto the MFD.
            handler=U.Instantiate(template,face.transform,false);
            var video=Get<VideoPlayer>(handler,"bootVideoPlayer");
            image=Get<RawImage>(handler,"bootVideoImage");
            title=Get<TextMeshProUGUI>(handler,"bootTitle").gameObject;
            // BootHandler owns and releases its player target. Never let it
            // release the shared transport target or play its original clip.
            sink=new RenderTexture(8,8,0){name="AC-91 / Player target"};
            video.playOnAwake=false;
            video.enabled=false;
            video.targetTexture=sink;
            video.clip=null;
            Set(handler,"isVideoFinished",true);
            image.texture=film.Texture;
            image.gameObject.SetActive(false);
            title.SetActive(false);
            var panel=(RectTransform)handler.transform;
            var fit=panel.GetComponent<ContentSizeFitter>();
            if(fit)fit.horizontalFit=ContentSizeFitter.FitMode.Unconstrained;
            panel.anchorMin=Vector2.zero;panel.anchorMax=Vector2.one;
            panel.offsetMin=new Vector2(6,4);panel.offsetMax=new Vector2(-6,-4);
            var layout=panel.GetComponent<VerticalLayoutGroup>();
            if(layout)layout.childForceExpandWidth=true;

            var pulse=new List<GameObject>();
            for(int i=0;i<groups.Length;i++)
            {
                var channel=new GameObject("Display bus "+i,typeof(RectTransform),typeof(CanvasGroup));
                channel.transform.SetParent(root.transform,false);
                groups[i]=channel.GetComponent<CanvasGroup>();
                pulse.Add(channel);
            }
            Set(handler,"bootObjects",pulse);
            local=this;
            created=Time.frameCount;
            root.SetActive(true);
        }

        internal bool Tick()
        {
            if(!handler)return false;
            if(finished)return true; // keep the native HUD cancellation token alive
            if(!started)
            {
                if(!title.activeSelf)return Time.frameCount<=created+1;
                started=true;
            }
            if(handler.enabled&&title.activeSelf)
            {
                if(image.gameObject.activeSelf)
                {
                    if(firstFrame<0)firstFrame=Time.time;
                    if(ship.internalView)film.Draw((Time.time-firstFrame)/Mathf.Max(.01f,Mathf.Min(handler.bootVideoTime,handler.bootSequenceTime)));
                }
                camera.enabled=ship.internalView;
                ship.StartupPanels(screen,groups);
                return true;
            }
            if(pulseStart<0)
            {
                pulseStart=Time.time;
                DropScreen();
                ship.RepaintAfterBoot();
            }
            if(Time.time-pulseStart<1.05f)ship.StartupPanels(null,groups);
            else {finished=true;ship.RepaintAfterBoot();}
            return true;
        }

        void DropScreen()
        {
            if(camera){camera.enabled=false;camera.targetTexture=null;}
            if(handler&&handler.GetComponentInParent<Canvas>(true) is Canvas canvas)canvas.enabled=false;
            if(screen){screen.Release();U.Destroy(screen);screen=null;}
            if(image)image.texture=null;
            film?.Dispose();film=null;
        }
        public void Dispose()
        {
            if(local==this)local=null;
            DropScreen();
            if(root)U.Destroy(root);
            if(sink)U.Destroy(sink);
        }

        // Scale time with the native throttle sequence. Decode only the frame
        // being presented, including after a pause or external camera view.
        sealed class Turntable:IDisposable
        {
            readonly Stream source;
            readonly long[] offsets;
            readonly byte[] pixels;
            readonly Color32[] rgba;
            internal readonly Texture2D Texture;
            int current=-1;
            internal Turntable()
            {
                source=typeof(Startup).Assembly.GetManifestResourceStream("AC91.Turntable");
                try
                {
                    using(var header=new BinaryReader(source,System.Text.Encoding.ASCII,true))
                    {
                        if(header.ReadInt32()!=0x314D4350)throw new InvalidDataException("Boot film header");
                        int w=header.ReadInt32(),h=header.ReadInt32(),frames=header.ReadInt32();
                        if(w!=768||h!=384||frames!=150)throw new InvalidDataException("Boot film geometry");
                        offsets=new long[frames];
                        for(int i=0;i<frames;i++)
                        {
                            int bytes=header.ReadInt32();
                            offsets[i]=source.Position;
                            if(bytes<=0||bytes>source.Length-source.Position)throw new InvalidDataException("Boot frame");
                            source.Position+=bytes;
                        }
                        pixels=new byte[w*h];
                        // A RawImage is sampled as RGBA. Explicit white ink
                        // avoids device-specific Alpha8 swizzles on UI shaders.
                        rgba=new Color32[w*h];
                        for(int i=0;i<rgba.Length;i++)rgba[i]=new Color32(255,255,255,0);
                        Texture=new Texture2D(w,h,TextureFormat.RGBA32,false,true)
                        {
                            name="AC-91 Palisade",filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp
                        };
                        Draw(0);
                    }
                }
                catch{Dispose();throw;}
            }
            internal void Draw(float t)
            {
                int frame=Mathf.Clamp((int)(t*offsets.Length),0,offsets.Length-1);
                if(frame==current)return;
                source.Position=offsets[frame];
                using(var data=new DeflateStream(source,CompressionMode.Decompress,true))
                {
                    int n=0;
                    while(n<pixels.Length)
                    {
                        int bytes=data.Read(pixels,n,pixels.Length-n);
                        if(bytes<=0)throw new EndOfStreamException();
                        n+=bytes;
                    }
                }
                for(int i=0;i<pixels.Length;i++)rgba[i].a=pixels[i];
                Texture.SetPixels32(rgba);
                Texture.Apply(false,false);
                current=frame;
            }
            public void Dispose(){source?.Dispose();if(Texture)U.Destroy(Texture);}
        }
    }
}

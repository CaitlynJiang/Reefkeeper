using System.Collections.Generic;
using Reefkeeper.Hands;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Reefkeeper
{
    // One world-space confirmation panel with the user-authored Lucky stamp.
    [DefaultExecutionOrder(31000)]
    public sealed class ReefEAWelcome : MonoBehaviour
    {
        public static ReefEAWelcome Active { get; private set; }
        public static bool BlocksInput => Active;
        public Canvas Panel { get; private set; }
        public RectTransform Button { get; private set; }
        public bool Highlighted { get; private set; }
        readonly Dictionary<Renderer,bool> renderers=new Dictionary<Renderer,bool>();
        readonly Dictionary<Canvas,bool> canvases=new Dictionary<Canvas,bool>();
        readonly Dictionary<Corals.GroundcoverScatter,bool> groundcover=new Dictionary<Corals.GroundcoverScatter,bool>();
        OpeningDiveSequence opening;
        Material overlay;
        Graphic buttonImage;
        RectTransform title;
        InputAction trigger;
        bool sceneryRestored,accepted,armed;
        float releasedAt=-1,readyAt;
        readonly Color cream=new Color(.97f,.94f,.84f),mint=new Color(.50f,.80f,.71f),highlightMint=new Color(.73f,.97f,.84f);
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()=>Active=null;
        public void Initialize(OpeningDiveSequence sequence)
        {
            opening=sequence;Active=this;
            trigger=new InputAction("EA welcome confirmation",InputActionType.Button,"<XRController>/triggerPressed");trigger.Enable();
            CaptureScenery();
        }
        public void Show()
        {
            CaptureScenery();
            var go=new GameObject("EA welcome panel",typeof(RectTransform),typeof(Canvas));go.transform.SetParent(transform,false);
            Panel=go.GetComponent<Canvas>();Panel.renderMode=RenderMode.WorldSpace;Panel.sortingOrder=850;Panel.overrideSorting=true;Panel.worldCamera=opening.ActiveView;
            var rect=(RectTransform)go.transform;rect.sizeDelta=new Vector2(800,400);rect.localScale=Vector3.one*.00125f;
            var view=opening.ActiveView.transform;
            var rotation=Quaternion.Euler(0,view.eulerAngles.y,0);
            rect.SetPositionAndRotation(view.position+rotation*new Vector3(0,0,1.25f),rotation);
            overlay=new Material(Resources.Load<Shader>("DiveCards/JournalOverlay")){name="EA welcome overlay",renderQueue=4100};
            var hud=FindFirstObjectByType<ReefCleaningHUD>();var font=hud && hud.boldFont?hud.boldFont:Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Label("Best played with bare hands.",new Vector2(0,35),new Vector2(780,64),32,font,cream);
            Label("Progress is saved automatically.",new Vector2(0,-28),new Vector2(780,64),32,font,cream);
            CreateTitle(opening.earlyAccessTitleFont ? opening.earlyAccessTitleFont : font);
            var button=new GameObject("Begin",typeof(RectTransform),typeof(ReefWelcomeShape));button.transform.SetParent(rect,false);
            Button=button.GetComponent<RectTransform>();Button.sizeDelta=new Vector2(340,78);Button.anchoredPosition=new Vector2(0,-125);
            buttonImage=button.GetComponent<ReefWelcomeShape>();buttonImage.material=overlay;buttonImage.color=mint;buttonImage.raycastTarget=false;
            var shell=new GameObject("Scallop asset icon",typeof(RectTransform),typeof(RawImage)).GetComponent<RawImage>();
            shell.transform.SetParent(Button,false);shell.rectTransform.sizeDelta=new Vector2(98,98);shell.rectTransform.anchoredPosition=new Vector2(-166,4);shell.rectTransform.localRotation=Quaternion.Euler(0,0,15);
            shell.texture=Resources.Load<Texture2D>("EAWelcome/MintScallop");shell.material=overlay;shell.raycastTarget=false;
            Label("Pinch to begin",new Vector2(22,-125),new Vector2(260,78),29,font,new Color(.06f,.17f,.20f));
            var stamp=new GameObject("Lucky white stamp",typeof(RectTransform),typeof(RawImage)).GetComponent<RawImage>();
            stamp.transform.SetParent(rect,false);stamp.texture=Resources.Load<Texture2D>("EAWelcome/LuckyStampWhite");
            stamp.material=overlay;stamp.raycastTarget=false;stamp.color=new Color(1,1,1,.9f);
            stamp.rectTransform.sizeDelta=new Vector2(260,347);stamp.rectTransform.anchoredPosition=new Vector2(410,-145);stamp.rectTransform.localRotation=Quaternion.Euler(0,0,-12);
            readyAt=Time.unscaledTime+.6f;
        }
        Text Label(string text,Vector2 at,Vector2 size,int pixels,Font font,Color color)
        {
            var go=new GameObject(text,typeof(RectTransform),typeof(Text));go.transform.SetParent(Panel.transform,false);
            var label=go.GetComponent<Text>();label.text=text;label.font=font;label.fontSize=pixels;label.alignment=TextAnchor.MiddleCenter;
            label.color=color;label.material=overlay;label.raycastTarget=false;
            label.rectTransform.sizeDelta=size;label.rectTransform.anchoredPosition=at;
            return label;
        }
        void CreateTitle(Font font)
        {
            title=new GameObject("Floating title",typeof(RectTransform)).GetComponent<RectTransform>();
            title.SetParent(Panel.transform,false);title.sizeDelta=new Vector2(1000,180);title.anchoredPosition=new Vector2(0,170);
            // Small translucent silhouettes give a soft edge without full-screen bloom in VR.
            for(int i=0;i<17;i++)
            {
                bool face=i==16;float angle=(i%8)*Mathf.PI/4;
                float radius=i<8?8f:3f;
                var text=Label("Lucky Dive Co.",Vector2.zero,new Vector2(1000,220),108,font,
                    face?new Color(1f,.96f,.79f):new Color(.80f,.95f,1f,i<8?.065f:.15f));
                text.name=face?"Pacifico title":"Title glow";text.transform.SetParent(title,false);
                text.rectTransform.anchoredPosition=face?Vector2.zero:new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*radius;
                text.horizontalOverflow=HorizontalWrapMode.Overflow;text.verticalOverflow=VerticalWrapMode.Overflow;
            }
        }
        void CaptureScenery()
        {
            // GPU-instanced groundcover has no Renderer to hide.
            foreach(var patch in FindObjectsByType<Corals.GroundcoverScatter>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            {if(!groundcover.ContainsKey(patch))groundcover.Add(patch,patch.enabled);patch.enabled=false;}
            foreach(var r in FindObjectsByType<Renderer>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            {
                if(r.transform.IsChildOf(opening.workshop.xrGroup.transform) || r.transform.IsChildOf(opening.workshop.desktopPlayer.transform) || r.name=="Stereo-safe dive fade")continue;
                if(!renderers.ContainsKey(r))renderers.Add(r,r.forceRenderingOff);r.forceRenderingOff=true;
            }
            foreach(var c in FindObjectsByType<Canvas>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            {
                if(c==Panel || c.name=="Desktop fade over HUD")continue;
                if(!canvases.ContainsKey(c))canvases.Add(c,c.enabled);c.enabled=false;
            }
        }
        public bool Hit(Ray ray)
        {
            if(!Button || !new Plane(Button.forward,Button.position).Raycast(ray,out float d) || d<=0)return false;
            Vector2 p=Button.InverseTransformPoint(ray.GetPoint(d));var r=Button.rect;
            float radius=r.height*.5f;p-=r.center;p.x=Mathf.Max(0,Mathf.Abs(p.x)-(r.width*.5f-radius));
            return p.sqrMagnitude<=radius*radius;
        }
        public void SetHighlight(bool highlighted){Highlighted=highlighted;if(buttonImage)buttonImage.color=highlighted?highlightMint:mint;}
        public bool Confirm()
        {
            if(accepted || !opening || opening.State!=OpeningDiveSequence.Phase.Seated)return false;
            if(!opening.TryBeginDive(true))return false;
            accepted=true;Panel.gameObject.SetActive(false);return true;
        }
        void Update()
        {
            if(!Panel || accepted || opening.State!=OpeningDiveSequence.Phase.Seated)return;
            if(!Application.isFocused){armed=false;releasedAt=-1;return;}
            var view=opening.ActiveView;bool held,pressed,hit;
            if(opening.IsXR)
            {
                var left=ReefHands.Get(0);var right=ReefHands.Get(1);
                held=trigger.IsPressed() || left.Pinch || right.Pinch;
                pressed=trigger.WasPressedThisFrame() || left.PinchDown || right.PinchDown;
                // Eye gaze when valid; head aiming remains usable on headsets without eye tracking.
                var ray=ReefEyeGaze.TryGetRay(ReefInput.HandTrackingSpace,out var gaze)?gaze:new Ray(view.transform.position,view.transform.forward);
                hit=Hit(ray);
            }
            else
            {
                var mouse=Mouse.current;held=mouse!=null && mouse.leftButton.isPressed;pressed=mouse!=null && mouse.leftButton.wasPressedThisFrame;
                hit=mouse!=null && Hit(view.ScreenPointToRay(mouse.position.ReadValue()));
#if UNITY_EDITOR
                var window=UnityEditor.EditorWindow.focusedWindow;
                if(!window || window.GetType().FullName!="UnityEditor.GameView"){armed=false;releasedAt=-1;return;}
#endif
            }
            SetHighlight(hit);
            if(AcceptPress(pressed,held,hit,Time.unscaledTime))Confirm();
        }
        bool AcceptPress(bool pressed,bool held,bool hit,float now)
        {
            if(!armed)
            {
                if(held)releasedAt=-1;
                else if(releasedAt<0)releasedAt=now;
                if(!held && releasedAt>=0 && now>=readyAt && now-releasedAt>=.2f)armed=true;
                return false;
            }
            if(pressed){armed=false;releasedAt=-1;return hit;}
            return false;
        }
        void LateUpdate()
        {
            if(title)title.anchoredPosition=new Vector2(0,170+Mathf.Sin(Time.unscaledTime*.7f)*3f);
            if(sceneryRestored)return;
            foreach(var pair in renderers)if(pair.Key)pair.Key.forceRenderingOff=true;
            foreach(var pair in canvases)if(pair.Key)pair.Key.enabled=false;
        }
        public void RestoreScenery()
        {
            if(sceneryRestored)return;sceneryRestored=true;
            foreach(var pair in renderers)if(pair.Key)pair.Key.forceRenderingOff=pair.Value;
            foreach(var pair in canvases)if(pair.Key)pair.Key.enabled=pair.Value;
            foreach(var pair in groundcover)if(pair.Key)pair.Key.enabled=pair.Value;
            renderers.Clear();canvases.Clear();groundcover.Clear();
        }
        public void Finish(){RestoreScenery();if(Active==this)Active=null;Destroy(this);}
        void OnDisable(){RestoreScenery();if(Active==this)Active=null;}
        void OnDestroy(){RestoreScenery();if(Active==this)Active=null;trigger?.Dispose();if(Panel)Destroy(Panel.gameObject);if(overlay)Destroy(overlay);}
    }
}

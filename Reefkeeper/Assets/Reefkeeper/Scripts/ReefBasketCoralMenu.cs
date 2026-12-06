using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Reefkeeper.Corals;
using Reefkeeper.Hands;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;

namespace Reefkeeper
{
    [DefaultExecutionOrder(-32400)]
    public sealed class ReefBasketCoralMenu : MonoBehaviour
    {
        public ReefScooterBasketLid lid;
        public ReefScooterCargo cargo;
        ReefCoralFragment pending;
        public float distance = .85f, height = -.08f, metresPerUnit = .00125f;
        public static ReefBasketCoralMenu Active { get; private set; }
        static int closedFrame = -10;
        public static bool BlocksInput => Active || Time.frameCount <= closedFrame+1;
        public bool IsOpen => Active == this;
        public Canvas Canvas => canvas;
        public int SpeciesCount => stock.Length;
        public ReefCoralFragment LastTaken { get; private set; }
        readonly List<(RectTransform rect,Action action,Color color)> buttons = new List<(RectTransform,Action,Color)>();
        CoralGrowth[] stock = Array.Empty<CoralGrowth>();
        CoralShop shop;
        ReefCoralPickup pickup;
        Canvas canvas;
        RectTransform page;
        Material overlay;
        Font font;
        InputAction trigger,back;
        Camera view;
        int pageIndex, hovered = -1;
        bool released, taking, oldVisible, cursorSaved;
        float readyAt;
        CursorLockMode oldCursor;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics(){Active=null;closedFrame=-10;}
        void Awake()
        {
            trigger=new InputAction("Basket selection",InputActionType.Button,"<XRController>/triggerPressed");
            back=new InputAction("Close basket",InputActionType.Button,"<XRController>{RightHand}/secondaryButton");
        }
        void OnEnable(){trigger.Enable();back.Enable();}
        public bool Open()
        {
            if(!isActiveAndEnabled || taking || ReefToolMenu.BlocksWorldInput || !Camera.main) return false;
            shop=FindFirstObjectByType<CoralShop>();pickup=shop?shop.corals:null;
            if(!pickup || pickup.Held)return false; // Never silently replace/destroy a carried coral.
            var habitat=ShipwreckHabitat.Instance;
            stock=(habitat?habitat.species:shop.stock).Where(c=>c).ToArray();
            if(stock.Length==0)return false;
            if(Active && Active!=this)Active.Close();
            Active=this;pageIndex=0;hovered=-1;released=false;readyAt=Time.unscaledTime+.25f;
            if(lid && lid.scooter)lid.scooter.StopImmediately();
            if(ReefSurfaceHold.Instance)ReefSurfaceHold.Instance.ReleaseAll();
            view=Camera.main;
            if(!canvas)BuildCanvas();
            Rebuild();canvas.gameObject.SetActive(true);PositionPanel();
            if(!XRSettings.isDeviceActive)
            {
                oldCursor=Cursor.lockState;oldVisible=Cursor.visible;cursorSaved=true;
                Cursor.lockState=CursorLockMode.None;Cursor.visible=true;
            }
            return true;
        }
        public void Close()
        {
            if(Active==this){Active=null;closedFrame=Time.frameCount;}
            if(canvas)canvas.gameObject.SetActive(false);
            if(lid)lid.Close();
            if(cursorSaved){Cursor.lockState=oldCursor;Cursor.visible=oldVisible;cursorSaved=false;}
        }
        void BuildCanvas()
        {
            var go=new GameObject("Basket coral grid",typeof(RectTransform),typeof(Canvas));
            canvas=go.GetComponent<Canvas>();canvas.renderMode=RenderMode.WorldSpace;
            canvas.sortingOrder=94;canvas.overrideSorting=true;
            ((RectTransform)go.transform).sizeDelta=new Vector2(610,294);
            overlay=new Material(Resources.Load<Shader>("DiveCards/JournalOverlay")){name="Basket UI overlay",renderQueue=3990};
            var hud=FindFirstObjectByType<ReefCleaningHUD>();
            font=hud && hud.boldFont?hud.boldFont:Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }
        void Rebuild()
        {
            buttons.Clear();hovered=-1;
            if(page){page.gameObject.SetActive(false);Destroy(page.gameObject);}
            page=ReefCoralGrid.Button(canvas.transform,overlay,Vector2.zero,new Vector2(610,294),ReefCoralGrid.Paper);
            ReefCoralGrid.Populate(page,overlay,font,stock.Length,pageIndex,
                id=>Resources.Load<Texture2D>("DiveCards/CoralStickers/"+stock[id].name+"_S3"),
                id=>CoralRules.DisplayName(stock[id].name),id=>true,id=>Take(id),Register);
            AddButton("Previous",new Vector2(-235,-121),new Vector2(90,29),()=>{pageIndex=Mathf.Max(0,pageIndex-1);Rebuild();});
            AddButton("Next",new Vector2(-130,-121),new Vector2(90,29),()=>{pageIndex=(pageIndex+1)%Mathf.CeilToInt(stock.Length/6f);Rebuild();});
            AddButton("×",new Vector2(275,121),new Vector2(38,34),Close);
        }
        void Register(RectTransform rect,Action action)=>buttons.Add((rect,action,rect.GetComponent<Image>().color));
        void AddButton(string text,Vector2 at,Vector2 size,Action action)
        {
            var rect=ReefCoralGrid.Button(page,overlay,at,size,ReefCoralGrid.Yellow);Register(rect,action);
            ReefCoralGrid.Label(page,overlay,font,text,at,size,18);
        }
        void PositionPanel(bool immediate=true)
        {
            if(!view || !canvas)return;
            var angles=view.transform.eulerAngles;
            var rotation=Quaternion.Euler(Mathf.Clamp(Mathf.DeltaAngle(0,angles.x),-25,30),angles.y,0);
            var target=view.transform.position+rotation*new Vector3(0,height,distance);
            float blend=immediate?1:1-Mathf.Exp(-6*Time.unscaledDeltaTime);
            canvas.transform.SetPositionAndRotation(Vector3.Lerp(canvas.transform.position,target,blend),Quaternion.Slerp(canvas.transform.rotation,rotation,blend));
            canvas.transform.localScale=Vector3.one*metresPerUnit;canvas.worldCamera=view;
        }
        public int Hit(Ray ray)
        {
            for(int i=0;i<buttons.Count;i++)
            {
                var r=buttons[i].rect;
                if(r && new Plane(r.forward,r.position).Raycast(ray,out float d) && d>0 && r.rect.Contains(r.InverseTransformPoint(ray.GetPoint(d))))return i;
            }
            return -1;
        }
        public bool Take(int id)
        {
            if(!IsOpen || taking || !pickup || pickup.Held || !cargo || !cargo.CanDisplay || id<0 || id>=stock.Length)return false;
            var habitat = ShipwreckHabitat.Instance;
            int species = habitat && habitat.Data != null ? habitat.Id(stock[id].name) : -1;
            if (species >= 0 && habitat.Count(species) > 0)
            {
                if (!ReefCoralCapsule.CanIssue(habitat)) return false;
                taking = true;
                LastTaken = null;
                Close();
                StartCoroutine(DisplayAfterClose(null, habitat, species));
                return true;
            }
            taking=true;
            // Seedlings in the prototype basket are separate from the harvested inventory.
            var coral=Instantiate(stock[id],view.transform.TransformPoint(new Vector3(.2f,-.15f,.5f)),Quaternion.identity);
            coral.name=stock[id].name;coral.SetStage(0,false);
            var fragment=CoralSeating.MakePickable(coral,pickup,shop.outline,pickup.GetComponent<XRInteractionManager>());
            fragment.pinchToHold=true;fragment.leaveWhereReleased=true;CoralCart.IgnoreBodies(fragment);
            fragment.gameObject.SetActive(false);
            pending=fragment;LastTaken=fragment;Close();StartCoroutine(DisplayAfterClose(fragment));return true;
        }
        IEnumerator DisplayAfterClose(ReefCoralFragment fragment, ShipwreckHabitat habitat = null, int species = -1)
        {
            // Keep the new object hidden until the physical lid finishes closing.
            var selectedSave = habitat ? habitat.Data : null;
            yield return null;yield return null;
            while(lid && lid.isActiveAndEnabled && !lid.IsClosed)yield return null;
            if (habitat && habitat.Data == selectedSave && lid && lid.IsClosed && cargo) cargo.DisplayMature(habitat, species);
            else if(fragment && lid && lid.IsClosed && cargo && cargo.CanDisplay)
            {
                fragment.gameObject.SetActive(true);
                if(!cargo.Display(fragment))Destroy(fragment.gameObject);
            }
            else if(fragment)Destroy(fragment.gameObject);
            pending=null;
            taking=false;
        }
        void Update()
        {
            if(!IsOpen)return;
            if(ReefSaveSlotMenu.BlocksInput || !Camera.main){Close();return;}
            if(Keyboard.current?.escapeKey.wasPressedThisFrame==true || back.WasPressedThisFrame()){Close();return;}
            bool held,pressed;int hit=-1;
            if(XRSettings.isDeviceActive)
            {
                var left=ReefHands.Get(0);var right=ReefHands.Get(1);
                held=trigger.IsPressed()||left.Pinch||right.Pinch;
                pressed=trigger.WasPressedThisFrame()||left.PinchDown||right.PinchDown;
                if(ReefEyeGaze.TryGetRay(ReefInput.HandTrackingSpace,out var gaze))hit=Hit(gaze);
                if(hit<0)
                {
                    bool pointerPressed=false;
                    for(int hand=0;hand<2;hand++)
                    {
                        var origin=ReefInput.RayOrigin(hand);if(!origin)continue;
                        int candidate=Hit(new Ray(origin.position,origin.forward));
                        if(candidate>=0 && (hit<0 || ReefInput.UseDown(hand)))
                        {hit=candidate;pointerPressed=ReefInput.UseDown(hand);if(pointerPressed)break;}
                    }
                    if(hit>=0)pressed=pointerPressed;
                    else hit=Hit(new Ray(view.transform.position,view.transform.forward));
                }
            }
            else
            {
                var mouse=Mouse.current;held=mouse!=null&&mouse.leftButton.isPressed;
                pressed=mouse!=null&&mouse.leftButton.wasPressedThisFrame;
                if(mouse!=null)hit=Hit(view.ScreenPointToRay(mouse.position.ReadValue()));
            }
            if(!held && Time.unscaledTime>=readyAt)released=true;
            if(pressed)
            {
                if(released && hit>=0 && (!XRSettings.isDeviceActive || hit==hovered))buttons[hit].action();
                released=false;
            }
            hovered=hit;
            for(int i=0;i<buttons.Count;i++)if(buttons[i].rect)buttons[i].rect.GetComponent<Image>().color=i==hit?Color.Lerp(buttons[i].color,Color.white,.55f):buttons[i].color;
        }
        void OnApplicationFocus(bool focused){if(!focused && IsOpen)Close();}
        void LateUpdate(){if(IsOpen){view=Camera.main;PositionPanel(false);}}
        void OnDisable(){Close();StopAllCoroutines();if(pending)Destroy(pending.gameObject);pending=null;taking=false;trigger.Disable();back.Disable();}
        void OnDestroy(){Close();trigger.Dispose();back.Dispose();if(canvas)Destroy(canvas.gameObject);if(overlay)Destroy(overlay);}
    }
}

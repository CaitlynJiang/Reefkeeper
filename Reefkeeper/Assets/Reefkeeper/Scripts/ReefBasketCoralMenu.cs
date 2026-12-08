using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Reefkeeper.Hands;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR;

namespace Reefkeeper
{
    [DefaultExecutionOrder(-32400)]
    public sealed class ReefBasketCoralMenu : MonoBehaviour
    {
        public ReefScooterBasketLid lid;
        public ReefScooterCargo cargo;
        public float distance = .85f, height = -.08f, metresPerUnit = .00125f;
        public static ReefBasketCoralMenu Active { get; private set; }
        static int closedFrame = -10;
        public static bool BlocksInput => Active || Time.frameCount <= closedFrame+1;
        public bool IsOpen => Active == this;
        public Canvas Canvas => canvas;
        /// <summary>Species with at least one seedling or grown coral in the basket.</summary>
        public int StockedCount => stocked.Count;
        const int PerPage = 6;
        static readonly Vector2 PanelSize = new Vector2(610, 340);
        readonly List<(RectTransform rect,Action action,Color color)> buttons = new List<(RectTransform,Action,Color)>();
        readonly List<int> stocked = new List<int>();
        ShipwreckHabitat habitat;
        ReefCoralPickup pickup;
        Canvas canvas;
        RectTransform page;
        Material overlay;
        Font font;
        InputAction trigger,back;
        Camera view;
        int pageIndex, inventoryRevision, hovered = -1;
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
            habitat = ShipwreckHabitat.Instance;
            if (!habitat || habitat.Data == null || habitat.species == null) return false;
            pickup = FindFirstObjectByType<ReefCoralPickup>();
            if (!pickup || pickup.Held) return false;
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
            ((RectTransform)go.transform).sizeDelta=PanelSize;
            overlay=new Material(Resources.Load<Shader>("DiveCards/JournalOverlay")){name="Basket UI overlay",renderQueue=3990};
            var hud=FindFirstObjectByType<ReefCleaningHUD>();
            font=hud && hud.boldFont?hud.boldFont:Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }
        void RefreshStock()
        {
            stocked.Clear();
            for (int id = 0; id < habitat.species.Length; id++)
                if (habitat.species[id] && (habitat.Count(id) > 0 || habitat.Seedlings(id) > 0)) stocked.Add(id);
        }
        int PageCount => Mathf.Max(1, Mathf.CeilToInt(stocked.Count / (float)PerPage));
        void Rebuild()
        {
            buttons.Clear();hovered=-1;
            if(page){page.gameObject.SetActive(false);Destroy(page.gameObject);}
            inventoryRevision = habitat.Revision;
            RefreshStock();
            pageIndex=Mathf.Clamp(pageIndex,0,PageCount-1);
            page=(RectTransform)ReefCoralGrid.Rounded(canvas.transform,overlay,Vector2.zero,PanelSize,ReefCoralGrid.Basket.Panel,26).transform;
            page.name="Basket panel";

            Words("Scooter basket",new Vector2(-170,140),new Vector2(230,34),22,ReefCoralGrid.Basket.Ink,TextAnchor.MiddleLeft);
            Words("Let go of a coral over the basket to store it",new Vector2(70,140),new Vector2(330,26),12,ReefCoralGrid.Basket.Faded,TextAnchor.MiddleRight);
            AddButton("\u00d7",new Vector2(270,140),new Vector2(38,34),ReefCoralGrid.Basket.Shut,22,Close);

            if(stocked.Count==0)
            {
                ReefCoralGrid.Rounded(page,overlay,new Vector2(0,-8),new Vector2(440,180),ReefCoralGrid.Basket.Card,18);
                Words("The basket is empty.",new Vector2(0,22),new Vector2(420,34),20,ReefCoralGrid.Basket.Ink,TextAnchor.MiddleCenter);
                Words("Let go of a seedling or a grown coral over the basket to keep it here.",
                    new Vector2(0,-22),new Vector2(400,40),13,ReefCoralGrid.Basket.Faded,TextAnchor.MiddleCenter);
                return;
            }

            for(int j=0;j<PerPage && pageIndex*PerPage+j<stocked.Count;j++)
                AddCell(stocked[pageIndex*PerPage+j],new Vector2(-195+(j%3)*195,52-(j/3)*120));

            if(PageCount>1)
            {
                AddButton("<",new Vector2(-62,-148),new Vector2(44,28),ReefCoralGrid.Basket.Nav,18,()=>{pageIndex=(pageIndex+PageCount-1)%PageCount;Rebuild();});
                Words((pageIndex+1)+" / "+PageCount,new Vector2(0,-148),new Vector2(70,28),14,ReefCoralGrid.Basket.Faded,TextAnchor.MiddleCenter);
                AddButton(">",new Vector2(62,-148),new Vector2(44,28),ReefCoralGrid.Basket.Nav,18,()=>{pageIndex=(pageIndex+1)%PageCount;Rebuild();});
            }
        }
        void AddCell(int species,Vector2 at)
        {
            ReefCoralGrid.Rounded(page,overlay,at,new Vector2(182,112),ReefCoralGrid.Basket.Card,16);
            var texture=habitat.Icon(species);
            if(texture)
            {
                var icon=ReefCoralGrid.Rect(page,"Coral sticker",at+new Vector2(-60,20),new Vector2(52,52)).gameObject.AddComponent<RawImage>();
                icon.material=overlay;icon.texture=texture;icon.raycastTarget=false;
            }
            Words(habitat.Name(species),at+new Vector2(26,20),new Vector2(116,46),13,ReefCoralGrid.Basket.Ink,TextAnchor.MiddleLeft);
            int seeds=habitat.Seedlings(species),grown=habitat.Count(species);
            AddButton("Seedling \u00d7"+seeds,at+new Vector2(-44,-30),new Vector2(84,30),
                seeds>0?ReefCoralGrid.Basket.Seed:ReefCoralGrid.Basket.Spent,12,()=>TakeSeed(species));
            AddButton("Grown \u00d7"+grown,at+new Vector2(44,-30),new Vector2(84,30),
                grown>0?ReefCoralGrid.Basket.Grown:ReefCoralGrid.Basket.Spent,12,()=>TakeGrown(species));
        }
        void Words(string text,Vector2 at,Vector2 size,int pixels,Color color,TextAnchor alignment)
        {
            var label=ReefCoralGrid.Rect(page,text,at,size).gameObject.AddComponent<Text>();
            label.material=overlay;label.font=font;label.text=text;label.fontSize=pixels;
            label.color=color;label.alignment=alignment;label.raycastTarget=false;
            label.horizontalOverflow=HorizontalWrapMode.Wrap;label.verticalOverflow=VerticalWrapMode.Truncate;
        }
        void Register(RectTransform rect,Action action)=>buttons.Add((rect,action,rect.GetComponent<Image>().color));
        void AddButton(string text,Vector2 at,Vector2 size,Color tint,int pixels,Action action)
        {
            var rect=(RectTransform)ReefCoralGrid.Rounded(page,overlay,at,size,tint,Mathf.Min(size.y*.5f,14)).transform;
            rect.name=text;Register(rect,action);
            Words(text,at,size,pixels,ReefCoralGrid.Basket.Ink,TextAnchor.MiddleCenter);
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
        bool CanTake(int species) => IsOpen && !taking && habitat && habitat.Data != null && cargo && cargo.CanSpawn &&
            stocked.Contains(species);
        /// <summary>Closes the basket, then a grown coral's capsule appears on top of the lid. By species id.</summary>
        public bool TakeGrown(int species)
        {
            if (!CanTake(species) || habitat.Count(species) < 1 || !ReefCoralCapsule.CanIssue(habitat)) return false;
            taking = true;
            Close();
            StartCoroutine(SpawnAfterClose(species, true, habitat.Data));
            return true;
        }
        /// <summary>Closes the basket, then a stored seedling appears on top of the lid. By species id.</summary>
        public bool TakeSeed(int species)
        {
            if (!CanTake(species) || habitat.Seedlings(species) < 1 || !pickup) return false;
            taking = true;
            Close();
            StartCoroutine(SpawnAfterClose(species, false, habitat.Data));
            return true;
        }
        IEnumerator SpawnAfterClose(int species, bool grown, ShipwreckHabitat.State selectedSave)
        {
            yield return null;
            while (lid && lid.isActiveAndEnabled && !lid.IsClosed) yield return null;
            // A save slot switched while the lid was closing must not receive this coral.
            if (habitat && habitat.Data == selectedSave && cargo)
            {
                if (grown) cargo.SpawnMature(habitat, species);
                else cargo.SpawnSeedling(habitat, species, pickup);
            }
            taking = false;
        }
        void Update()
        {
            if(!IsOpen)return;
            if(ReefSaveSlotMenu.BlocksInput || !Camera.main || !habitat || habitat.Data == null){Close();return;}
            if (inventoryRevision != habitat.Revision) Rebuild();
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
                        var origin=ReefInput.PointerRay(hand);if(!origin)continue;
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
            for(int i=0;i<buttons.Count;i++)if(buttons[i].rect)buttons[i].rect.GetComponent<Image>().color=i==hit?Color.Lerp(buttons[i].color,Color.white,.35f):buttons[i].color;
        }
        void OnApplicationFocus(bool focused){if(!focused && IsOpen)Close();}
        void LateUpdate(){if(IsOpen){view=Camera.main;PositionPanel(false);}}
        void OnDisable(){Close();StopAllCoroutines();taking=false;trigger.Disable();back.Disable();}
        void OnDestroy(){Close();trigger.Dispose();back.Dispose();if(canvas)Destroy(canvas.gameObject);if(overlay)Destroy(overlay);}
    }
}

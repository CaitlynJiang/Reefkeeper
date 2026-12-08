using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Reefkeeper
{
    /// <summary>
    /// A sticky note you can pick up to read (a pinch, like Lucky's flyer) and that flies back to where it
    /// was stuck when you let go. Desktop: G on the note under the crosshair holds it in front of the view;
    /// G (or Esc) puts it back. Where it sits is wherever it was placed in the scene.
    /// 可拿起阅读、松手吸回原位的便利贴。
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class ReefStickyNote : XRGrabInteractable
    {
        [Tooltip("Desktop: G reaches a note this far away (m).")] public float desktopReach = 2.5f;

        Transform homeParent;
        Vector3 homePosition;
        Quaternion homeRotation;
        bool reading, returning;

        protected override void Awake()
        {
            movementType = MovementType.Instantaneous;
            throwOnDetach = false;
            useDynamicAttach = true;
            retainTransformParent = true;
            selectMode = InteractableSelectMode.Single;
            var body = GetComponent<Rigidbody>();
            body.isKinematic = true; body.useGravity = false;
            base.Awake();
            homeParent = transform.parent;
            homePosition = transform.localPosition;
            homeRotation = transform.localRotation;
        }

        void Start()
        {
            // The swimmer's body does not bump into it.
            foreach (var swimmer in FindObjectsByType<CharacterController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                foreach (var c in colliders) if (c && swimmer) Physics.IgnoreCollision(swimmer, c, true);
        }

        public override bool IsSelectableBy(IXRSelectInteractor interactor) =>
            !reading && !ReefToolMenu.BlocksWorldInput &&
            (!Hands.ReefInput.TryGetBareHand(interactor, out int hand) || Hands.ReefHands.Get(hand).Pinch) &&
            base.IsSelectableBy(interactor);

        protected override void OnSelectEntered(SelectEnterEventArgs args)
        {
            base.OnSelectEntered(args);
            foreach (var c in colliders) if (c) c.isTrigger = true;
        }

        protected override void OnSelectExited(SelectExitEventArgs args)
        {
            base.OnSelectExited(args);
            foreach (var c in colliders) if (c) c.isTrigger = false;
            if (isActiveAndEnabled) StartCoroutine(ReturnHome());
        }

        void Update()
        {
            if (UnityEngine.XR.XRSettings.isDeviceActive || isSelected || returning) return;
            var keys = Keyboard.current;
            var view = Camera.main;
            if (keys == null || !view) return;
            if (reading)
            {
                if (keys.gKey.wasPressedThisFrame || keys.escapeKey.wasPressedThisFrame) { reading = false; StartCoroutine(ReturnHome()); }
                return;
            }
            if (!keys.gKey.wasPressedThisFrame) return;
            var ray = new Ray(view.transform.position, view.transform.forward);
            foreach (var c in colliders)
                if (c && c.Raycast(ray, out _, desktopReach)) { StartCoroutine(Read(view.transform)); return; }
        }

        // Desktop: hold it up in front of the view, text facing the eyes.
        IEnumerator Read(Transform view)
        {
            reading = true;
            transform.SetParent(view, true);
            Vector3 from = transform.localPosition; Quaternion turn = transform.localRotation;
            // Turn the note itself (which leans on its stand) square to the eyes, centred in view.
            var look = GetComponent<ReefStickyNoteVisual>();
            var face = look ? Quaternion.Inverse(look.PlateRotation) : Quaternion.LookRotation(Vector3.up, Vector3.back);
            var to = new Vector3(0, -.02f, .32f) - face * (look ? look.LocalCentre : Vector3.zero);
            for (float k = 0; k < 1f && reading; k += Time.deltaTime / .3f)
            {
                float e = Mathf.SmoothStep(0, 1, k);
                transform.SetLocalPositionAndRotation(Vector3.Lerp(from, to, e), Quaternion.Slerp(turn, face, e));
                yield return null;
            }
            if (reading) transform.SetLocalPositionAndRotation(to, face);
        }

        IEnumerator ReturnHome()
        {
            returning = true;
            yield return null;   // not from inside the select event
            transform.SetParent(homeParent, true);
            Vector3 from = transform.localPosition; Quaternion turn = transform.localRotation;
            for (float k = 0; k < 1f && !isSelected && !reading; k += Time.deltaTime / .35f)
            {
                float e = Mathf.SmoothStep(0, 1, k);
                var lift = (homeParent ? homeParent.InverseTransformVector(Vector3.up) : Vector3.up) * Mathf.Sin(e * Mathf.PI) * .05f;
                transform.SetLocalPositionAndRotation(Vector3.Lerp(from, homePosition, e) + lift, Quaternion.Slerp(turn, homeRotation, e));
                yield return null;
            }
            if (!isSelected && !reading) transform.SetLocalPositionAndRotation(homePosition, homeRotation);
            returning = false;
        }
    }
}

using UnityEngine;

namespace Reefkeeper.Corals
{
    /// <summary>
    /// The observation sub's side door: hinged at its bottom edge, it folds down onto the sand as a stair when the
    /// player comes close and folds back up when they leave (local X of the hinge is the axis, see sub_deck/glb/README).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SubDeckDoor : MonoBehaviour
    {
        public Transform hinge;
        [Tooltip("Degrees the door turns to lie open (glb extras angle_open).")] public float openAngle = 145f;
        [Tooltip("Direction of the turn (glb extras open_sign).")] public float openSign = 1f;
        [Tooltip("Opens when the player's head is this close to the door (m).")] public float openDistance = 4.5f;
        [Tooltip("Closes again when the player is this far (m).")] public float closeDistance = 7f;
        [Tooltip("Seconds to open or close.")] public float seconds = 1.4f;
        [Tooltip("Stay shut (e.g. while being built).")] public bool locked;

        Quaternion rest;
        float open, target;

        public bool IsOpen => open > .98f;

        void Awake()
        {
            if (!hinge) foreach (var t in GetComponentsInChildren<Transform>(true)) if (t.name.EndsWith("_DoorHinge")) hinge = t;
            if (hinge) rest = hinge.localRotation;
        }

        /// <summary>Opens (or shuts) the door now, whatever the player's distance; used by the building show.</summary>
        public void Show(bool value) { target = value ? 1 : 0; }

        void Update()
        {
            if (!hinge) return;
            var view = Camera.main;
            if (!locked && view)
            {
                float d = Vector3.Distance(view.transform.position, hinge.position);
                if (d < openDistance) target = 1; else if (d > closeDistance) target = 0;
            }
            if (locked) target = 0;
            open = Mathf.MoveTowards(open, target, Time.deltaTime / Mathf.Max(.1f, seconds));
            // ease in-out, with a small settle when it lands on the sand
            float e = Mathf.SmoothStep(0, 1, open);
            if (target > .5f && open > .85f) e += Mathf.Sin((open - .85f) / .15f * Mathf.PI) * .03f;
            hinge.localRotation = rest * Quaternion.AngleAxis(openAngle * openSign * e, Vector3.right);
        }
    }
}

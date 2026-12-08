using UnityEngine;
using UnityEngine.SceneManagement;

namespace Reefkeeper
{
    /// <summary>
    /// The opening worktable's two sticky notes (<see cref="ReefStickyNote"/>): green for algae on the algae
    /// practice spot's side, yellow for fire coral on the fire coral side. Place them in the scene with
    /// Reefkeeper > Worktable > Add sticky notes, then move or edit them freely. A scene without any gets
    /// them at runtime, near the table edge the player first walks up to.
    /// 开局工作台的两张便利贴：场景里摆好的优先；没有就运行时自动摆。
    /// </summary>
    public sealed class ReefDeskInfoCards : MonoBehaviour
    {
        public const string AlgaeTitle = "ALGAE";
        public const string AlgaeText = "Shades young corals and coats them in chemicals that bleach them. Brush it away to keep them growing.";
        public const string FireTitle = "FIRE CORAL";
        public const string FireText = "Not a true coral: it's a hydrozoan, and it stings like a jellyfish. It grows fast and crowds out young corals nearby. Scrape it off with the file.";
        public static readonly Color Green = new Color(.73f, .91f, .62f);
        public static readonly Color Yellow = new Color(1f, .90f, .45f);

        static bool hooked;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { hooked = false; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!hooked) { hooked = true; SceneManager.sceneLoaded += (_, __) => TryCreate(); }
            TryCreate();
        }

        static void TryCreate()
        {
            if (FindFirstObjectByType<ReefDeskInfoCards>() || FindFirstObjectByType<ReefStickyNote>(FindObjectsInactive.Include)) return;
            var desk = FindFirstObjectByType<ReefDeskTrial>(FindObjectsInactive.Include);
            if (desk) new GameObject("Worktable sticky notes (auto)").AddComponent<ReefDeskInfoCards>().desk = desk;
        }

        ReefDeskTrial desk;

        void LateUpdate()
        {
            var view = Camera.main;
            if (!desk || !view) return;
            var table = TableBounds(desk);
            var eye = view.transform.position;
            if (Vector3.Distance(eye, table.ClosestPoint(eye)) > 3.5f) return;
            CreateNotes(desk, eye);
            Destroy(gameObject);
        }

        public static Bounds TableBounds(ReefDeskTrial desk)
        {
            var table = new Bounds(desk.transform.position, Vector3.zero);
            bool any = false;
            foreach (var r in desk.GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer || r.GetComponentInParent<ReefStickyNote>() || r.bounds.size.magnitude > 6f) continue;
                if (!any) { table = r.bounds; any = true; } else table.Encapsulate(r.bounds);
            }
            return table;
        }

        /// <summary>Two notes on the table top, near the edge facing <paramref name="viewer"/>, reading from there.</summary>
        public static GameObject[] CreateNotes(ReefDeskTrial desk, Vector3 viewer)
        {
            var table = TableBounds(desk);
            Vector3 algaeSpot = table.center - desk.transform.right, fireSpot = table.center + desk.transform.right;
            foreach (var patch in FindObjectsByType<RackDirtPatch>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!patch.name.StartsWith("Practice spot")) continue;
                if (patch.surfaceKind == ReefSurfaceKind.FireCoral) fireSpot = patch.transform.position; else algaeSpot = patch.transform.position;
            }
            var right = Vector3.ProjectOnPlane(fireSpot - algaeSpot, Vector3.up);
            if (right.sqrMagnitude < .0004f) right = Vector3.ProjectOnPlane(desk.transform.right, Vector3.up);
            right.Normalize();
            var toViewer = Vector3.ProjectOnPlane(viewer - table.center, Vector3.up);
            var front = toViewer - right * Vector3.Dot(toViewer, right);
            if (front.sqrMagnitude < .0004f) front = Vector3.Cross(right, Vector3.up);
            front.Normalize();
            float Extent(Vector3 d) => Mathf.Abs(table.extents.x * d.x) + Mathf.Abs(table.extents.z * d.z);
            float inward = Mathf.Max(0f, Extent(front) - .1f), along = Extent(right) * .7f;
            return new[]
            {
                Note(desk, table, table.center - right * along + front * inward, front, -6f, "Algae sticky note", AlgaeTitle, AlgaeText, "Pinch to use tool: brush", Green),
                Note(desk, table, table.center + right * along + front * inward, front, 5f, "Fire coral sticky note", FireTitle, FireText, "Pinch to use tool: file", Yellow),
            };
        }

        static GameObject Note(ReefDeskTrial desk, Bounds table, Vector3 at, Vector3 front, float askew, string name, string title, string body, string footer, Color paper)
        {
            float top = table.max.y;
            foreach (var hit in Physics.RaycastAll(new Vector3(at.x, table.max.y + .3f, at.z), Vector3.down, table.size.y + .6f, ~0, QueryTriggerInteraction.Ignore))
                if (hit.collider.transform.IsChildOf(desk.transform)) { top = Mathf.Min(top, hit.point.y); break; }
            var go = new GameObject(name, typeof(BoxCollider), typeof(Rigidbody));
            go.SetActive(false);
            go.transform.SetParent(desk.transform, true);
            // Lies flat; its +Z (the text's top) points away from the reader.
            go.transform.SetPositionAndRotation(new Vector3(at.x, top + .001f, at.z), Quaternion.AngleAxis(askew, Vector3.up) * Quaternion.LookRotation(-front, Vector3.up));
            var body3 = go.GetComponent<Rigidbody>(); body3.isKinematic = true; body3.useGravity = false;
            var look = go.AddComponent<ReefStickyNoteVisual>();
            look.title = title; look.body = body; look.footer = footer; look.paper = paper;
            go.AddComponent<ReefStickyNote>();
            go.SetActive(true);
            return go;
        }
    }
}

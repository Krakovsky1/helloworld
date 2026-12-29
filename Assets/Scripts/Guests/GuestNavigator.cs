using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// SCRUM-102: pochôdzna mriežka ostrova pre hostí (WalkGrid) postavená zo scény.
//  - terén = model ostrova (Island_Large), pochôdzna je jeho rovná plocha,
//  - prekážky = všetky ostatné modely v scéne (budovy, palmy, kamene, ležadlá...), ktoré siahajú do výšky hosťa;
//    ignorujú sa nízke veci (kamienky, papradie), mólo, lode a samotní hostia,
//  - chodník = kamienky (Pebbles): hostia po ňom chodia, kde sa dá (krok po chodníku je lacnejší ako po tráve),
//  - keď sa zmení budova (vylepšenie, postavenie bazéna/wellness), mriežka sa v pozadí prepočíta
//    (počas prepočtu sa chodí podľa starej).
// Pozn.: aby sa dali čítať trojuholníky modelov, majú .obj súbory zapnuté Read/Write (isReadable: 1).
// Model bez Read/Write sa nahradí kvádrom podľa jeho rozmerov.
public class GuestNavigator : MonoBehaviour
{
    [Tooltip("Model ostrova (terén). Ak chýba, hľadá sa objekt Island_Large.")]
    [SerializeField] Transform island;

    [Tooltip("Veľkosť bunky mriežky (m)")]
    [SerializeField] float cellSize = 0.1f;

    [Tooltip("Pochôdzny je terén +- toľkoto metrov okolo rovnej plochy ostrova")]
    [SerializeField] float walkTolerance = 0.06f;

    [Tooltip("Prekážka musí zasahovať do pásma od (zem + toto) ...")]
    [SerializeField] float obstacleFromHeight = 0.06f;

    [Tooltip("... po (zem + toto) - zhruba výška hosťa")]
    [SerializeField] float obstacleToHeight = 1.1f;

    [Tooltip("Nižšie objekty (kamienky, papradie) hostí nezastavia")]
    [SerializeField] float minObstacleHeight = 0.35f;

    [Tooltip("Rezerva okolo prekážok v bunkách (hosť sa nedotkne steny)")]
    [SerializeField] int clearanceCells = 1;

    [Tooltip("Ako ďaleko od voľnej bunky môže byť začiatok/koniec cesty (dvere pri stene)")]
    [SerializeField] float snapRadius = 0.6f;

    [Tooltip("Objekty, ktorých názov obsahuje niektorý z týchto textov, nie sú prekážky")]
    [SerializeField] string[] ignoreNames = { "Pier", "Boat", "Pebbles" };

    [Tooltip("Objekty, ktorých názov obsahuje niektorý z týchto textov, sú chodník - hostia po ňom chodia radšej ako po tráve")]
    [SerializeField] string[] pathNames = { "Pebbles" };

    [Tooltip("Cena kroku po chodníku oproti tráve (1). Menej = hostia sa chodníka držia viac.")]
    [Range(0.1f, 1f)]
    [SerializeField] float pathCost = 0.3f;

    [Tooltip("O koľko buniek sa chodník rozšíri (vyplní medzery medzi kamienkami)")]
    [SerializeField] int pathGrowCells = 2;

    [Tooltip("Rozpočet času na prepočet mriežky v jednom snímku (ms)")]
    [SerializeField] float rebuildBudgetMs = 4f;

    static readonly string[] BuildingLabels = { "Hotel", "Restaurant", "Bar", "Pool", "Wellness" };

    public static GuestNavigator Instance { get; private set; }

    WalkGrid grid;
    bool rebuilding;
    BuildingUpgradeManager upgrades;
    BuildSpot[] spots;

    // Zvýši sa pri každej novej mriežke (napr. aby sa prepočítali dvere budov).
    public int Version { get; private set; }

    public bool Ready => grid != null && grid.Finished;
    public float SnapRadius => snapRadius;

    public static GuestNavigator Ensure(GameObject host)
    {
        if (Instance != null) return Instance;
        var nav = FindAnyObjectByType<GuestNavigator>();
        if (nav == null) nav = host.AddComponent<GuestNavigator>();
        Instance = nav;
        return nav;
    }

    void Awake()
    {
        if (Instance == null) Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Update()
    {
        // Lacná kontrola: zmenila sa niektorá budova? -> prepočet v pozadí.
        if (grid == null || rebuilding) return;
        if (BuildingsChanged(gridBuildings))
            StartCoroutine(Rebuild());
    }

    // Mriežka pripravená na použitie (prvýkrát sa postaví hneď, ďalšie razy v pozadí).
    public WalkGrid Grid()
    {
        if (grid == null)
        {
            // Ak sa mriežka postaviť nedala (chýba ostrov), skúsi sa znova až po zmene budov.
            if (buildFailed && !BuildingsChanged(gridBuildings))
                return null;

            CollectBuildings(gridBuildings);
            var e = BuildGrid(float.PositiveInfinity);
            while (e.MoveNext()) { }
            grid = builtGrid;
            buildFailed = grid == null;
            if (grid != null) Version++;
        }
        return grid;
    }

    bool buildFailed;

    // Budovy (modely), z ktorých je postavená aktuálna mriežka.
    readonly List<Object> gridBuildings = new List<Object>();
    readonly List<Object> currentBuildings = new List<Object>();

    public void MarkDirty()
    {
        gridBuildings.Clear();
        gridBuildings.Add(this);   // určite sa nebude zhodovať -> prepočet
    }

    IEnumerator Rebuild()
    {
        rebuilding = true;
        yield return null;   // starý model budovy sa zničí až na konci snímku

        var snapshot = new List<Object>();
        CollectBuildings(snapshot);

        var e = BuildGrid(rebuildBudgetMs);
        while (e.MoveNext()) yield return null;
        if (builtGrid != null)
        {
            grid = builtGrid;
            Version++;
        }

        gridBuildings.Clear();
        gridBuildings.AddRange(snapshot);
        rebuilding = false;
    }

    // Aktuálne modely budov (hotel, reštaurácia, bar a postavené bazén / wellness).
    void CollectBuildings(List<Object> list)
    {
        list.Clear();
        if (upgrades == null) upgrades = FindAnyObjectByType<BuildingUpgradeManager>();
        if (spots == null) spots = FindObjectsByType<BuildSpot>();

        if (upgrades != null)
            foreach (var label in BuildingLabels)
                list.Add(upgrades.GetBuilding(label));
        foreach (var s in spots)
            list.Add(s != null ? s.Model : null);
    }

    bool BuildingsChanged(List<Object> previous)
    {
        CollectBuildings(currentBuildings);
        if (currentBuildings.Count != previous.Count) return true;
        for (int i = 0; i < currentBuildings.Count; i++)
        {
            Object now = currentBuildings[i], before = previous[i];
            bool nowAlive = now != null, beforeAlive = before != null;   // Unity: zničený objekt == null
            if (nowAlive != beforeAlive) return true;
            if (nowAlive && !ReferenceEquals(now, before)) return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ stavba mriežky

    WalkGrid builtGrid;

    IEnumerator BuildGrid(float budgetMs)
    {
        builtGrid = null;
        var watch = System.Diagnostics.Stopwatch.StartNew();

        Transform root = FindIsland();
        if (root == null)
        {
            Debug.LogWarning("GuestNavigator: ostrov (Island_Large) sa nenašiel - hostia pôjdu priamo.");
            yield break;
        }

        var islandFilters = root.GetComponentsInChildren<MeshFilter>();
        Bounds area = new Bounds(root.position, Vector3.zero);
        bool any = false;
        foreach (var mf in islandFilters)
        {
            var r = mf.GetComponent<MeshRenderer>();
            if (r == null || !r.enabled || mf.sharedMesh == null) continue;
            if (!any) { area = r.bounds; any = true; }
            else area.Encapsulate(r.bounds);
        }
        if (!any)
        {
            Debug.LogWarning("GuestNavigator: ostrov nemá model - hostia pôjdu priamo.");
            yield break;
        }

        area.Expand(new Vector3(1f, 0f, 1f));
        int w = Mathf.CeilToInt(area.size.x / cellSize);
        int d = Mathf.CeilToInt(area.size.z / cellSize);
        var g = new WalkGrid(w, d, cellSize, area.min.x, area.min.z);

        // Terén
        bool readable = false;
        foreach (var mf in islandFilters)
        {
            var r = mf.GetComponent<MeshRenderer>();
            if (r == null || !r.enabled) continue;
            var mesh = mf.sharedMesh;
            if (mesh == null || !mesh.isReadable) continue;
            readable = true;

            var m = mf.transform.localToWorldMatrix;
            var verts = mesh.vertices;
            for (int i = 0; i < verts.Length; i++) verts[i] = m.MultiplyPoint3x4(verts[i]);

            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var tris = mesh.GetTriangles(s);
                for (int i = 0; i + 2 < tris.Length; i += 3)
                {
                    Vector3 a = verts[tris[i]], b = verts[tris[i + 1]], c = verts[tris[i + 2]];
                    g.AddGroundTriangle(a.x, a.y, a.z, b.x, b.y, b.z, c.x, c.y, c.z);
                }
            }
            foreach (var v in verts) g.AddGroundPoint(v.x, v.y, v.z);

            if (watch.Elapsed.TotalMilliseconds > budgetMs) { yield return null; watch.Restart(); }
        }

        if (readable)
            g.FinishGround(walkTolerance);
        else
        {
            Debug.LogWarning("GuestNavigator: model ostrova nemá zapnuté Read/Write - celý ostrov sa berie ako pochôdzny.");
            g.SetAllWalkable(area.max.y);
        }

        float top = g.TopY;
        float bandMin = top + obstacleFromHeight;
        float bandMax = top + obstacleToHeight;

        // Prekážky
        g.PathCost = pathCost;
        var renderers = FindObjectsByType<MeshRenderer>();
        foreach (var r in renderers)
        {
            if (IsPath(r, root))
            {
                AddPath(g, r);
                continue;
            }

            if (!IsObstacle(r, root, bandMin, bandMax, area)) continue;

            var mf = r.GetComponent<MeshFilter>();
            var mesh = mf != null ? mf.sharedMesh : null;
            if (mesh == null) continue;

            var m = r.transform.localToWorldMatrix;
            if (mesh.isReadable && !r.isPartOfStaticBatch)
            {
                var verts = mesh.vertices;
                for (int i = 0; i < verts.Length; i++) verts[i] = m.MultiplyPoint3x4(verts[i]);
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    var tris = mesh.GetTriangles(s);
                    for (int i = 0; i + 2 < tris.Length; i += 3)
                    {
                        Vector3 a = verts[tris[i]], b = verts[tris[i + 1]], c = verts[tris[i + 2]];
                        g.AddObstacleTriangle(a.x, a.y, a.z, b.x, b.y, b.z, c.x, c.y, c.z, bandMin, bandMax);
                    }
                }
            }
            else
            {
                AddBox(g, r.isPartOfStaticBatch ? Matrix4x4.identity : m,
                       r.isPartOfStaticBatch ? r.bounds : mesh.bounds, bandMin, bandMax);
            }

            if (watch.Elapsed.TotalMilliseconds > budgetMs) { yield return null; watch.Restart(); }
        }

        g.Finish(clearanceCells, pathGrowCells);
        builtGrid = g;
    }

    bool IsObstacle(MeshRenderer r, Transform islandRoot, float bandMin, float bandMax, Bounds area)
    {
        if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) return false;
        if (r.gameObject.layer == 5) return false;   // UI
        if (r.transform.IsChildOf(islandRoot)) return false;

        var b = r.bounds;
        if (b.max.y < bandMin || b.min.y > bandMax) return false;
        if (b.size.y < minObstacleHeight) return false;
        if (b.max.x < area.min.x || b.min.x > area.max.x || b.max.z < area.min.z || b.min.z > area.max.z) return false;

        // Hostia (aj skrytí v budovách), lode, mólo...
        if (r.GetComponentInParent<CharacterAnimator>() != null) return false;
        for (var t = r.transform; t != null; t = t.parent)
            foreach (var n in ignoreNames)
                if (!string.IsNullOrEmpty(n) && t.name.Contains(n)) return false;

        return true;
    }

    bool IsPath(MeshRenderer r, Transform islandRoot)
    {
        if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) return false;
        if (pathNames == null || pathNames.Length == 0) return false;
        if (r.transform.IsChildOf(islandRoot)) return false;
        for (var t = r.transform; t != null; t = t.parent)
            foreach (var n in pathNames)
                if (!string.IsNullOrEmpty(n) && t.name.Contains(n)) return true;
        return false;
    }

    // Pôdorys chodníka (trojuholníky modelu, alebo obdĺžnik podľa rozmerov, ak model nie je čitateľný).
    static void AddPath(WalkGrid g, MeshRenderer r)
    {
        var mf = r.GetComponent<MeshFilter>();
        var mesh = mf != null ? mf.sharedMesh : null;
        if (mesh != null && mesh.isReadable && !r.isPartOfStaticBatch)
        {
            var m = r.transform.localToWorldMatrix;
            var verts = mesh.vertices;
            for (int i = 0; i < verts.Length; i++) verts[i] = m.MultiplyPoint3x4(verts[i]);
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var tris = mesh.GetTriangles(s);
                for (int i = 0; i + 2 < tris.Length; i += 3)
                {
                    Vector3 a = verts[tris[i]], b = verts[tris[i + 1]], c = verts[tris[i + 2]];
                    g.AddPathTriangle(a.x, a.z, b.x, b.z, c.x, c.z);
                }
            }
            return;
        }

        var bb = r.bounds;
        g.AddPathTriangle(bb.min.x, bb.min.z, bb.max.x, bb.min.z, bb.max.x, bb.max.z);
        g.AddPathTriangle(bb.min.x, bb.min.z, bb.max.x, bb.max.z, bb.min.x, bb.max.z);
    }

    static readonly int[] BoxTris =
    {
        0, 1, 3, 0, 3, 2, 4, 6, 7, 4, 7, 5, 0, 4, 5, 0, 5, 1,
        2, 3, 7, 2, 7, 6, 0, 2, 6, 0, 6, 4, 1, 5, 7, 1, 7, 3
    };

    static void AddBox(WalkGrid g, Matrix4x4 m, Bounds b, float bandMin, float bandMax)
    {
        var c = new Vector3[8];
        for (int i = 0; i < 8; i++)
        {
            var p = new Vector3(
                (i & 4) != 0 ? b.max.x : b.min.x,
                (i & 2) != 0 ? b.max.y : b.min.y,
                (i & 1) != 0 ? b.max.z : b.min.z);
            c[i] = m.MultiplyPoint3x4(p);
        }
        for (int i = 0; i < BoxTris.Length; i += 3)
        {
            Vector3 a = c[BoxTris[i]], bb = c[BoxTris[i + 1]], cc = c[BoxTris[i + 2]];
            g.AddObstacleTriangle(a.x, a.y, a.z, bb.x, bb.y, bb.z, cc.x, cc.y, cc.z, bandMin, bandMax);
        }
    }

    Transform FindIsland()
    {
        if (island != null) return island;
        var go = GameObject.Find("Island_Large");
        if (go != null) island = go.transform;
        return island;
    }

    // ------------------------------------------------------------------ dotazy (svetové súradnice)

    public bool IsWalkableNear(Vector3 p, float radius)
    {
        var g = Grid();
        return g != null && g.IsWalkableNear(p.x, p.z, radius);
    }

    public bool IsObstacle(Vector3 p)
    {
        return grid != null && grid.IsObstacle(p.x, p.z);
    }

    public bool IsFree(Vector3 p)
    {
        return grid != null && grid.IsFree(p.x, p.z);
    }

    public bool Connected(Vector3 a, Vector3 b)
    {
        var g = Grid();
        return g != null && g.Connected(a.x, a.z, b.x, b.z, snapRadius);
    }

    // Cesta medzi bodmi (vrátane oboch koncov); y = výška terénu.
    public bool FindPath(Vector3 from, Vector3 to, List<Vector3> result)
    {
        result.Clear();
        var g = Grid();
        if (g == null) return false;

        var pts = new List<WalkGrid.Point>();
        if (!g.FindPath(from.x, from.z, to.x, to.z, snapRadius, pts)) return false;

        for (int i = 0; i < pts.Count; i++)
        {
            float fallback = i == 0 ? from.y : (i == pts.Count - 1 ? to.y : g.TopY);
            result.Add(new Vector3(pts[i].X, g.GroundY(pts[i].X, pts[i].Z, fallback), pts[i].Z));
        }
        result[0] = from;
        result[result.Count - 1] = to;
        return true;
    }

    // Dĺžka cesty z bodu k viacerým cieľom (nedosiahnuteľné = nekonečno).
    public float[] Distances(Vector3 from, IList<Vector3> targets)
    {
        var g = Grid();
        var pts = new List<WalkGrid.Point>(targets.Count);
        foreach (var t in targets) pts.Add(new WalkGrid.Point(t.x, t.z));
        if (g == null)
        {
            var none = new float[targets.Count];
            for (int i = 0; i < none.Length; i++) none[i] = float.PositiveInfinity;
            return none;
        }
        return g.Distances(from.x, from.z, pts, snapRadius);
    }

    // Vzdialenosť k chodníku (kamienkom) v okruhu maxRadius; inak nekonečno.
    public float PathDistance(Vector3 p, float maxRadius)
    {
        var g = Grid();
        return g != null ? g.PathDistance(p.x, p.z, maxRadius) : float.PositiveInfinity;
    }

    public float GroundY(Vector3 p)
    {
        return grid != null ? grid.GroundY(p.x, p.z, p.y) : p.y;
    }
}

using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// SCRUM-102: hostia chodia z budovy do budovy podľa svojich požiadaviek.
//  - po vystúpení z móla dostane hosť prvú požiadavku a ide rovno do príslušnej budovy
//    (Izba -> Hotel, Jedlo -> Reštaurácia, Nápoj -> Bar, Relax -> Bazén alebo Wellness),
//  - keď je požiadavka splnená, hosť ostáva v budove, kým nedostane požiadavku pre inú budovu - potom sa presunie,
//  - cesty hľadá GuestNavigator (mriežka ostrova), takže hostia obchádzajú budovy, palmy aj kamene (žiadny clipping),
//  - ak na hosťa nezostal voľný zamestnanec (malá kapacita), čaká viditeľne pred budovou, kým ho niekto neobslúži,
//  - na konci pobytu ide hosť z budovy, v ktorej bol naposledy, na mólo k lodi (GuestWaveManager.Departure.cs).
// Vchod budovy: hotel má body Hotel Entry/Front/Door; ostatné budovy majú vchod v strede prednej steny (os +Z modelu).
// Ak k niektorej strane vedie chodník z kamienkov, vchod je tam. Ak je predná strana neprístupná
// (alebo je budova v zozname "Vchod z ľubovoľnej strany"), použije sa strana najbližšie k cestičke.
public partial class GuestWaveManager
{
    [Header("SCRUM-102 Hostia chodia medzi budovami")]
    [Tooltip("Vypnuté = pôvodné správanie (všetci hostia idú do hotela a ostanú v ňom)")]
    [SerializeField] bool guestsVisitBuildings = true;

    [Tooltip("Ako ďaleko pred stenou budovy hosť zastane pred vstupom (m)")]
    [SerializeField] float buildingEntryDistance = 0.35f;

    [Tooltip("Ako často hosť zisťuje, či má ísť do inej budovy (s)")]
    [SerializeField] float visitCheckInterval = 0.3f;

    [Tooltip("Budovy, do ktorých sa dá vojsť z ľubovoľnej strany (vyberie sa strana najbližšie k cestičke)")]
    [SerializeField] string[] anySideBuildings = { "Pool" };

    [Tooltip("Predná strana budovy sa použije, ak cesta k nej nie je o viac ako toľkoto metrov dlhšia než k najbližšej strane")]
    [SerializeField] float frontSidePreference = 6f;

    [Tooltip("Ak chodník (kamienky) končí najviac toľkoto metrov od niektorej strany budovy, vchod je na tej strane")]
    [SerializeField] float pathDoorRadius = 1f;

    [Tooltip("Rozostup čakajúcich hostí pred budovou (m)")]
    [SerializeField] float waitingSpacing = 0.32f;

    [Tooltip("Hosť vyjde čakať pred budovu, až keď na zamestnanca čaká aspoň toľkoto sekúnd (aby neodbiehal pri krátkom čakaní)")]
    [SerializeField] float waitOutsideAfter = 0.6f;

    struct Door
    {
        public Vector3 entry;   // pred budovou (tu začína/končí cesta po ostrove)
        public Vector3 front;   // tesne pri stene
        public Vector3 door;    // vnútri budovy (hosť sa sem zmenší a zmizne)
        public Vector3 outward; // smer von z budovy (vodorovne)
    }

    class DoorCache
    {
        public GameObject building;
        public int version;
        public Door door;
    }

    readonly Dictionary<string, DoorCache> doors = new Dictionary<string, DoorCache>();
    BuildSpot[] buildSpots;

    bool VisitsEnabled => guestsVisitBuildings;

    GuestNavigator Nav()
    {
        return VisitsEnabled ? GuestNavigator.Ensure(gameObject) : null;
    }

    // ---------------------------------------------------------------- budovy

    GameObject BuildingObject(string label)
    {
        if (string.IsNullOrEmpty(label)) return null;

        if (label == "Pool" || label == "Wellness")
        {
            if (buildSpots == null || buildSpots.Length == 0)
                buildSpots = FindObjectsByType<BuildSpot>();
            foreach (var s in buildSpots)
                if (s != null && s.Label == label)
                    return s.IsBuilt ? s.Model : null;
            return null;
        }

        if (upgrades == null) upgrades = FindAnyObjectByType<BuildingUpgradeManager>();
        return upgrades != null ? upgrades.GetBuilding(label) : null;
    }

    // Do ktorej budovy má hosť ísť (null = nikam, ostáva tam, kde je).
    string WantedBuilding(GameObject guest, string current)
    {
        var needs = guest != null ? guest.GetComponent<GuestNeeds>() : null;
        if (needs == null) return null;

        GuestNeed need = null;
        foreach (var n in needs.Needs)
            if (n != null && !n.IsCompleted) { need = n; break; }   // najstaršia nesplnená požiadavka
        if (need != null)
            return BuildingForNeed(guest, need.Type, need, current);

        // Žiadna rozbehnutá požiadavka - ide tam, kde vznikne ďalšia (odložená do príchodu).
        var generator = guest.GetComponent<GuestNeedsGenerator>();
        if (generator != null && generator.PendingNeeds.Count > 0)
            return BuildingForNeed(guest, generator.PendingNeeds[0], null, current);
        return null;
    }

    // Budova pre daný druh požiadavky: kde hosť už je, budova zamestnanca, ktorý ho obsluhuje, alebo najbližšia.
    string BuildingForNeed(GameObject guest, GuestNeedType type, GuestNeed need, string current)
    {
        var candidates = new List<string>();
        foreach (var label in StaffRoster.BuildingsFor(type))
            if (BuildingObject(label) != null) candidates.Add(label);
        if (candidates.Count == 0) return null;
        if (current != null && candidates.Contains(current)) return current;

        // Ak už hosťa obsluhuje zamestnanec, ide do jeho budovy (Relax: bazén alebo wellness).
        if (need != null)
        {
            if (guestServiceManager == null) guestServiceManager = FindAnyObjectByType<GuestServiceManager>();
            if (guestServiceManager != null)
                foreach (var req in guestServiceManager.ActiveRequests)
                    if (req != null && req.Need == need && req.IsAssigned && req.MainServer != null &&
                        candidates.Contains(req.MainServer.building))
                        return req.MainServer.building;
        }

        if (candidates.Count == 1) return candidates[0];

        // Viac budov (Relax: bazén aj wellness): kde má personál viac voľných miest a je menej hostí,
        // pri zhode náhodne - aby sa používali obe budovy, nie stále tá bližšia.
        var roster = StaffRoster.Instance;
        string best = candidates[0];
        float bestScore = float.MinValue;
        foreach (var label in candidates)
        {
            float score = (roster != null ? roster.FreeSlotsInBuilding(label) : 0) - GuestsAt(label) + Random.value * 0.9f;
            if (score > bestScore) { bestScore = score; best = label; }
        }
        return best;
    }

    // Koľko hostí vlny je v budove, čaká pred ňou alebo k nej ide.
    int GuestsAt(string label)
    {
        int n = 0;
        foreach (var g in currentWaveGuests)
        {
            var v = g != null ? g.GetComponent<GuestVisit>() : null;
            if (v != null && (v.Heading == label || (v.Heading == null && v.Building == label))) n++;
        }
        return n;
    }

    // Hosť čaká pred budovou a iná budova tej istej služby (bazén / wellness) má voľný personál -> pôjde tam.
    string AlternativeBuilding(GameObject guest, GuestVisit visit)
    {
        var needs = guest.GetComponent<GuestNeeds>();
        var roster = StaffRoster.Instance;
        if (needs == null || roster == null) return null;

        GuestNeed need = null;
        foreach (var n in needs.Needs)
            if (n != null && !n.IsCompleted) { need = n; break; }
        if (need == null) return null;

        int required = guest.GetComponent<VipGuestMarker>() != null ? 2 : 1;
        foreach (var label in StaffRoster.BuildingsFor(need.Type))
            if (label != visit.Building && BuildingObject(label) != null && roster.FreeSlotsInBuilding(label) >= required)
                return label;
        return null;
    }

    // Budova pre prvú (vopred vybranú) požiadavku hosťa - kam ide z móla. Požiadavka ešte nevznikla.
    string FirstBuilding(GameObject guest)
    {
        var generator = guest != null ? guest.GetComponent<GuestNeedsGenerator>() : null;
        GuestNeedType? first = generator != null ? generator.PlanFirstNeed() : null;
        return first.HasValue ? BuildingForNeed(guest, first.Value, null, null) : null;
    }

    // Bod, kde sa trasa z móla napája na ostrov (koniec Guest Path) - podľa neho sa vyberá strana vchodu.
    Vector3 NavHub()
    {
        var walk = Children(guestPath);
        if (walk.Count > 0) return walk[walk.Count - 1];
        var hotel = BuildingObject(hotelLabel);
        return hotel != null ? hotel.transform.TransformPoint(hotelEntryLocal) : transform.position;
    }

    bool TryGetDoor(string label, out Door door)
    {
        door = default;
        var obj = BuildingObject(label);
        if (obj == null) return false;

        var nav = Nav();
        int version = nav != null ? nav.Version : 0;

        DoorCache cache;
        if (doors.TryGetValue(label, out cache) && ReferenceEquals(cache.building, obj) && cache.version == version)
        {
            door = cache.door;
            return true;
        }

        var t = obj.transform;

        if (label == hotelLabel)
        {
            door.entry = t.TransformPoint(hotelEntryLocal);
            door.front = t.TransformPoint(hotelFrontLocal);
            door.door = t.TransformPoint(hotelDoorLocal);
            door.outward = Flat(door.entry - door.door);
        }
        else if (!ComputeDoor(label, obj, nav, out door))
        {
            return false;
        }

        doors[label] = new DoorCache { building = obj, version = nav != null ? nav.Version : 0, door = door };
        return true;
    }

    // Vchod v strede steny budovy (podľa rozmerov modelu v jeho vlastných osiach).
    bool ComputeDoor(string label, GameObject obj, GuestNavigator nav, out Door door)
    {
        door = default;
        var t = obj.transform;
        var toLocal = t.worldToLocalMatrix;

        bool has = false;
        var lb = new Bounds();
        foreach (var mf in obj.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue;
            var m = toLocal * mf.transform.localToWorldMatrix;
            var b = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                var p = m.MultiplyPoint3x4(new Vector3(
                    (i & 4) != 0 ? b.max.x : b.min.x,
                    (i & 2) != 0 ? b.max.y : b.min.y,
                    (i & 1) != 0 ? b.max.z : b.min.z));
                if (!has) { lb = new Bounds(p, Vector3.zero); has = true; }
                else lb.Encapsulate(p);
            }
        }
        if (!has) return false;

        // Strany: 0 = predná (+Z), 1 = zadná, 2 = pravá, 3 = ľavá.
        var faces = new[]
        {
            new Vector3(lb.center.x, lb.min.y, lb.max.z),
            new Vector3(lb.center.x, lb.min.y, lb.min.z),
            new Vector3(lb.max.x, lb.min.y, lb.center.z),
            new Vector3(lb.min.x, lb.min.y, lb.center.z),
        };
        var dirs = new[] { Vector3.forward, Vector3.back, Vector3.right, Vector3.left };

        var entries = new List<Vector3>(4);
        var worldFaces = new Vector3[4];
        var worldDirs = new Vector3[4];
        Vector3 center = t.TransformPoint(lb.center);
        for (int i = 0; i < 4; i++)
        {
            worldFaces[i] = t.TransformPoint(faces[i]);
            worldDirs[i] = Flat(t.TransformDirection(dirs[i]));
            worldFaces[i] = RefineFace(nav, worldFaces[i], worldDirs[i], center);
            entries.Add(worldFaces[i] + worldDirs[i] * buildingEntryDistance);
        }

        int pick = 0;
        if (nav != null)
        {
            var dist = nav.Distances(NavHub(), entries);
            int best = -1;
            for (int i = 0; i < 4; i++)
                if (!float.IsInfinity(dist[i]) && (best < 0 || dist[i] < dist[best])) best = i;

            bool anySide = System.Array.IndexOf(anySideBuildings, label) >= 0;
            if (best >= 0)
                pick = !anySide && !float.IsInfinity(dist[0]) && dist[0] <= dist[best] + frontSidePreference ? 0 : best;

            // Ak k niektorej strane vedie chodník (kamienky), vchod je tam.
            int onPath = -1;
            for (int i = 0; i < 4; i++)
                if (!float.IsInfinity(dist[i]) && !float.IsInfinity(nav.PathDistance(entries[i], pathDoorRadius)) &&
                    (onPath < 0 || dist[i] < dist[onPath]))
                    onPath = i;
            if (onPath >= 0) pick = onPath;
        }

        Vector3 dir = worldDirs[pick];
        Vector3 face = worldFaces[pick];
        float y = nav != null ? nav.GroundY(entries[pick]) : face.y;
        face.y = y;

        door.entry = face + dir * buildingEntryDistance;
        door.front = face + dir * 0.15f;
        door.door = face - dir * 0.3f;
        door.outward = dir;
        return true;
    }

    // Rozmery modelu môžu siahať ďalej ako samotná budova (palma, girlanda) - skutočnú stenu nájdeme na mriežke:
    // od okraja rozmerov ideme smerom k stredu, kým nenarazíme na prekážku.
    static Vector3 RefineFace(GuestNavigator nav, Vector3 face, Vector3 dir, Vector3 center)
    {
        if (nav == null || !nav.Ready || dir.sqrMagnitude < 0.5f) return face;

        float depth = Vector3.Dot(face - center, dir);
        for (float d = -0.2f; d < depth; d += 0.05f)
        {
            Vector3 p = face - dir * d;
            if (nav.IsObstacle(p))
            {
                p.y = face.y;
                return p;
            }
        }
        return face;
    }

    // ---------------------------------------------------------------- príchod z móla

    // Index bodu, od ktorého je celá zvyšná trasa na ostrove (-1 = nikde).
    static int LandStartIndex(List<Vector3> points, GuestNavigator nav)
    {
        int first = -1;
        for (int i = points.Count - 1; i >= 0; i--)
        {
            if (!nav.IsWalkableNear(points[i], 0.3f)) break;
            first = i;
        }
        return first;
    }

    // Index bodu, po ktorý je trasa (od začiatku) na ostrove (-1 = nikde).
    static int LandEndIndex(List<Vector3> points, GuestNavigator nav)
    {
        int last = -1;
        for (int i = 0; i < points.Count; i++)
        {
            if (!nav.IsWalkableNear(points[i], 0.3f)) break;
            last = i;
        }
        return last;
    }

    // Príchod: hosť ide po trase od bodu land a odbočí tam, kde je cesta do budovy najkratšia.
    int BestArrivalJoin(List<Vector3> points, int land, Vector3 entry, GuestNavigator nav)
    {
        var candidates = points.GetRange(land, points.Count - land);
        var dist = nav.Distances(entry, candidates);

        int best = -1;
        float bestCost = float.PositiveInfinity, along = 0f;
        for (int i = 0; i < candidates.Count; i++)
        {
            if (i > 0) along += Vector3.Distance(candidates[i - 1], candidates[i]);
            float cost = along + dist[i];
            if (cost < bestCost) { bestCost = cost; best = i; }
        }
        return best < 0 ? -1 : land + best;
    }

    // Odchod: z budovy na trasu k mólu - bod j (0..landEnd), z ktorého je cesta k lodi najkratšia.
    int BestDepartureJoin(Vector3 from, List<Vector3> path, int landEnd, GuestNavigator nav)
    {
        var candidates = path.GetRange(0, landEnd + 1);
        var dist = nav.Distances(from, candidates);

        var rest = new float[path.Count];
        for (int i = path.Count - 2; i >= 0; i--)
            rest[i] = rest[i + 1] + Vector3.Distance(path[i], path[i + 1]);

        int best = -1;
        float bestCost = float.PositiveInfinity;
        for (int i = 0; i < candidates.Count; i++)
        {
            float cost = dist[i] + rest[i];
            if (cost < bestCost) { bestCost = cost; best = i; }
        }
        return best;
    }

    // ---------------------------------------------------------------- chôdza

    // Chôdza po ceste z mriežky (výška podľa terénu). Preruší sa, keď hosť odchádza (abort).
    IEnumerator WalkNavPath(Transform guest, List<Vector3> pts, float speed, float sideOffset, GuestVisit abortVisit)
    {
        var path = new List<Vector3>(pts);
        // Hostia nejdú presne v jednej stope (posun do strany len vo vnútri cesty, nie pri dverách).
        for (int i = 1; i < path.Count - 1; i++)
            path[i] = Offset(pts, i, sideOffset * 0.6f);

        var nav = GuestNavigator.Instance;

        for (int i = 1; i < path.Count; i++)
        {
            Vector3 a = path[i - 1], b = path[i];
            float len = Vector3.Distance(Flat2(a), Flat2(b));
            if (len < 0.001f) continue;

            Face(guest, b - a);
            float d = 0f;
            while (d < len)
            {
                if (abortVisit != null && abortVisit.Leaving) yield break;

                d = Mathf.Min(len, d + speed * Time.deltaTime);
                Vector3 p = Vector3.Lerp(a, b, d / len);
                if (nav != null) p.y = nav.GroundY(p);
                guest.position = p;
                yield return null;
            }
        }
    }

    static Vector3 Flat2(Vector3 v)
    {
        v.y = 0f;
        return v;
    }

    // Hosť vojde do budovy: pred dvere -> dvere (zmenší sa a zmizne).
    IEnumerator EnterBuilding(GameObject guest, GuestVisit visit, string label, Door door, float speed)
    {
        yield return WalkSegment(guest.transform, guest.transform.position, door.front, speed);
        yield return WalkScaled(guest.transform, door.front, door.door, speed, guestScale, 0f);

        HideGuest(guest);
        var anim = guest.GetComponent<CharacterAnimator>();
        if (anim != null) anim.state = CharState.Idle;

        if (visit != null)
        {
            ReleaseWaitingSpot(visit);
            visit.Building = label;
            visit.Inside = true;
        }
    }

    // Hosť vyjde z budovy: dvere -> pred dvere (zväčší sa) -> pred budovu.
    IEnumerator ExitBuilding(GameObject guest, GuestVisit visit, Door door, float speed)
    {
        var anim = guest.GetComponent<CharacterAnimator>();
        if (anim != null) anim.state = CharState.Walk;

        yield return WalkScaled(guest.transform, door.door, door.front, speed, 0f, guestScale);
        yield return WalkSegment(guest.transform, door.front, door.entry, speed);

        if (visit != null) visit.Inside = false;
    }

    // ---------------------------------------------------------------- presuny medzi budovami

    IEnumerator GuestVisitLoop(GameObject guest, GuestVisit visit)
    {
        var wait = new WaitForSeconds(Mathf.Max(0.05f, visitCheckInterval));

        while (guest != null && !visit.Leaving && !DepartureRunning)
        {
            bool atBuilding = visit.Inside || visit.Waiting;
            string want = atBuilding ? WantedBuilding(guest, visit.Building) : null;

            if (want != null && want != visit.Building && Time.time >= visit.RetryAt)
            {
                yield return MoveToBuilding(guest, visit, want);
                continue;
            }

            if (visit.Inside || visit.Waiting)
                CommitPendingHere(guest, visit);

            if (atBuilding)
            {
                // Čaká na voľného zamestnanca? -> vyjde pred budovu; obslúžený -> vojde dnu.
                bool mustWait = MustWaitOutside(guest, visit.Building);
                if (!mustWait) visit.WaitSince = -1f;
                else if (visit.WaitSince < 0f) visit.WaitSince = Time.time;

                // Čaká už chvíľu a v inej budove tej istej služby je voľno -> presunie sa tam.
                if (mustWait && visit.Waiting && Time.time - visit.WaitSince >= 2f && Time.time >= visit.RetryAt)
                {
                    string alt = AlternativeBuilding(guest, visit);
                    if (alt != null)
                    {
                        yield return MoveToBuilding(guest, visit, alt);
                        continue;
                    }
                }

                if (mustWait && visit.Inside && Time.time - visit.WaitSince >= waitOutsideAfter)
                {
                    yield return StepOutToWait(guest, visit);
                    continue;
                }
                if (!mustWait && visit.Waiting)
                {
                    yield return EnterFromWaiting(guest, visit);
                    continue;
                }
            }

            yield return wait;
        }
    }

    // Odložené požiadavky, ktoré obsluhuje budova, v ktorej hosť práve je, teraz vzniknú.
    void CommitPendingHere(GameObject guest, GuestVisit visit)
    {
        var generator = guest != null ? guest.GetComponent<GuestNeedsGenerator>() : null;
        if (generator == null || generator.PendingNeeds.Count == 0 || string.IsNullOrEmpty(visit.Building)) return;

        string here = visit.Building;
        generator.CommitPending(type => System.Array.IndexOf(StaffRoster.BuildingsFor(type), here) >= 0);
    }

    // Presun sa nepodaril (budova chýba, cesta neexistuje) - požiadavky vzniknú aj tak, aby hra nestála.
    static void CommitAllPending(GameObject guest)
    {
        var generator = guest != null ? guest.GetComponent<GuestNeedsGenerator>() : null;
        if (generator != null) generator.CommitPending(null);
    }

    // Hosť čaká na obsluhu v tejto budove, ale zatiaľ ho nikto neobsluhuje (všetci zamestnanci sú obsadení)?
    bool MustWaitOutside(GameObject guest, string label)
    {
        // Pred prijatím vlny sa nikto neobsluhuje - hostia sú normálne v budovách.
        if (!WaveDecisionMade || !IsWaveAccepted) return false;

        var needs = guest != null ? guest.GetComponent<GuestNeeds>() : null;
        if (needs == null || string.IsNullOrEmpty(label)) return false;

        GuestNeed need = null;
        foreach (var n in needs.Needs)
            if (n != null && !n.IsCompleted) { need = n; break; }
        if (need == null) return false;
        if (System.Array.IndexOf(StaffRoster.BuildingsFor(need.Type), label) < 0) return false;

        if (guestServiceManager == null) guestServiceManager = FindAnyObjectByType<GuestServiceManager>();
        if (guestServiceManager == null) return false;

        foreach (var req in guestServiceManager.ActiveRequests)
            if (req != null && req.Need == need && req.IsAssigned)
                return false;
        return true;   // požiadavka čaká (v zozname alebo v rade) -> hosť čaká pred budovou
    }

    // ---------------------------------------------------------------- čakanie pred budovou

    readonly Dictionary<string, List<GuestVisit>> waitingAt = new Dictionary<string, List<GuestVisit>>();

    // Miesto v rade pred budovou: rady po troch (stred, vľavo, vpravo), ďalší rad o kúsok ďalej od dverí.
    Vector3 TakeWaitingSpot(GuestVisit visit, string label, Door door)
    {
        List<GuestVisit> list;
        if (!waitingAt.TryGetValue(label, out list)) waitingAt[label] = list = new List<GuestVisit>();
        list.RemoveAll(v => v == null || !v.Waiting && v != visit);

        int slot = list.IndexOf(visit);
        if (slot < 0)
        {
            // Prvé voľné miesto (miesta po odídených hosťoch sa znova použijú).
            var used = new HashSet<int>();
            foreach (var v in list) used.Add(v.WaitSlot);
            slot = 0;
            while (used.Contains(slot)) slot++;
            visit.WaitSlot = slot;
            list.Add(visit);
        }

        var nav = GuestNavigator.Instance;
        Vector3 side = new Vector3(door.outward.z, 0f, -door.outward.x);
        int[] cols = { 0, -1, 1 };

        // Ak je miesto v prekážke (palma, stena), skúsi ďalšie.
        for (int k = visit.WaitSlot; k < visit.WaitSlot + 12; k++)
        {
            int row = k / 3, col = cols[k % 3];
            Vector3 p = door.entry + door.outward * (0.1f + row * waitingSpacing) + side * (col * waitingSpacing);
            if (nav == null || !nav.Ready || nav.IsFree(p))
            {
                if (nav != null) p.y = nav.GroundY(p);
                return p;
            }
        }
        return door.entry;
    }

    void ReleaseWaitingSpot(GuestVisit visit)
    {
        if (visit == null) return;
        foreach (var list in waitingAt.Values)
            list.Remove(visit);
        visit.Waiting = false;
    }

    // Hosť je pred vchodom (door.entry) - buď vojde dnu, alebo si stane do radu, ak ho nikto neobsluhuje.
    IEnumerator ArriveAtBuilding(GameObject guest, GuestVisit visit, string label, Door door, float speed)
    {
        // Práve vzniknutú požiadavku obsluha prevezme až na konci snímku (automatické priradenie).
        yield return null;

        if (visit != null && MustWaitOutside(guest, label))
        {
            yield return WalkToWaitingSpot(guest, visit, label, door, speed);
            yield break;
        }

        yield return EnterBuilding(guest, visit, label, door, speed);
    }

    IEnumerator WalkToWaitingSpot(GameObject guest, GuestVisit visit, string label, Door door, float speed)
    {
        visit.Building = label;
        visit.Inside = false;

        Vector3 spot = TakeWaitingSpot(visit, label, door);
        visit.Waiting = true;
        yield return WalkSegment(guest.transform, guest.transform.position, spot, speed);

        Face(guest.transform, -door.outward);   // pozerá na budovu
        var anim = guest.GetComponent<CharacterAnimator>();
        if (anim != null) anim.state = CharState.Waiting;
    }

    IEnumerator StepOutToWait(GameObject guest, GuestVisit visit)
    {
        Door door;
        if (!TryGetDoor(visit.Building, out door)) yield break;

        visit.Moving = true;
        guest.transform.position = door.door;
        yield return ExitBuilding(guest, visit, door, visit.Speed);
        if (!visit.Leaving)
            yield return WalkToWaitingSpot(guest, visit, visit.Building, door, visit.Speed);
        visit.Moving = false;
    }

    IEnumerator EnterFromWaiting(GameObject guest, GuestVisit visit)
    {
        Door door;
        if (!TryGetDoor(visit.Building, out door)) yield break;

        visit.Moving = true;
        ReleaseWaitingSpot(visit);
        var anim = guest.GetComponent<CharacterAnimator>();
        if (anim != null) anim.state = CharState.Walk;

        yield return WalkSegment(guest.transform, guest.transform.position, door.entry, visit.Speed);
        if (!visit.Leaving)
            yield return EnterBuilding(guest, visit, visit.Building, door, visit.Speed);
        visit.Moving = false;
    }

    IEnumerator MoveToBuilding(GameObject guest, GuestVisit visit, string target)
    {
        var nav = Nav();
        Door to, from;
        if (nav == null || !TryGetDoor(target, out to) || !TryGetDoor(visit.Building, out from))
        {
            visit.RetryAt = Time.time + 3f;
            CommitAllPending(guest);
            yield break;
        }

        // Cestu hľadáme ešte pred výstupom z budovy - ak neexistuje, hosť ostane, kde je.
        bool wasWaiting = visit.Waiting;
        Vector3 start = wasWaiting ? guest.transform.position : from.entry;
        var path = new List<Vector3>();
        if (!nav.FindPath(start, to.entry, path))
        {
            visit.RetryAt = Time.time + 3f;
            CommitAllPending(guest);
            yield break;
        }

        visit.Moving = true;
        visit.Heading = target;
        visit.WaitSince = -1f;

        if (wasWaiting)
        {
            // Čakal pred budovou - ide rovno odtiaľ.
            ReleaseWaitingSpot(visit);
            var anim = guest.GetComponent<CharacterAnimator>();
            if (anim != null) anim.state = CharState.Walk;
        }
        else
        {
            guest.transform.position = from.door;
            yield return ExitBuilding(guest, visit, from, visit.Speed);
        }

        if (!visit.Leaving)
            yield return WalkNavPath(guest.transform, path, visit.Speed, visit.SideOffset, visit);

        if (!visit.Leaving)
        {
            // Požiadavka vznikne pri príchode - ešte pred rozhodnutím, či hosť vojde dnu alebo počká vonku.
            visit.Building = target;
            CommitPendingHere(guest, visit);
            yield return ArriveAtBuilding(guest, visit, target, to, visit.Speed);
        }

        visit.Heading = null;
        visit.Moving = false;
    }

    IEnumerator PrebuildNav()
    {
        // Počkáme, kým sa v scéne objavia modely budov (BuildingUpgradeManager, BuildSpot).
        yield return null;
        yield return null;

        var nav = Nav();
        if (nav != null)
            nav.Grid();
    }

    void StartVisits(GameObject guest, GuestVisit visit)
    {
        if (VisitsEnabled && guest != null && visit != null && (visit.Inside || visit.Waiting))
            StartCoroutine(GuestVisitLoop(guest, visit));
    }

    // Obnova uloženej hry: hosť sa objaví (skrytý) v budove svojej najstaršej nesplnenej požiadavky.
    void PlaceRestoredGuest(GameObject guest)
    {
        var visit = guest.GetComponent<GuestVisit>();
        if (visit == null) visit = guest.AddComponent<GuestVisit>();

        string where = hotelLabel;
        if (VisitsEnabled)
        {
            string want = WantedBuilding(guest, null);
            Door tmp;
            if (want != null && TryGetDoor(want, out tmp)) where = want;
        }

        Door door;
        if (TryGetDoor(where, out door))
            guest.transform.position = door.door;

        visit.Building = where;
        visit.Inside = true;

        var generator = guest.GetComponent<GuestNeedsGenerator>();
        if (generator != null) generator.DeferUntilArrival = VisitsEnabled && Nav() != null && Nav().Ready;
        visit.SideOffset = Random.Range(-0.08f, 0.08f);
        visit.Speed = guestSpeed * Random.Range(0.9f, 1.1f);

        StartVisits(guest, visit);
    }
}

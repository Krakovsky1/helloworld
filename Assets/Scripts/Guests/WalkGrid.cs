using System;
using System.Collections.Generic;

// SCRUM-102: mriežka, po ktorej chodia hostia medzi budovami (bez Unity API, dá sa testovať mimo Unity).
//  - terén: do každej bunky sa zapíše najvyšší bod ostrova; pochôdzne sú bunky vo výške rovnej plochy ostrova
//    (voda, svahy k moru aj kopce sú nepochôdzne),
//  - prekážky: trojuholníky budov, paliem, kameňov... v pásme od zeme po výšku hosťa zablokujú bunky pod sebou,
//  - okolo prekážok sa pridá rezerva (hosť nesmie prejsť cez roh budovy - žiadny clipping),
//  - chodníky (kamienky): bunky pod nimi sú "lacnejšie", takže hostia idú po chodníku, kde sa dá,
//  - A* (8 smerov, bez prerezávania rohov) + vyrovnanie cesty (priame úseky len tam, kde neodbočia z chodníka).
public sealed class WalkGrid
{
    public struct Point
    {
        public float X, Z;
        public Point(float x, float z) { X = x; Z = z; }
    }

    public readonly int Width;
    public readonly int Depth;
    public readonly float CellSize;
    public readonly float OriginX;
    public readonly float OriginZ;

    const float NoGround = -100000f;

    readonly float[] ground;
    readonly bool[] walkable;
    readonly bool[] blocked;
    readonly bool[] onPath;
    float[] cost;
    bool[] free;
    int[] component;

    public float TopY { get; private set; }
    public bool Finished { get; private set; }

    public WalkGrid(int width, int depth, float cellSize, float originX, float originZ)
    {
        Width = Math.Max(1, width);
        Depth = Math.Max(1, depth);
        CellSize = Math.Max(0.01f, cellSize);
        OriginX = originX;
        OriginZ = originZ;

        int n = Width * Depth;
        ground = new float[n];
        walkable = new bool[n];
        blocked = new bool[n];
        onPath = new bool[n];
        for (int i = 0; i < n; i++) ground[i] = NoGround;
    }

    // ------------------------------------------------------------------ súradnice

    public int CellX(float x) { return (int)Math.Floor((x - OriginX) / CellSize); }
    public int CellZ(float z) { return (int)Math.Floor((z - OriginZ) / CellSize); }
    public float CenterX(int cx) { return OriginX + (cx + 0.5f) * CellSize; }
    public float CenterZ(int cz) { return OriginZ + (cz + 0.5f) * CellSize; }
    public bool InBounds(int cx, int cz) { return cx >= 0 && cz >= 0 && cx < Width && cz < Depth; }
    int Index(int cx, int cz) { return cz * Width + cx; }

    public bool IsWalkable(float x, float z)
    {
        int cx = CellX(x), cz = CellZ(z);
        return InBounds(cx, cz) && walkable[Index(cx, cz)];
    }

    // Pochôdzny terén niekde v okruhu (body trás na pláži môžu byť tesne pri prekážke).
    public bool IsWalkableNear(float x, float z, float radius)
    {
        int r = (int)Math.Ceiling(radius / CellSize);
        int cx = CellX(x), cz = CellZ(z);
        for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                int nx = cx + dx, nz = cz + dz;
                if (InBounds(nx, nz) && walkable[Index(nx, nz)]) return true;
            }
        return false;
    }

    public bool IsFree(float x, float z)
    {
        int cx = CellX(x), cz = CellZ(z);
        return Finished && InBounds(cx, cz) && free[Index(cx, cz)];
    }

    // Pochôdzny terén, ale zablokovaný prekážkou (alebo rezervou okolo nej).
    public bool IsObstacle(float x, float z)
    {
        int cx = CellX(x), cz = CellZ(z);
        if (!Finished || !InBounds(cx, cz)) return false;
        int i = Index(cx, cz);
        return walkable[i] && !free[i];
    }

    // Výška zeme (pre chôdzu hosťa); mimo ostrova vráti fallback.
    public float GroundY(float x, float z, float fallback)
    {
        int cx = CellX(x), cz = CellZ(z);
        if (!InBounds(cx, cz)) return fallback;
        float y = ground[Index(cx, cz)];
        if (y <= NoGround + 1f || !walkable[Index(cx, cz)]) return fallback;
        return y;
    }

    // ------------------------------------------------------------------ terén

    public void AddGroundTriangle(float ax, float ay, float az, float bx, float by, float bz, float cx, float cy, float cz)
    {
        float den = (bz - cz) * (ax - cx) + (cx - bx) * (az - cz);
        if (Math.Abs(den) < 1e-12f) return;

        int x0 = Math.Max(0, (int)Math.Ceiling((Math.Min(ax, Math.Min(bx, cx)) - OriginX) / CellSize - 0.5f));
        int x1 = Math.Min(Width - 1, (int)Math.Floor((Math.Max(ax, Math.Max(bx, cx)) - OriginX) / CellSize - 0.5f));
        int z0 = Math.Max(0, (int)Math.Ceiling((Math.Min(az, Math.Min(bz, cz)) - OriginZ) / CellSize - 0.5f));
        int z1 = Math.Min(Depth - 1, (int)Math.Floor((Math.Max(az, Math.Max(bz, cz)) - OriginZ) / CellSize - 0.5f));

        for (int iz = z0; iz <= z1; iz++)
        {
            float pz = CenterZ(iz);
            for (int ix = x0; ix <= x1; ix++)
            {
                float px = CenterX(ix);
                float w1 = ((bz - cz) * (px - cx) + (cx - bx) * (pz - cz)) / den;
                float w2 = ((cz - az) * (px - cx) + (ax - cx) * (pz - cz)) / den;
                float w3 = 1f - w1 - w2;
                if (w1 < -1e-4f || w2 < -1e-4f || w3 < -1e-4f) continue;

                float y = w1 * ay + w2 * by + w3 * cy;
                int i = Index(ix, iz);
                if (y > ground[i]) ground[i] = y;
            }
        }
    }

    public void AddGroundPoint(float x, float y, float z)
    {
        int cx = CellX(x), cz = CellZ(z);
        if (!InBounds(cx, cz)) return;
        int i = Index(cx, cz);
        if (y > ground[i]) ground[i] = y;
    }

    // Rovná plocha ostrova = najčastejšia výška terénu. Pochôdzne sú bunky +-tolerance okolo nej.
    public void FinishGround(float tolerance)
    {
        float min = float.MaxValue, max = float.MinValue;
        for (int i = 0; i < ground.Length; i++)
        {
            if (ground[i] <= NoGround + 1f) continue;
            if (ground[i] < min) min = ground[i];
            if (ground[i] > max) max = ground[i];
        }

        if (min > max)
        {
            TopY = 0f;
            return;
        }

        const float bin = 0.01f;
        int bins = Math.Max(1, (int)((max - min) / bin) + 1);
        var hist = new int[bins];
        for (int i = 0; i < ground.Length; i++)
            if (ground[i] > NoGround + 1f)
                hist[Math.Min(bins - 1, (int)((ground[i] - min) / bin))]++;

        int best = 0;
        for (int b = 1; b < bins; b++)
            if (hist[b] > hist[best]) best = b;
        TopY = min + (best + 0.5f) * bin;

        for (int i = 0; i < ground.Length; i++)
            walkable[i] = ground[i] > NoGround + 1f && Math.Abs(ground[i] - TopY) <= tolerance;

        // Diery (bunky, do ktorých nepadol stred žiadneho trojuholníka) doplníme podľa susedov.
        var fill = new List<int>();
        for (int z = 1; z < Depth - 1; z++)
            for (int x = 1; x < Width - 1; x++)
            {
                int i = Index(x, z);
                if (walkable[i] || ground[i] > NoGround + 1f) continue;
                int n = 0;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                        if ((dx != 0 || dz != 0) && walkable[Index(x + dx, z + dz)]) n++;
                if (n >= 5) fill.Add(i);
            }
        foreach (int i in fill)
        {
            walkable[i] = true;
            ground[i] = TopY;
        }
    }

    // Celý obdĺžnik pochôdzny (záložný režim, keď sa terén nedá prečítať).
    public void SetAllWalkable(float y)
    {
        TopY = y;
        for (int i = 0; i < ground.Length; i++)
        {
            ground[i] = y;
            walkable[i] = true;
        }
    }

    // ------------------------------------------------------------------ prekážky

    // Trojuholník prekážky blokuje bunky pod sebou, ak zasahuje do pásma [bandMin, bandMax] (zem až výška hosťa).
    public void AddObstacleTriangle(float ax, float ay, float az, float bx, float by, float bz, float cx, float cy, float cz,
                                    float bandMin, float bandMax)
    {
        float ymin = Math.Min(ay, Math.Min(by, cy));
        float ymax = Math.Max(ay, Math.Max(by, cy));
        if (ymax < bandMin || ymin > bandMax) return;

        float area = (bx - ax) * (cz - az) - (bz - az) * (cx - ax);
        float lab = Len(ax, az, bx, bz), lbc = Len(bx, bz, cx, cz), lca = Len(cx, cz, ax, az);
        float longest = Math.Max(lab, Math.Max(lbc, lca));

        // Zvislá stena (v pôdoryse úsečka) -> zablokujeme bunky pozdĺž hrán.
        if (longest < 1e-6f || Math.Abs(area) <= 1e-4f * longest)
        {
            MarkSegment(ax, az, bx, bz);
            MarkSegment(bx, bz, cx, cz);
            MarkSegment(cx, cz, ax, az);
            return;
        }

        int x0 = Math.Max(0, CellX(Math.Min(ax, Math.Min(bx, cx))));
        int x1 = Math.Min(Width - 1, CellX(Math.Max(ax, Math.Max(bx, cx))));
        int z0 = Math.Max(0, CellZ(Math.Min(az, Math.Min(bz, cz))));
        int z1 = Math.Min(Depth - 1, CellZ(Math.Max(az, Math.Max(bz, cz))));
        if (x1 < x0 || z1 < z0) return;

        float s = area > 0f ? 1f : -1f;
        // Bunka sa započíta, ak sa jej stred nachádza v trojuholníku rozšírenom o polovicu uhlopriečky bunky.
        float pad = CellSize * 0.71f;

        for (int iz = z0; iz <= z1; iz++)
        {
            float pz = CenterZ(iz);
            for (int ix = x0; ix <= x1; ix++)
            {
                float px = CenterX(ix);
                if (Edge(ax, az, bx, bz, px, pz) * s < -pad * lab) continue;
                if (Edge(bx, bz, cx, cz, px, pz) * s < -pad * lbc) continue;
                if (Edge(cx, cz, ax, az, px, pz) * s < -pad * lca) continue;
                blocked[Index(ix, iz)] = true;
            }
        }
    }

    // Zablokuje kruh (napr. kmeň stromu bez čitateľného modelu).
    public void AddObstacleCircle(float x, float z, float radius)
    {
        int r = (int)Math.Ceiling(radius / CellSize) + 1;
        int cx = CellX(x), cz = CellZ(z);
        for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                int nx = cx + dx, nz = cz + dz;
                if (!InBounds(nx, nz)) continue;
                float ddx = CenterX(nx) - x, ddz = CenterZ(nz) - z;
                if (ddx * ddx + ddz * ddz <= radius * radius) blocked[Index(nx, nz)] = true;
            }
    }

    void MarkSegment(float ax, float az, float bx, float bz)
    {
        float len = Len(ax, az, bx, bz);
        int steps = Math.Max(1, (int)Math.Ceiling(len / (CellSize * 0.5f)));
        for (int k = 0; k <= steps; k++)
        {
            float t = (float)k / steps;
            int cx = CellX(ax + (bx - ax) * t), cz = CellZ(az + (bz - az) * t);
            if (InBounds(cx, cz)) blocked[Index(cx, cz)] = true;
        }
    }

    static float Edge(float ax, float az, float bx, float bz, float px, float pz)
    {
        return (bx - ax) * (pz - az) - (bz - az) * (px - ax);
    }

    static float Len(float ax, float az, float bx, float bz)
    {
        float dx = bx - ax, dz = bz - az;
        return (float)Math.Sqrt(dx * dx + dz * dz);
    }

    // ------------------------------------------------------------------ chodníky

    // Cena kroku po chodníku oproti tráve (1). Menšia = hostia sa chodníka držia viac.
    public float PathCost = 0.3f;

    // Je bod na chodníku (vrátane rozšírenia medzi kamienkami)?
    public bool IsOnPath(float x, float z)
    {
        int cx = CellX(x), cz = CellZ(z);
        if (!InBounds(cx, cz)) return false;
        int i = Index(cx, cz);
        return Finished ? cost[i] < 1f : onPath[i];
    }

    // Vzdialenosť (m) k najbližšej voľnej bunke chodníka v okruhu maxRadius; inak nekonečno.
    public float PathDistance(float x, float z, float maxRadius)
    {
        if (!Finished) return float.PositiveInfinity;
        int cx = CellX(x), cz = CellZ(z);
        int r = (int)Math.Ceiling(maxRadius / CellSize);
        float best = float.PositiveInfinity;
        for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                int nx = cx + dx, nz = cz + dz;
                if (!InBounds(nx, nz)) continue;
                int i = Index(nx, nz);
                if (!free[i] || cost[i] >= 1f) continue;
                float ex = CenterX(nx) - x, ez = CenterZ(nz) - z;
                float d = (float)Math.Sqrt(ex * ex + ez * ez);
                if (d <= maxRadius && d < best) best = d;
            }
        return best;
    }

    // Pôdorys trojuholníka chodníka (kamienky) - bez ohľadu na výšku.
    public void AddPathTriangle(float ax, float az, float bx, float bz, float cx, float cz)
    {
        float area = (bx - ax) * (cz - az) - (bz - az) * (cx - ax);
        float lab = Len(ax, az, bx, bz), lbc = Len(bx, bz, cx, cz), lca = Len(cx, cz, ax, az);
        float longest = Math.Max(lab, Math.Max(lbc, lca));
        if (longest < 1e-6f || Math.Abs(area) <= 1e-4f * longest) return;

        int x0 = Math.Max(0, CellX(Math.Min(ax, Math.Min(bx, cx))));
        int x1 = Math.Min(Width - 1, CellX(Math.Max(ax, Math.Max(bx, cx))));
        int z0 = Math.Max(0, CellZ(Math.Min(az, Math.Min(bz, cz))));
        int z1 = Math.Min(Depth - 1, CellZ(Math.Max(az, Math.Max(bz, cz))));
        if (x1 < x0 || z1 < z0) return;

        float s = area > 0f ? 1f : -1f;
        float pad = CellSize * 0.71f;
        for (int iz = z0; iz <= z1; iz++)
        {
            float pz = CenterZ(iz);
            for (int ix = x0; ix <= x1; ix++)
            {
                float px = CenterX(ix);
                if (Edge(ax, az, bx, bz, px, pz) * s < -pad * lab) continue;
                if (Edge(bx, bz, cx, cz, px, pz) * s < -pad * lbc) continue;
                if (Edge(cx, cz, ax, az, px, pz) * s < -pad * lca) continue;
                onPath[Index(ix, iz)] = true;
            }
        }
    }

    // ------------------------------------------------------------------ dokončenie

    // Rezerva okolo prekážok (clearanceCells buniek), voľné bunky a súvislé oblasti.
    // pathGrowCells = o koľko buniek sa chodník rozšíri (vyplní medzery medzi kamienkami).
    public void Finish(int clearanceCells, int pathGrowCells = 2)
    {
        int n = Width * Depth;
        var grown = new bool[n];
        int r = Math.Max(0, clearanceCells);

        for (int z = 0; z < Depth; z++)
            for (int x = 0; x < Width; x++)
            {
                if (!blocked[Index(x, z)]) continue;
                for (int dz = -r; dz <= r; dz++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (dx * dx + dz * dz > r * r + r) continue;
                        int nx = x + dx, nz = z + dz;
                        if (InBounds(nx, nz)) grown[Index(nx, nz)] = true;
                    }
            }

        free = new bool[n];
        for (int i = 0; i < n; i++) free[i] = walkable[i] && !grown[i];

        // Cena buniek: chodník (rozšírený o pathGrowCells) je lacnejší ako tráva.
        cost = new float[n];
        int pr = Math.Max(0, pathGrowCells);
        var path = new bool[n];
        for (int z = 0; z < Depth; z++)
            for (int x = 0; x < Width; x++)
            {
                if (!onPath[Index(x, z)]) continue;
                for (int dz = -pr; dz <= pr; dz++)
                    for (int dx = -pr; dx <= pr; dx++)
                    {
                        if (dx * dx + dz * dz > pr * pr + pr) continue;
                        int nx = x + dx, nz = z + dz;
                        if (InBounds(nx, nz)) path[Index(nx, nz)] = true;
                    }
            }
        float pc = Math.Max(0.05f, Math.Min(1f, PathCost));
        minCost = pc;
        for (int i = 0; i < n; i++) cost[i] = path[i] ? pc : 1f;

        component = new int[n];
        for (int i = 0; i < n; i++) component[i] = -1;
        var queue = new Queue<int>();
        int id = 0;
        for (int start = 0; start < n; start++)
        {
            if (!free[start] || component[start] >= 0) continue;
            component[start] = id;
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                int c = queue.Dequeue();
                int cx = c % Width, cz = c / Width;
                TryVisit(cx + 1, cz, id, queue);
                TryVisit(cx - 1, cz, id, queue);
                TryVisit(cx, cz + 1, id, queue);
                TryVisit(cx, cz - 1, id, queue);
            }
            id++;
        }

        gScore = new float[n];
        parent = new int[n];
        stamp = new int[n];
        closedStamp = new int[n];
        Finished = true;
    }

    void TryVisit(int x, int z, int id, Queue<int> queue)
    {
        if (!InBounds(x, z)) return;
        int i = Index(x, z);
        if (!free[i] || component[i] >= 0) return;
        component[i] = id;
        queue.Enqueue(i);
    }

    // Najbližšia voľná bunka (v okruhu maxRadius metrov); requiredComponent < 0 = ľubovoľná oblasť.
    int NearestFree(float x, float z, float maxRadius, int requiredComponent)
    {
        int cx = CellX(x), cz = CellZ(z);
        int maxR = (int)Math.Ceiling(maxRadius / CellSize);
        int best = -1;
        float bestD = float.MaxValue;

        for (int r = 0; r <= maxR; r++)
        {
            for (int dz = -r; dz <= r; dz++)
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
                    int nx = cx + dx, nz = cz + dz;
                    if (!InBounds(nx, nz)) continue;
                    int i = Index(nx, nz);
                    if (!free[i]) continue;
                    if (requiredComponent >= 0 && component[i] != requiredComponent) continue;
                    float ddx = CenterX(nx) - x, ddz = CenterZ(nz) - z;
                    float d = ddx * ddx + ddz * ddz;
                    if (d < bestD) { bestD = d; best = i; }
                }

            // Na ďalšom prstenci už nemôže byť nič bližšie ako (r * CellSize)^2.
            if (best >= 0 && bestD <= (r * CellSize) * (r * CellSize)) break;
        }

        return best;
    }

    // Dá sa z bodu a dôjsť do bodu b?
    public bool Connected(float ax, float az, float bx, float bz, float snapRadius)
    {
        if (!Finished) return false;
        int b = NearestFree(bx, bz, snapRadius, -1);
        if (b < 0) return false;
        return NearestFree(ax, az, snapRadius, component[b]) >= 0;
    }

    // ------------------------------------------------------------------ hľadanie cesty

    float[] gScore;
    int[] parent;
    int[] stamp;
    int[] closedStamp;
    int search;

    static readonly int[] DX = { 1, -1, 0, 0, 1, 1, -1, -1 };
    static readonly int[] DZ = { 0, 0, 1, -1, 1, -1, 1, -1 };
    const float Diag = 1.41421356f;

    bool Passable(int x, int z) { return InBounds(x, z) && free[Index(x, z)]; }

    // Krok do suseda k (0..7) - diagonálne len vtedy, keď sú voľné obe priľahlé bunky (žiadne rezanie rohov).
    bool CanStep(int x, int z, int k)
    {
        int nx = x + DX[k], nz = z + DZ[k];
        if (!Passable(nx, nz)) return false;
        if (k >= 4 && (!Passable(x + DX[k], z) || !Passable(x, z + DZ[k]))) return false;
        return true;
    }

    void NewSearch()
    {
        search++;
        if (search == int.MaxValue)
        {
            Array.Clear(stamp, 0, stamp.Length);
            Array.Clear(closedStamp, 0, closedStamp.Length);
            search = 1;
        }
    }

    // Cesta z (sx,sz) do (tx,tz). Do result sa zapíšu body v rovine XZ vrátane štartu aj cieľa.
    // snapRadius = ako ďaleko môže byť štart/cieľ od voľnej bunky (dvere sú pri stene, kde je rezerva).
    public bool FindPath(float sx, float sz, float tx, float tz, float snapRadius, List<Point> result)
    {
        result.Clear();
        if (!Finished) return false;

        int goal = NearestFree(tx, tz, snapRadius, -1);
        if (goal < 0) return false;
        int start = NearestFree(sx, sz, snapRadius, component[goal]);
        if (start < 0) return false;

        var cells = new List<int>();
        if (start == goal)
        {
            cells.Add(start);
        }
        else
        {
            NewSearch();
            int gx = goal % Width, gz = goal / Width;
            var open = new MinHeap();
            stamp[start] = search;
            gScore[start] = 0f;
            parent[start] = -1;
            open.Push(start, Heuristic(start % Width, start / Width, gx, gz) * minCost);

            bool found = false;
            while (open.Count > 0)
            {
                int c = open.Pop();
                if (closedStamp[c] == search) continue;
                closedStamp[c] = search;
                if (c == goal) { found = true; break; }

                int cx = c % Width, cz = c / Width;
                for (int k = 0; k < 8; k++)
                {
                    if (!CanStep(cx, cz, k)) continue;
                    int nx = cx + DX[k], nz = cz + DZ[k];
                    int ni = Index(nx, nz);
                    if (closedStamp[ni] == search) continue;
                    float g = gScore[c] + StepCost(c, ni, k);
                    if (stamp[ni] != search || g < gScore[ni])
                    {
                        stamp[ni] = search;
                        gScore[ni] = g;
                        parent[ni] = c;
                        open.Push(ni, g + Heuristic(nx, nz, gx, gz) * minCost);
                    }
                }
            }

            if (!found) return false;

            for (int c = goal; c >= 0; c = parent[c])
            {
                cells.Add(c);
                if (c == start) break;
            }
            cells.Reverse();
        }

        // Cena cesty po jednotlivé bunky (na vyrovnanie).
        var acc = new float[cells.Count];
        for (int i = 1; i < cells.Count; i++)
        {
            int a = cells[i - 1], b = cells[i];
            bool diag = a % Width != b % Width && a / Width != b / Width;
            acc[i] = acc[i - 1] + 0.5f * (cost[a] + cost[b]) * (diag ? Diag : 1f);
        }

        // Vyrovnanie: z každého bodu ideme rovno k najvzdialenejšiemu bodu, na ktorý je voľný výhľad
        // a priama čiara nie je "drahšia" (neodbočí z chodníka do trávy).
        var smooth = new List<int> { cells[0] };
        int at = 0;
        while (at < cells.Count - 1)
        {
            int next = cells.Count - 1;
            while (next > at + 1 &&
                   (!LineFree(cells[at], cells[next]) || LineCost(cells[at], cells[next]) > (acc[next] - acc[at]) * 1.03f + 0.3f))
                next--;
            smooth.Add(cells[next]);
            at = next;
        }

        result.Add(new Point(sx, sz));
        for (int i = 0; i < smooth.Count; i++)
        {
            int c = smooth[i];
            var p = new Point(CenterX(c % Width), CenterZ(c / Width));
            // Prvá/posledná bunka splýva so štartom/cieľom, ak sú hneď vedľa (ušetrí to cik-cak pri dverách).
            if (i == 0 && smooth.Count > 1 && LineFreeFrom(sx, sz, smooth[1])) continue;
            if (i == smooth.Count - 1 && smooth.Count > 1 && LineFreeFrom(tx, tz, smooth[smooth.Count - 2])) continue;
            result.Add(p);
        }
        result.Add(new Point(tx, tz));
        return true;
    }

    // "Vzdialenosti" z bodu (sx,sz) do viacerých cieľov po mriežke (metre, chodník sa počíta lacnejšie - PathCost);
    // nedosiahnuteľný cieľ = float.PositiveInfinity.
    public float[] Distances(float sx, float sz, IList<Point> targets, float snapRadius)
    {
        var result = new float[targets.Count];
        for (int i = 0; i < result.Length; i++) result[i] = float.PositiveInfinity;
        if (!Finished || targets.Count == 0) return result;

        int start = NearestFree(sx, sz, snapRadius, -1);
        if (start < 0) return result;
        int comp = component[start];

        var goals = new Dictionary<int, List<int>>();
        for (int i = 0; i < targets.Count; i++)
        {
            int g = NearestFree(targets[i].X, targets[i].Z, snapRadius, comp);
            if (g < 0) continue;
            List<int> list;
            if (!goals.TryGetValue(g, out list)) goals[g] = list = new List<int>();
            list.Add(i);
        }
        if (goals.Count == 0) return result;

        NewSearch();
        var open = new MinHeap();
        stamp[start] = search;
        gScore[start] = 0f;
        open.Push(start, 0f);
        int left = goals.Count;

        while (open.Count > 0 && left > 0)
        {
            int c = open.Pop();
            if (closedStamp[c] == search) continue;
            closedStamp[c] = search;

            List<int> hit;
            if (goals.TryGetValue(c, out hit))
            {
                foreach (int i in hit)
                {
                    float ex = targets[i].X - CenterX(c % Width), ez = targets[i].Z - CenterZ(c / Width);
                    result[i] = gScore[c] * CellSize + (float)Math.Sqrt(ex * ex + ez * ez);
                }
                left--;
            }

            int cx = c % Width, cz = c / Width;
            for (int k = 0; k < 8; k++)
            {
                if (!CanStep(cx, cz, k)) continue;
                int ni = Index(cx + DX[k], cz + DZ[k]);
                if (closedStamp[ni] == search) continue;
                float g = gScore[c] + StepCost(c, ni, k);
                if (stamp[ni] != search || g < gScore[ni])
                {
                    stamp[ni] = search;
                    gScore[ni] = g;
                    open.Push(ni, g);
                }
            }
        }

        return result;
    }

    float minCost = 1f;

    float StepCost(int from, int to, int k)
    {
        return 0.5f * (cost[from] + cost[to]) * (k >= 4 ? Diag : 1f);
    }

    // Cena priamej čiary medzi bunkami (v jednotkách buniek, ako gScore).
    float LineCost(int a, int b)
    {
        float ax = CenterX(a % Width), az = CenterZ(a / Width), bx = CenterX(b % Width), bz = CenterZ(b / Width);
        float len = Len(ax, az, bx, bz) / CellSize;
        int steps = Math.Max(1, (int)Math.Ceiling(len * 2f));
        float sum = 0f;
        for (int k = 0; k < steps; k++)
        {
            float t = (k + 0.5f) / steps;
            int cx = CellX(ax + (bx - ax) * t), cz = CellZ(az + (bz - az) * t);
            sum += InBounds(cx, cz) ? cost[Index(cx, cz)] : 1f;
        }
        return sum / steps * len;
    }

    static float Heuristic(int x, int z, int gx, int gz)
    {
        int dx = Math.Abs(x - gx), dz = Math.Abs(z - gz);
        return (dx + dz) + (Diag - 2f) * Math.Min(dx, dz);
    }

    bool LineFree(int a, int b)
    {
        return LineFreeXZ(CenterX(a % Width), CenterZ(a / Width), CenterX(b % Width), CenterZ(b / Width));
    }

    bool LineFreeFrom(float x, float z, int b)
    {
        return LineFreeXZ(x, z, CenterX(b % Width), CenterZ(b / Width));
    }

    // Voľný výhľad: úsečka (rozšírená o šírku hosťa = 1/2 bunky do strán) prechádza len voľnými bunkami.
    bool LineFreeXZ(float ax, float az, float bx, float bz)
    {
        float len = Len(ax, az, bx, bz);
        int steps = Math.Max(1, (int)Math.Ceiling(len / (CellSize * 0.25f)));
        float nx = 0f, nz = 0f;
        if (len > 1e-6f)
        {
            nx = -(bz - az) / len * CellSize * 0.45f;
            nz = (bx - ax) / len * CellSize * 0.45f;
        }

        for (int k = 0; k <= steps; k++)
        {
            float t = (float)k / steps;
            float x = ax + (bx - ax) * t, z = az + (bz - az) * t;
            if (!Passable(CellX(x), CellZ(z))) return false;
            if (!Passable(CellX(x + nx), CellZ(z + nz))) return false;
            if (!Passable(CellX(x - nx), CellZ(z - nz))) return false;
        }
        return true;
    }

    // Jednoduchá binárna halda (Unity nemá PriorityQueue).
    sealed class MinHeap
    {
        int[] items = new int[256];
        float[] keys = new float[256];
        public int Count { get; private set; }

        public void Push(int item, float key)
        {
            if (Count == items.Length)
            {
                Array.Resize(ref items, Count * 2);
                Array.Resize(ref keys, Count * 2);
            }
            int i = Count++;
            while (i > 0)
            {
                int p = (i - 1) / 2;
                if (keys[p] <= key) break;
                items[i] = items[p];
                keys[i] = keys[p];
                i = p;
            }
            items[i] = item;
            keys[i] = key;
        }

        public int Pop()
        {
            int top = items[0];
            Count--;
            if (Count > 0)
            {
                int item = items[Count];
                float key = keys[Count];
                int i = 0;
                while (true)
                {
                    int l = i * 2 + 1;
                    if (l >= Count) break;
                    int r = l + 1;
                    int m = r < Count && keys[r] < keys[l] ? r : l;
                    if (keys[m] >= key) break;
                    items[i] = items[m];
                    keys[i] = keys[m];
                    i = m;
                }
                items[i] = item;
                keys[i] = key;
            }
            return top;
        }
    }
}

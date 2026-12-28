using UnityEngine;
using System.Collections.Generic;

// Cidade procedural 8x8 cruzamentos (ruas a cada 84 m, ~588 m de lado) +
// circuito desencontrado de 8 checkpoints que forca curvas o tempo todo.
// Obstaculos estrategicos caem sobre a rota otima de cada trecho.
public class Station { public Vector3 ParkPos; public Vector3 PumpPos; public Vector3 EntrancePos; public string Name; }
public class NoParkZone { public Vector3 Center; public Vector3 Size; }
public class ChicaneZone { public Vector3 Center; public Vector3 Dir; public float Length; }

public static class City
{
    public const int N = 8;
    public const float Spacing = 84f;
    public static readonly float[] Coords = { -294f, -210f, -126f, -42f, 42f, 126f, 210f, 294f };
    public static readonly float[] BlockCenters = { -252f, -168f, -84f, 0f, 84f, 168f, 252f };
    public const float RoadW = 13f;
    public const float WorldHalf = 336f;
    public static Vector3 StartPos = new Vector3(-294f, 0f, -252f);
    public static Vector3 FinishPos = new Vector3(294f, 0f, -294f);
    // Circuito desencontrado: nenhum trecho longo em linha reta ate o proximo CP
    // (exceto onde um obstaculo estrategico quebra a reta no meio).
    public static readonly Vector3[] Checkpoints = {
        new Vector3(-294f, 0f, 294f),  // CP1 noroeste
        new Vector3(294f, 0f, 210f),   // CP2 leste-norte
        new Vector3(-210f, 0f, 126f),  // CP3 volta p/ oeste
        new Vector3(210f, 0f, 42f),    // CP4
        new Vector3(-294f, 0f, -42f),  // CP5 oeste-centro
        new Vector3(126f, 0f, -126f),  // CP6
        new Vector3(-210f, 0f, -210f), // CP7 sudoeste interno
        new Vector3(42f, 0f, -294f),   // CP8 sul, antes da chegada
    };
    public static HashSet<string> Blocked = new HashSet<string>();
    public static List<Station> Stations = new List<Station>();
    public static List<NoParkZone> NoPark = new List<NoParkZone>();
    public static List<string> EventNames = new List<string>();
    public static List<string> EventSlots = new List<string>(); // onde cada obstaculo caiu (trecho/aresta)
    public static List<ChicaneZone> Chicanes = new List<ChicaneZone>();
    public static float RouteLengthNoEvents; // rota otima sem bloqueios (p/ medir o desvio)
    public static Renderer[] StartLightR = new Renderer[3];
    // [no][aproximacao 0=norte 1=sul 2=leste 3=oeste] -> luzes [verde,amarelo,vermelho]
    static Renderer[][][] lightR;
    static Renderer[] cpBeacons = new Renderer[Checkpoints.Length];
    static List<Transform> clouds = new List<Transform>();
    static List<Transform> jets = new List<Transform>();
    static int lastPhase = -1;
    public static Transform Root;

    public static int NodeId(int i, int j) { return j * N + i; }
    public static Vector3 NodePos(int id) { return new Vector3(Coords[id % N], 0f, Coords[id / N]); }
    public static int NearestNode(Vector3 p)
    {
        int bi = 0, bj = 0; float bd = 1e9f;
        for (int i = 0; i < N; i++) for (int j = 0; j < N; j++)
        { float d = (NodePos(NodeId(i, j)) - p).sqrMagnitude; if (d < bd) { bd = d; bi = i; bj = j; } }
        return NodeId(bi, bj);
    }
    static string EdgeKey(int a, int b) { return a < b ? a + "-" + b : b + "-" + a; }
    public static bool EdgeBlocked(int a, int b) { return Blocked.Contains(EdgeKey(a, b)); }

    // Dijkstra no grafo de ruas (respeita ruas bloqueadas). jitter>0 varia rotas dos bots.
    public static List<Vector3> Route(Vector3 from, Vector3 to, float jitter = 0f, System.Random rnd = null)
    {
        int start = NearestNode(from), goal = NearestNode(to);
        var dist = new float[N * N]; var prev = new int[N * N]; var done = new bool[N * N];
        for (int i = 0; i < N * N; i++) { dist[i] = 1e9f; prev[i] = -1; }
        dist[start] = 0f;
        for (int iter = 0; iter < N * N; iter++)
        {
            int u = -1; float best = 1e9f;
            for (int i = 0; i < N * N; i++) if (!done[i] && dist[i] < best) { best = dist[i]; u = i; }
            if (u < 0 || u == goal) break;
            done[u] = true;
            int ux = u % N, uz = u / N;
            int[] dx = { 1, -1, 0, 0 }, dz = { 0, 0, 1, -1 };
            for (int k = 0; k < 4; k++)
            {
                int vx = ux + dx[k], vz = uz + dz[k];
                if (vx < 0 || vx > N - 1 || vz < 0 || vz > N - 1) continue;
                int v = NodeId(vx, vz);
                if (EdgeBlocked(u, v)) continue;
                float w = Spacing + (jitter > 0 && rnd != null ? (float)rnd.NextDouble() * jitter : 0f);
                if (dist[u] + w < dist[v]) { dist[v] = dist[u] + w; prev[v] = u; }
            }
        }
        var path = new List<Vector3>();
        if (prev[goal] < 0 && goal != start) { path.Add(to); return path; }
        var ids = new List<int>(); int cur = goal;
        while (cur >= 0) { ids.Add(cur); if (cur == start) break; cur = prev[cur]; }
        ids.Reverse();
        foreach (int id in ids) path.Add(NodePos(id));
        if (Vector3.Distance(path[path.Count - 1], to) > 1f) path.Add(to);
        // Remove primeiro no se ele for um desvio p/ tras (ex.: largada entre cruzamentos)
        while (path.Count > 2 &&
               Vector3.Distance(from, path[0]) + Vector3.Distance(path[0], path[1]) >
               Vector3.Distance(from, path[1]) + Spacing * 0.6f)
            path.RemoveAt(0);
        return path;
    }
    public static float RouteLength(List<Vector3> p, Vector3 from)
    {
        float L = 0f; Vector3 c = from;
        foreach (var v in p) { L += Vector3.Distance(c, v); c = v; }
        return L;
    }
    // Rota completa do circuito (largada -> CP1..CP7 -> chegada) pelo GPS.
    public static float SuggestedRouteLength()
    {
        float total = 0f; Vector3 from = StartPos;
        foreach (var cp in Checkpoints) { total += RouteLength(Route(from, cp), from); from = cp; }
        total += RouteLength(Route(from, FinishPos), from);
        return total;
    }
    // Distancia Manhattan do checkpoint idx ate a chegada (passando pelos demais).
    public static float RemainingFromCheckpoint(int idx)
    {
        float total = 0f; Vector3 from = idx < Checkpoints.Length ? Checkpoints[idx] : FinishPos;
        for (int i = idx + 1; i < Checkpoints.Length; i++)
        { total += Manhattan(from, Checkpoints[i]); from = Checkpoints[i]; }
        total += Manhattan(from, FinishPos);
        return total;
    }
    public static float Manhattan(Vector3 a, Vector3 b)
    { return Mathf.Abs(a.x - b.x) + Mathf.Abs(a.z - b.z); }

    // ---------- Semaforos ----------
    // Aproximacoes: 0 = viajando p/ norte, 1 = sul, 2 = leste, 3 = oeste.
    public static readonly Vector3[] ApproachDir = {
        new Vector3(0, 0, 1), new Vector3(0, 0, -1), new Vector3(1, 0, 0), new Vector3(-1, 0, 0) };
    public const float StopLineDist = RoadW / 2f + 2.2f; // linha de parada antes da faixa
    public const float LightCycle = 10f;
    public static Vector3 RightOf(Vector3 dir) { return Vector3.Cross(Vector3.up, dir); }
    public static int LightState(int node, bool northSouth) // 0 verde 1 amarelo 2 vermelho
    {
        float t = (Time.time + (node % N) * 2.1f + (node / N) * 3.3f) % LightCycle;
        if (northSouth) return t < 4.2f ? 0 : t < 4.9f ? 1 : 2;
        return (t >= 5.4f && t < 9.2f) ? 0 : (t >= 9.2f && t < 9.9f) ? 1 : 2;
    }
    public static int LightStateForApproach(int node, int approach)
    { return LightState(node, approach < 2); }
    public static int LightCycleIndex() { return (int)(Time.time / LightCycle); }

    // O carro cruzou a LINHA DE PARADA entrando no cruzamento pela aproximacao dele?
    // So conta: avancando (speed>1.5), alinhado com a aproximacao, dentro da largura
    // da rua, cruzando o plano da linha de fora p/ dentro. Virar dentro do cruzamento,
    // sair dele, re ou sinal que fecha com o carro dentro NAO geram cruzamento novo.
    public static bool CrossedStopLine(Vector3 prev, Vector3 pos, Vector3 forward, float speed,
        out int node, out int approach)
    {
        node = -1; approach = -1;
        if (speed < 1.5f) return false;
        int n = NearestNode((prev + pos) * 0.5f);
        Vector3 np = NodePos(n);
        if (Vector3.Distance(pos, np) > 30f) return false;
        for (int a = 0; a < 4; a++)
        {
            Vector3 dir = ApproachDir[a];
            if (Vector3.Dot(forward, dir) < 0.7f) continue;
            Vector3 stopCenter = np - dir * StopLineDist;
            float sPrev = Vector3.Dot(prev - stopCenter, dir);
            float sPos = Vector3.Dot(pos - stopCenter, dir);
            if (sPrev >= 0f || sPos < 0f) continue;
            float lateral = Vector3.Dot(pos - np, RightOf(dir));
            if (Mathf.Abs(lateral) > RoadW / 2f + 1.5f) continue;
            node = n; approach = a;
            return true;
        }
        return false;
    }
    // Proximo semaforo da SUA aproximacao (p/ HUD e bonus de parada).
    public static bool ApproachAhead(Vector3 pos, Vector3 forward, float maxDist,
        out int node, out int approach, out float distToLine)
    {
        node = -1; approach = -1; distToLine = 1e9f;
        for (int n = 0; n < N * N; n++)
        {
            Vector3 np = NodePos(n);
            if (Vector3.Distance(pos, np) > maxDist + StopLineDist + 4f) continue;
            for (int a = 0; a < 4; a++)
            {
                Vector3 dir = ApproachDir[a];
                if (Vector3.Dot(forward, dir) < 0.7f) continue;
                Vector3 stopCenter = np - dir * StopLineDist;
                float s = Vector3.Dot(pos - stopCenter, dir); // negativo = antes da linha
                if (s > -1.5f || s < -maxDist) continue;
                float lateral = Vector3.Dot(pos - np, RightOf(dir));
                if (Mathf.Abs(lateral) > RoadW / 2f + 1.5f) continue;
                if (-s < distToLine) { distToLine = -s; node = n; approach = a; }
            }
        }
        return node >= 0;
    }
    public static int SpeedLimitAt(Vector3 p)
    {
        // Avenidas 60: horizontais z=-210/-42/126 e verticais x=-294 (largada) e x=42.
        foreach (float c in new[] { -210f, -42f, 126f })
            if (Mathf.Abs(p.z - c) < RoadW / 2f + 2f) return 60;
        if (Mathf.Abs(p.x + 294f) < RoadW / 2f + 2f || Mathf.Abs(p.x - 42f) < RoadW / 2f + 2f) return 60;
        return 40;
    }

    static Material RoadMat()
    {
        var tex = new Texture2D(128, 128);
        for (int y = 0; y < 128; y++) for (int x = 0; x < 128; x++)
        {
            Color c = new Color(0.23f, 0.23f, 0.26f);
            if (x < 4 || x > 123) c = new Color(0.9f, 0.9f, 0.85f);
            if (x >= 61 && x <= 66 && y < 64) c = new Color(0.95f, 0.8f, 0.25f);
            if ((x + y) % 17 == 0) c *= 0.92f;
            tex.SetPixel(x, y, c);
        }
        tex.Apply(); tex.wrapMode = TextureWrapMode.Repeat;
        var m = U.BaseMat(); m.mainTexture = tex;
        m.mainTextureScale = new Vector2(1f, 30f); m.SetFloat("_Glossiness", 0.05f);
        return m;
    }
    static Material ZebraMat()
    {
        var tex = new Texture2D(128, 32);
        for (int y = 0; y < 32; y++) for (int x = 0; x < 128; x++)
            tex.SetPixel(x, y, (x % 32 < 18) ? new Color(0.95f, 0.95f, 0.92f) : new Color(0.23f, 0.23f, 0.26f));
        tex.Apply();
        var m = U.BaseMat(); m.mainTexture = tex; m.SetFloat("_Glossiness", 0.05f);
        return m;
    }

    public static void Build()
    {
        Root = new GameObject("Cidade").transform;
        Blocked.Clear(); Stations.Clear(); NoPark.Clear(); EventNames.Clear(); EventSlots.Clear(); Chicanes.Clear();
        clouds.Clear(); jets.Clear(); lastPhase = -1;
        lightR = new Renderer[N * N][][];
        var rnd = new System.Random(7);

        RenderSettings.fog = true; RenderSettings.fogColor = new Color(0.75f, 0.85f, 0.95f);
        RenderSettings.fogMode = FogMode.Linear; RenderSettings.fogStartDistance = 300f; RenderSettings.fogEndDistance = 1050f;
        RenderSettings.ambientLight = new Color(0.78f, 0.8f, 0.84f);
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        QualitySettings.shadowDistance = 150f;
        var sun = new GameObject("Sol").AddComponent<Light>();
        sun.type = LightType.Directional; sun.intensity = 1.25f; sun.color = new Color(1f, 0.93f, 0.8f);
        sun.shadows = LightShadows.Soft; sun.shadowStrength = 0.45f; sun.transform.rotation = Quaternion.Euler(52f, -38f, 0f);

        U.Box(Root, "Grama", new Vector3(0, -0.55f, 0), new Vector3(1500, 1, 1500), new Color(0.32f, 0.56f, 0.3f)); // colisor = chao dos carros
        for (int i = 0; i < 14; i++)
        {
            float a = i / 14f * Mathf.PI * 2f;
            var hill = U.Sph(Root, "Colina", new Vector3(Mathf.Cos(a) * 580f, -10f, Mathf.Sin(a) * 580f), 95f + (i % 3) * 28f, new Color(0.3f, 0.55f, 0.35f));
            hill.transform.localScale = new Vector3(hill.transform.localScale.x, 40f, hill.transform.localScale.z);
            hill.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        for (int i = 0; i < 14; i++)
        {
            var cl = new GameObject("Nuvem").transform; cl.SetParent(Root, false);
            cl.position = new Vector3(rnd.Next(-480, 480), 95 + rnd.Next(0, 30), rnd.Next(-480, 480));
            for (int k = 0; k < 4; k++)
            {
                var puff = U.Sph(cl, "p", new Vector3(k * 8f - 12f, rnd.Next(-1, 2), rnd.Next(-3, 3)), 6f + rnd.Next(0, 5), new Color(1f, 1f, 1f));
                puff.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            clouds.Add(cl);
        }

        // Ruas (comprimento cobrindo a grade + margem)
        var roadMat = RoadMat(); var zebra = ZebraMat();
        float roadLen = (Coords[N - 1] - Coords[0] + 36f) / 10f;
        foreach (float c in Coords)
        {
            var ns = GameObject.CreatePrimitive(PrimitiveType.Plane); ns.name = "RuaNS";
            ns.transform.SetParent(Root, false); ns.transform.position = new Vector3(c, 0.02f, 0);
            ns.transform.localScale = new Vector3(RoadW / 10f, 1f, roadLen);
            ns.GetComponent<Renderer>().sharedMaterial = roadMat;
            Object.Destroy(ns.GetComponent<Collider>());
            var ew = GameObject.CreatePrimitive(PrimitiveType.Plane); ew.name = "RuaEW";
            ew.transform.SetParent(Root, false); ew.transform.position = new Vector3(0, 0.03f, c);
            ew.transform.rotation = Quaternion.Euler(0, 90, 0);
            ew.transform.localScale = new Vector3(RoadW / 10f, 1f, roadLen);
            ew.GetComponent<Renderer>().sharedMaterial = roadMat;
            Object.Destroy(ew.GetComponent<Collider>());
        }
        // Faixas de pedestre + 4 semaforos por cruzamento
        for (int i = 0; i < N; i++) for (int j = 0; j < N; j++)
        {
            Vector3 n = NodePos(NodeId(i, j));
            for (int k = 0; k < 4; k++)
            {
                var p = GameObject.CreatePrimitive(PrimitiveType.Plane); p.name = "Faixa";
                p.transform.SetParent(Root, false);
                float off = RoadW / 2f + 1.6f;
                Vector3 pos = n + (k == 0 ? new Vector3(0, 0, off) : k == 1 ? new Vector3(0, 0, -off) : k == 2 ? new Vector3(off, 0, 0) : new Vector3(-off, 0, 0));
                p.transform.position = pos + Vector3.up * 0.045f;
                p.transform.rotation = Quaternion.Euler(0, k < 2 ? 0 : 90, 0);
                p.transform.localScale = new Vector3(RoadW / 10f, 1f, 0.32f);
                p.GetComponent<Renderer>().sharedMaterial = zebra;
                p.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                Object.Destroy(p.GetComponent<Collider>());
            }
            BuildTrafficLights(n, NodeId(i, j));
        }

        // Quarteiroes 7x7
        Color[] palette = { new Color(0.95f,0.75f,0.55f), new Color(0.65f,0.8f,0.95f), new Color(0.95f,0.65f,0.6f),
            new Color(0.75f,0.9f,0.7f), new Color(0.9f,0.85f,0.6f), new Color(0.8f,0.7f,0.95f), new Color(0.95f,0.9f,0.85f) };
        // Postos espalhados ao longo do circuito (entrada pela rua ao sul do quarteirao)
        int[,] stationBlocks = { {1,5}, {5,5}, {2,3}, {5,2}, {1,1}, {4,0} };
        for (int bx = 0; bx < 7; bx++) for (int bz = 0; bz < 7; bz++)
        {
            Vector3 center = new Vector3(BlockCenters[bx], 0, BlockCenters[bz]);
            U.Box(Root, "Calcada", center + Vector3.up * 0.09f, new Vector3(71, 0.18f, 71), new Color(0.58f, 0.58f, 0.56f), false);
            bool isStation = false;
            for (int s = 0; s < stationBlocks.GetLength(0); s++)
                if (stationBlocks[s, 0] == bx && stationBlocks[s, 1] == bz) isStation = true;
            if (isStation) { BuildStation(center, Stations.Count); continue; }
            if (bx == 6 && bz == 6) { BuildHillPark(center); continue; }
            for (int qx = 0; qx < 2; qx++) for (int qz = 0; qz < 2; qz++)
            {
                float h = 11f + rnd.Next(0, 26);
                Vector3 bp = center + new Vector3(qx == 0 ? -17.5f : 17.5f, h / 2f, qz == 0 ? -17.5f : 17.5f);
                var b = U.Box(Root, "Predio", bp, new Vector3(27f, h, 27f), Color.white);
                b.GetComponent<Renderer>().sharedMaterial = U.FacadeMat(palette[rnd.Next(palette.Length)]);
                U.Box(Root, "Telhado", bp + Vector3.up * (h / 2f + 0.35f), new Vector3(28.2f, 0.7f, 28.2f), new Color(0.45f, 0.32f, 0.28f), false);
            }
            Tree(center + new Vector3(-32, 0, -32)); Tree(center + new Vector3(32, 0, 32));
        }
        // Postes de luz e placas de limite
        foreach (float c in Coords)
        {
            for (float t = -252f; t <= 252f; t += 56f)
            {
                Lamp(new Vector3(c + RoadW / 2f + 1f, 0, t));
                Lamp(new Vector3(t, 0, c - RoadW / 2f - 1f));
            }
            int vLim = (c == -294f || c == 42f) ? 60 : 40;
            int hLim = (c == -210f || c == -42f || c == 126f) ? 60 : 40;
            SpeedSign(new Vector3(c + RoadW / 2f + 1.2f, 0, -252f), vLim, 180f);
            SpeedSign(new Vector3(c - RoadW / 2f - 1.2f, 0, 252f), vLim, 0f);
            SpeedSign(new Vector3(-252f, 0, c - RoadW / 2f - 1.2f), hLim, 90f);
            SpeedSign(new Vector3(252f, 0, c + RoadW / 2f + 1.2f), hLim, 270f);
        }
        // Entorno da cidade
        for (float t = -308f; t <= 308f; t += 35f)
        {
            Tree(new Vector3(-330f, 0, t)); Tree(new Vector3(330f, 0, t + 17f));
            Tree(new Vector3(t, 0, -330f)); Tree(new Vector3(t + 17f, 0, 330f));
        }
        for (int i = 0; i < 14; i++)
        {
            float t = -280f + i * 43f;
            var h1 = U.Box(Root, "Casa", new Vector3(-362f, 3.5f, t), new Vector3(12f, 7f, 14f), Color.white);
            h1.GetComponent<Renderer>().sharedMaterial = U.FacadeMat(palette[i % palette.Length]);
            U.Box(Root, "TelhadoCasa", new Vector3(-362f, 7.4f, t), new Vector3(13f, 0.8f, 15f), new Color(0.6f, 0.3f, 0.22f), false);
            var h2 = U.Box(Root, "Casa", new Vector3(t, 3.5f, -362f), new Vector3(14f, 7f, 12f), Color.white);
            h2.GetComponent<Renderer>().sharedMaterial = U.FacadeMat(palette[(i + 3) % palette.Length]);
            U.Box(Root, "TelhadoCasa", new Vector3(t, 7.4f, -362f), new Vector3(15f, 0.8f, 13f), new Color(0.6f, 0.3f, 0.22f), false);
        }
        BuildStartFinish();
        BuildCheckpointArches();
        BuildNoParkZones();
        BuildEvents(new System.Random(System.DateTime.Now.Millisecond + 13));
    }

    static void Tree(Vector3 p)
    {
        U.Cyl(Root, "Tronco", p + Vector3.up * 1.1f, 0.22f, 2.2f, new Color(0.45f, 0.3f, 0.18f));
        U.Sph(Root, "Copa", p + Vector3.up * 3.4f, 1.7f, new Color(0.22f, 0.55f, 0.25f));
        U.Sph(Root, "Copa2", p + new Vector3(0.9f, 2.7f, 0.4f), 1.15f, new Color(0.3f, 0.65f, 0.3f));
    }
    static void Lamp(Vector3 p)
    {
        var post = U.Cyl(Root, "Poste", p + Vector3.up * 3f, 0.12f, 6f, new Color(0.3f, 0.32f, 0.36f), false);
        post.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var bulb = U.Sph(Root, "Luz", p + Vector3.up * 6.1f, 0.32f, new Color(1f, 0.9f, 0.6f), 0.9f);
        bulb.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }
    static void SpeedSign(Vector3 p, int limit, float yaw)
    {
        var g = new GameObject("Placa" + limit); g.transform.SetParent(Root, false);
        g.transform.position = p; g.transform.rotation = Quaternion.Euler(0, yaw, 0);
        U.Cyl(g.transform, "Poste", Vector3.up * 1.4f, 0.07f, 2.8f, new Color(0.5f, 0.5f, 0.52f), false);
        var ring = U.Cyl(g.transform, "Anel", new Vector3(0, 3.1f, 0.01f), 0.85f, 0.06f, new Color(0.85f, 0.15f, 0.15f), false);
        ring.transform.rotation = Quaternion.Euler(90, 0, 0);
        var disc = U.Cyl(g.transform, "Disco", new Vector3(0, 3.1f, -0.02f), 0.68f, 0.06f, Color.white, false);
        disc.transform.rotation = Quaternion.Euler(90, 0, 0);
        U.Text(g.transform, limit.ToString(), new Vector3(0, 3.1f, -0.1f), 0.09f, Color.black, Quaternion.Euler(0, 180, 0));
    }

    // Materiais compartilhados das luzes (on/off por cor) p/ nao explodir draw calls.
    static Material[,] lightMats; // [cor][0=apagada 1=acesa]
    static Material LightMat(int colorIdx, bool on)
    {
        if (lightMats == null)
        {
            Color[] cols = { new Color(0.2f, 0.95f, 0.3f), new Color(1f, 0.78f, 0.1f), new Color(1f, 0.16f, 0.16f) };
            lightMats = new Material[3, 2];
            for (int i = 0; i < 3; i++)
            {
                lightMats[i, 0] = U.UniqueMat(cols[i] * 0.22f);
                var m = U.UniqueMat(cols[i]);
                m.SetColor("_EmissionColor", cols[i] * 1.6f);
                lightMats[i, 1] = m;
            }
        }
        return lightMats[colorIdx, on ? 1 : 0];
    }
    static Renderer[] LightPole(Vector3 p, float yaw)
    {
        var g = new GameObject("Semaforo"); g.transform.SetParent(Root, false);
        g.transform.position = p; g.transform.rotation = Quaternion.Euler(0, yaw, 0);
        var lp = U.Cyl(g.transform, "Poste", Vector3.up * 2.2f, 0.1f, 4.4f, new Color(0.2f, 0.2f, 0.22f), false);
        lp.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var lb = U.Box(g.transform, "Caixa", new Vector3(0, 4.6f, 0), new Vector3(0.55f, 1.5f, 0.4f), new Color(0.12f, 0.12f, 0.14f), false);
        lb.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var r = new Renderer[3];
        for (int i = 0; i < 3; i++)
        {
            var s = U.Sph(g.transform, "Luz" + i, new Vector3(0, 5.05f - i * 0.45f, -0.24f), 0.17f, Color.white);
            s.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            s.GetComponent<Renderer>().sharedMaterial = LightMat(i, false);
            r[i] = s.GetComponent<Renderer>();
        }
        return r; // [verde, amarelo, vermelho], luzes na face -Z local
    }
    // 4 postes: um por aproximacao, lado direito de quem chega, antes da faixa,
    // face das luzes virada para o motorista que se aproxima.
    static void BuildTrafficLights(Vector3 n, int node)
    {
        lightR[node] = new Renderer[4][];
        float[] yaws = { 0f, 180f, 90f, 270f }; // norte, sul, leste, oeste
        for (int a = 0; a < 4; a++)
        {
            Vector3 dir = ApproachDir[a];
            Vector3 pos = n - dir * StopLineDist + RightOf(dir) * (RoadW / 2f + 1.8f);
            lightR[node][a] = LightPole(pos, yaws[a]);
        }
    }
    static void SetLight(Renderer[] r, int state)
    {
        for (int i = 0; i < 3; i++) r[i].sharedMaterial = LightMat(i, i == state);
    }
    public static void SetStartSignal(int state) // 0 verde 1 amarelo 2 vermelho
    {
        int[] order = { 2, 1, 0 };
        for (int i = 0; i < 3; i++)
        {
            if (StartLightR[i] == null) continue;
            StartLightR[i].sharedMaterial = LightMat(order[i], order[i] == state);
        }
    }
    // state: 0 futuro (azul), 1 proximo (verde forte), 2 ja passou (cinza)
    public static void SetCheckpointState(int idx, int state)
    {
        if (idx < 0 || idx >= cpBeacons.Length || cpBeacons[idx] == null) return;
        Color c = state == 1 ? new Color(0.25f, 1f, 0.4f) : state == 2 ? new Color(0.45f, 0.45f, 0.48f) : new Color(0.25f, 0.55f, 1f);
        var m = cpBeacons[idx].sharedMaterial;
        m.color = c; m.SetColor("_EmissionColor", c * (state == 1 ? 1.5f : 0.55f));
    }

    static void BuildStation(Vector3 center, int idx)
    {
        var g = new GameObject("Posto"); g.transform.SetParent(Root, false); g.transform.position = center;
        U.Box(g.transform, "Patio", Vector3.up * 0.12f, new Vector3(66, 0.24f, 66), new Color(0.62f, 0.63f, 0.66f), false);
        var loja = U.Box(g.transform, "LojaPosto", new Vector3(0, 2.6f, 20f), new Vector3(30, 5.2f, 9), Color.white);
        loja.GetComponent<Renderer>().sharedMaterial = U.FacadeMat(new Color(0.95f, 0.6f, 0.3f));
        U.Box(g.transform, "Letreiro", new Vector3(0, 5.7f, 15.3f), new Vector3(22, 1.5f, 0.4f), new Color(0.9f, 0.25f, 0.15f), false, 0.4f);
        U.Text(g.transform, "POSTO GASOLINA", new Vector3(0, 5.7f, 15.0f), 0.13f, Color.white, Quaternion.Euler(0, 180, 0));
        U.Box(g.transform, "Cobertura", new Vector3(0, 5.6f, -6f), new Vector3(26, 0.5f, 16), new Color(0.92f, 0.92f, 0.94f), false);
        U.Box(g.transform, "FaixaCob", new Vector3(0, 5.2f, -14.1f), new Vector3(26, 0.7f, 0.3f), new Color(0.9f, 0.25f, 0.15f), false, 0.3f);
        foreach (float px in new[] { -12f, 12f }) foreach (float pz in new[] { -13f, 1f })
            U.Cyl(g.transform, "Pilar", new Vector3(px, 2.8f, pz), 0.3f, 5.6f, new Color(0.85f, 0.85f, 0.88f));
        Vector3 pumpLocal = new Vector3(3.4f, 0, -6f);
        foreach (float px in new[] { -3.4f, 3.4f })
        {
            U.Box(g.transform, "Bomba", new Vector3(px, 0.85f, -6f), new Vector3(0.9f, 1.7f, 0.6f), new Color(0.9f, 0.3f, 0.15f));
            U.Box(g.transform, "Tela", new Vector3(px, 1.25f, -6.35f), new Vector3(0.6f, 0.45f, 0.08f), new Color(0.6f, 0.9f, 1f), false, 0.8f);
        }
        Vector3 parkLocal = new Vector3(0, 0, -6f);
        for (int i = 0; i < 4; i++)
        {
            bool horiz = i < 2;
            U.Box(g.transform, "VagaLinha", parkLocal + new Vector3(horiz ? 0 : (i == 2 ? -2.8f : 2.8f), 0.26f, horiz ? (i == 0 ? -3.6f : 3.6f) : 0),
                horiz ? new Vector3(5.8f, 0.04f, 0.35f) : new Vector3(0.35f, 0.04f, 7.4f), new Color(1f, 0.85f, 0.2f), false, 0.25f);
        }
        // Totem alto no canto sudoeste (visivel da rua de entrada)
        U.Cyl(g.transform, "Totem", new Vector3(-26f, 5f, -26f), 0.24f, 10f, new Color(0.4f, 0.4f, 0.44f), false);
        U.Box(g.transform, "TotemPlaca", new Vector3(-26f, 10.6f, -26f), new Vector3(7f, 3f, 0.4f), new Color(0.9f, 0.25f, 0.15f), false, 0.45f);
        U.Text(g.transform, "POSTO", new Vector3(-26f, 10.6f, -26.35f), 0.19f, Color.white, Quaternion.Euler(0, 180, 0));
        U.Text(g.transform, "POSTO", new Vector3(-26f, 10.6f, -25.65f), 0.19f, Color.white, Quaternion.identity);
        Stations.Add(new Station
        {
            ParkPos = center + parkLocal,
            PumpPos = center + pumpLocal,
            EntrancePos = new Vector3(center.x, 0f, center.z - Spacing / 2f),
            Name = "Posto " + (idx + 1)
        });
    }

    static void BuildHillPark(Vector3 center)
    {
        U.Box(Root, "Plato", center + new Vector3(8f, 1.5f, 0), new Vector3(42, 3f, 58), new Color(0.38f, 0.66f, 0.34f));
        var ramp = U.Box(Root, "Rampa", center + new Vector3(-21f, 1.35f, 0), new Vector3(17f, 0.5f, 11f), new Color(0.55f, 0.56f, 0.6f));
        ramp.transform.rotation = Quaternion.Euler(0, 0, -11f);
        U.Text(Root, "PARQUE DA COLINA", center + new Vector3(8f, 4.4f, -29.4f), 0.12f, new Color(0.15f, 0.4f, 0.18f), Quaternion.Euler(0, 180, 0));
        Tree(center + new Vector3(0, 3f, -18)); Tree(center + new Vector3(20, 3f, 14)); Tree(center + new Vector3(2, 3f, 20));
        U.Box(Root, "Mirante", center + new Vector3(24f, 3.6f, 0), new Vector3(5, 1.2f, 16), new Color(0.8f, 0.72f, 0.6f));
    }

    // Arco discreto e 100% atravessavel: postes finos nos cantos da calcada
    // (deslocados p/ tras do centro) e NENHUM colisor em parte alguma.
    static void Arch(Vector3 pos, float yaw, string label, Color color, bool checker, bool big = false)
    {
        var g = new GameObject("Arco_" + label); g.transform.SetParent(Root, false);
        g.transform.position = pos; g.transform.rotation = Quaternion.Euler(0, yaw, 0);
        float half = RoadW / 2f + 2.0f;          // 8,5 m: fora da pista, na calcada
        float back = big ? 0f : -8.5f;           // checkpoint: postes nos cantos do cruzamento
        float h = big ? 6.2f : 5.0f;
        foreach (float px in new[] { -half, half })
        {
            var post = U.Cyl(g.transform, "PosteArco", new Vector3(px, h / 2f, back), big ? 0.26f : 0.15f, h, color, false);
            post.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            U.Sph(g.transform, "BolaArco", new Vector3(px, h + 0.25f, back), big ? 0.34f : 0.24f, color, 0.35f);
        }
        float bw = half * 2f + 0.6f;
        U.Box(g.transform, "Banner", new Vector3(0, h - 0.45f, back),
            new Vector3(bw, big ? 1.25f : 0.85f, 0.35f), color, false, 0.2f);
        U.Text(g.transform, label, new Vector3(0, h - 0.45f, back - 0.28f), big ? 0.16f : 0.105f, Color.white, Quaternion.identity);
        U.Text(g.transform, label, new Vector3(0, h - 0.45f, back + 0.28f), big ? 0.16f : 0.105f, Color.white, Quaternion.Euler(0, 180, 0));
        if (checker)
            for (int i = 0; i < 8; i++)
                U.Box(g.transform, "Quad", new Vector3(-7f + i * 2f, h - 1.35f, back), new Vector3(2f, 0.5f, 0.4f), i % 2 == 0 ? Color.white : Color.black, false);
    }
    static void BuildStartFinish()
    {
        // Largada: portal + semaforo grande virado p/ a grade (sul)
        Vector3 archPos = StartPos + new Vector3(0, 0, 6f);
        Arch(archPos, 0f, "LARGADA", new Color(0.25f, 0.5f, 0.9f), false, true);
        var g = new GameObject("SinalLargada"); g.transform.SetParent(Root, false); g.transform.position = archPos;
        U.Box(g.transform, "CaixaSinal", new Vector3(0, 5.3f, 0), new Vector3(2.8f, 1.1f, 0.5f), new Color(0.12f, 0.12f, 0.14f), false);
        for (int i = 0; i < 3; i++)
        {
            var s = U.Sph(g.transform, "Sinal" + i, new Vector3(-0.85f + i * 0.85f, 5.3f, -0.32f), 0.35f, Color.white);
            s.GetComponent<Renderer>().sharedMaterial = LightMat(2 - i, false);
            StartLightR[i] = s.GetComponent<Renderer>();
        }
        CheckerLine(archPos + Vector3.up * 0.06f, false);
        // Chegada: abordagem vindo do oeste (arco virado p/ oeste)
        Arch(FinishPos, 90f, "CHEGADA", new Color(0.15f, 0.15f, 0.17f), true, true);
        CheckerLine(FinishPos + Vector3.up * 0.06f, true);
    }
    static void CheckerLine(Vector3 pos, bool alongZ)
    {
        for (int i = 0; i < 8; i++) for (int j = 0; j < 2; j++)
        {
            Vector3 off = alongZ
                ? new Vector3(-0.8f + j * 1.6f, 0, -5.6f + i * 1.6f)
                : new Vector3(-5.6f + i * 1.6f, 0, -0.8f + j * 1.6f);
            U.Box(Root, "QuadLinha", pos + off, new Vector3(1.6f, 0.04f, 1.6f),
                (i + j) % 2 == 0 ? Color.white : Color.black, false);
        }
    }
    static void BuildCheckpointArches()
    {
        // yaw = direcao de chegada ao checkpoint (banner virado p/ quem chega)
        float[] yaws = { 0f, 90f, 270f, 90f, 270f, 90f, 270f, 90f };
        for (int i = 0; i < Checkpoints.Length; i++)
        {
            Arch(Checkpoints[i], yaws[i], "CP " + (i + 1), new Color(0.2f, 0.45f, 0.85f), false);
            // Feixe de luz fino visivel de longe (azul futuro, verde proximo, cinza passou)
            var beam = U.Cyl(Root, "FeixeCP" + (i + 1), Checkpoints[i] + Vector3.up * 13f, 0.26f, 26f, Color.white, false);
            var m = U.UniqueMat(new Color(0.25f, 0.55f, 1f));
            m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", new Color(0.25f, 0.55f, 1f) * 0.55f);
            beam.GetComponent<Renderer>().sharedMaterial = m;
            beam.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            cpBeacons[i] = beam.GetComponent<Renderer>();
        }
    }

    static void BuildNoParkZones()
    {
        // {centro, tamanho} faixas vermelhas ao longo das ruas
        Vector3[,] spots = {
            { new Vector3(-286.4f,0,-84f), new Vector3(2.6f,0.06f,16f) },
            { new Vector3(-49.6f,0,84f), new Vector3(2.6f,0.06f,16f) },
            { new Vector3(84f,0,133.6f), new Vector3(16f,0.06f,2.6f) },
            { new Vector3(-168f,0,-49.6f), new Vector3(16f,0.06f,2.6f) },
            { new Vector3(133.6f,0,-168f), new Vector3(2.6f,0.06f,16f) },
            { new Vector3(0f,0,-286.4f), new Vector3(16f,0.06f,2.6f) },
            { new Vector3(217.6f,0,84f), new Vector3(2.6f,0.06f,16f) },
        };
        for (int i = 0; i < spots.GetLength(0); i++)
        {
            Vector3 s = spots[i, 0]; Vector3 size = spots[i, 1];
            U.Box(Root, "Proibido", s + Vector3.up * 0.07f, size, new Color(0.85f, 0.15f, 0.15f), false, 0.2f);
            bool vertical = size.z > size.x;
            var signPos = s + (vertical ? new Vector3(2.4f, 0, 0) : new Vector3(0, 0, 2.4f));
            U.Cyl(Root, "PosteProib", signPos + Vector3.up * 1.4f, 0.07f, 2.8f, new Color(0.5f, 0.5f, 0.52f), false);
            U.Box(Root, "PlacaProib", signPos + Vector3.up * 3.1f, new Vector3(2.6f, 1.15f, 0.12f), new Color(0.9f, 0.15f, 0.15f), false, 0.3f);
            U.Text(Root, "PROIBIDO\nESTACIONAR", signPos + new Vector3(0, 3.1f, -0.1f), 0.055f, Color.white, Quaternion.Euler(0, 180, 0));
            NoPark.Add(new NoParkZone { Center = s, Size = size });
        }
    }

    static void Cone(Vector3 p, bool solid = false)
    {
        U.Box(Root, "ConeBase", p + Vector3.up * 0.06f, new Vector3(0.55f, 0.12f, 0.55f), new Color(0.95f, 0.45f, 0.1f), false);
        U.Cyl(Root, "ConeObra", p + Vector3.up * 0.45f, 0.15f, 0.75f, new Color(0.95f, 0.45f, 0.1f), solid);
        U.Cyl(Root, "ConeFaixa", p + Vector3.up * 0.5f, 0.21f, 0.18f, Color.white, false);
    }
    static void Barrier(Vector3 mid, bool streetIsNS)
    {
        Vector3 size = streetIsNS ? new Vector3(RoadW, 1.1f, 1.2f) : new Vector3(1.2f, 1.1f, RoadW);
        U.Box(Root, "Barreira", mid + Vector3.up * 0.55f, size, new Color(0.95f, 0.55f, 0.1f), true, 0.15f);
        for (int i = -2; i <= 2; i++)
            Cone(mid + (streetIsNS ? new Vector3(i * 2.6f, 0, -2.4f) : new Vector3(-2.4f, 0, i * 2.6f)));
    }
    // Chicane de obra: cones alternando o lado bloqueado ao longo do trecho;
    // sobra sempre um vao de ~6 m p/ slalomar devagar (nao bloqueia a rua).
    static void BuildChicane(Vector3 mid, bool streetIsNS)
    {
        Vector3 dir = streetIsNS ? Vector3.forward : Vector3.right;
        Vector3 right = RightOf(dir);
        Chicanes.Add(new ChicaneZone { Center = mid, Dir = dir, Length = 44f });
        for (int row = 0; row < 5; row++)
        {
            float along = -18f + row * 9f;
            float side = row % 2 == 0 ? -1f : 1f; // lado bloqueado alterna
            for (int k = 0; k < 3; k++)
                Cone(mid + dir * along + right * side * (1.2f + k * 2.4f), true);
            // placa de obra no inicio da chicane
            if (row == 0)
            {
                Vector3 sp = mid + dir * (along - 5f) + right * (RoadW / 2f + 1.6f);
                U.Cyl(Root, "PosteObra", sp + Vector3.up * 1.4f, 0.07f, 2.8f, new Color(0.5f, 0.5f, 0.52f), false);
                U.Box(Root, "PlacaObra", sp + Vector3.up * 3.2f, new Vector3(3.4f, 1.2f, 0.12f), new Color(0.98f, 0.6f, 0.1f), false, 0.3f);
                U.Text(Root, "OBRA - REDUZA", sp + new Vector3(0, 3.2f, -0.12f), 0.07f, Color.black, Quaternion.Euler(0, 180, 0));
            }
        }
    }

    // Obstaculos ESTRATEGICOS: um por trecho do circuito, sobre a aresta do meio
    // da rota otima daquele trecho (com sorteio entre as arestas centrais).
    // Bloqueante forca desvio (GPS recalcula, bots tambem); chicane obriga a
    // reduzir e slalomar no meio da reta. Nunca em cima de CP/posto/largada e
    // nunca fecha o unico caminho (confere que o trecho continua alcancavel).
    static void BuildEvents(System.Random rnd)
    {
        RouteLengthNoEvents = SuggestedRouteLength();
        var legs = new List<Vector3> { StartPos };
        legs.AddRange(Checkpoints); legs.Add(FinishPos);
        string[] legNames = { "largada->CP1", "CP1->CP2", "CP2->CP3", "CP3->CP4",
                              "CP4->CP5", "CP5->CP6", "CP6->CP7", "CP7->CP8", "CP8->chegada" };
        // Tipos por trecho (embaralhados a cada corrida, chicane sempre presente 2x)
        var types = new List<string> { "interditada", "chicane", "manifestacao", "chicane",
                                       "bueiro", "acidente", "chicane", "interditada", "chicane" };
        for (int i = types.Count - 1; i > 0; i--)
        { int j = rnd.Next(i + 1); string t = types[i]; types[i] = types[j]; types[j] = t; }

        for (int leg = 0; leg < legs.Count - 1; leg++)
        {
            Vector3 from = legs[leg], to = legs[leg + 1];
            var path = Route(from, to); // rota otima atual (ja com bloqueios anteriores)
            // Arestas candidatas: miolo do trecho (fora das pontas = CP/largada/chegada)
            var cand = new List<int[]>();
            for (int k = 0; k + 1 < path.Count; k++)
            {
                int a = NearestNode(path[k]), b = NearestNode(path[k + 1]);
                if (a == b) continue;
                if (Vector3.Distance(NodePos(a), from) < 1f || Vector3.Distance(NodePos(b), to) < 1f) continue;
                if (k == 0 || k + 2 >= path.Count) continue; // nao encosta nas pontas
                if (EdgeBlocked(a, b)) continue;
                Vector3 mid = (NodePos(a) + NodePos(b)) / 2f;
                bool nearStation = false;
                foreach (var st in Stations)
                    if (Vector3.Distance(mid, st.EntrancePos) < 46f || Vector3.Distance(mid, st.ParkPos) < 52f)
                        nearStation = true;
                if (nearStation) continue;
                cand.Add(new[] { a, b });
            }
            if (cand.Count == 0) { EventSlots.Add(legNames[leg] + ": sem slot seguro"); continue; }
            // Prefere o meio da reta; sorteio entre as 3 arestas mais centrais.
            cand.Sort((x, y) =>
            {
                float mx = Vector3.Distance((NodePos(x[0]) + NodePos(x[1])) / 2f, (from + to) / 2f);
                float my = Vector3.Distance((NodePos(y[0]) + NodePos(y[1])) / 2f, (from + to) / 2f);
                return mx.CompareTo(my);
            });
            var pick = cand[rnd.Next(Mathf.Min(3, cand.Count))];
            int na = pick[0], nb = pick[1];
            string type = types[leg % types.Count];
            Vector3 midE = (NodePos(na) + NodePos(nb)) / 2f;
            bool streetIsNS = (na % N) == (nb % N);
            if (type != "chicane")
            {
                Blocked.Add(EdgeKey(na, nb));
                // Garante desvio: se o trecho ficar inalcancavel/longissimo, desfaz.
                float len = RouteLength(Route(from, to), from);
                if (len > Manhattan(from, to) + Spacing * 4f)
                {
                    Blocked.Remove(EdgeKey(na, nb));
                    type = "chicane"; // vira chicane no mesmo slot (nao bloqueia)
                }
            }
            EventSlots.Add(legNames[leg] + ": " + type + " na aresta " + na + "-" + nb +
                " em (" + Mathf.RoundToInt(midE.x) + "," + Mathf.RoundToInt(midE.z) + ")" +
                (type == "chicane" ? " (reduz/slalom)" : " (bloqueia, GPS desvia)"));
            if (type == "chicane")
            {
                BuildChicane(midE, streetIsNS);
                EventNames.Add("Obra com chicane de cones em " + legNames[leg]);
            }
            else if (type == "interditada")
            {
                Barrier(midE, streetIsNS);
                U.Text(Root, "RUA INTERDITADA", midE + new Vector3(0, 2.6f, 0), 0.14f, new Color(0.9f, 0.2f, 0.1f), Quaternion.Euler(0, 180, 0));
                U.Text(Root, "RUA INTERDITADA", midE + new Vector3(0, 2.6f, 0), 0.14f, new Color(0.9f, 0.2f, 0.1f), Quaternion.identity);
                EventNames.Add("Rua interditada em " + legNames[leg]);
            }
            else if (type == "manifestacao")
            {
                Barrier(midE, streetIsNS);
                for (int i = 0; i < 12; i++)
                {
                    Vector3 p = midE + new Vector3(rnd.Next(-6, 7), 0, rnd.Next(-6, 7));
                    Peds.BuildPerson(Root, p, new Color((float)rnd.NextDouble(), (float)rnd.NextDouble(), (float)rnd.NextDouble()),
                        new Color(0.25f, 0.25f, 0.4f), rnd.NextDouble() * 360.0);
                    U.Box(Root, "Cartaz", p + Vector3.up * 2.5f, new Vector3(1.1f, 0.8f, 0.06f), Color.white, false);
                }
                EventNames.Add("Manifestacao em " + legNames[leg]);
            }
            else if (type == "bueiro")
            {
                Barrier(midE, streetIsNS);
                U.Cyl(Root, "Bueiro", midE + Vector3.up * 0.15f, 0.9f, 0.3f, new Color(0.25f, 0.25f, 0.28f), false);
                var jet = U.Cyl(Root, "Jato", midE + Vector3.up * 3.5f, 0.55f, 7f, new Color(0.65f, 0.85f, 1f), false);
                jet.GetComponent<Renderer>().sharedMaterial = U.Mat(new Color(0.65f, 0.85f, 1f), 0.5f);
                jets.Add(jet.transform);
                for (int i = 0; i < 6; i++) U.Sph(Root, "Espuma", midE + new Vector3(rnd.Next(-2, 3), 0.3f, rnd.Next(-2, 3)), 0.7f, Color.white);
                EventNames.Add("Bueiro explodindo em " + legNames[leg]);
            }
            else // acidente de NPCs
            {
                Barrier(midE, streetIsNS);
                var c1 = Car.BuildCarVisual(Root, new Color(0.85f, 0.3f, 0.25f), false);
                c1.transform.position = midE + new Vector3(1.5f, 0, 1f); c1.transform.rotation = Quaternion.Euler(0, 38, 0);
                var c2 = Car.BuildCarVisual(Root, new Color(0.3f, 0.45f, 0.9f), false);
                c2.transform.position = midE + new Vector3(-1.8f, 0, -1.2f); c2.transform.rotation = Quaternion.Euler(0, -55, 0);
                EventNames.Add("Acidente entre NPCs em " + legNames[leg]);
            }
        }
    }

    public static void Tick()
    {
        int phase = (int)(Time.time * 2f);
        if (phase != lastPhase && lightR != null)
        {
            lastPhase = phase;
            for (int n = 0; n < N * N; n++)
            {
                if (lightR[n] == null) continue;
                int ns = LightState(n, true), ew = LightState(n, false);
                SetLight(lightR[n][0], ns); SetLight(lightR[n][1], ns);
                SetLight(lightR[n][2], ew); SetLight(lightR[n][3], ew);
            }
        }
        foreach (var c in clouds) { c.position += Vector3.right * Time.deltaTime * 1.4f; if (c.position.x > 560f) c.position = new Vector3(-560f, c.position.y, c.position.z); }
        foreach (var j in jets)
        {
            float s = 1f + Mathf.Sin(Time.time * 9f) * 0.18f;
            j.localScale = new Vector3(1.1f * s, 3.5f * (1f + Mathf.Sin(Time.time * 7f) * 0.12f), 1.1f * s);
        }
    }
}

using UnityEngine;
using System.Collections.Generic;

// Cidade procedural em grade 5x5 cruzamentos + grafo de ruas p/ GPS e bots.
public class Station { public Vector3 ParkPos; public Vector3 PumpPos; public string Name; }
public class NoParkZone { public Vector3 Center; public Vector3 Size; }

public static class City
{
    public static readonly float[] Coords = { -88f, -44f, 0f, 44f, 88f };
    public const float RoadW = 13f;
    public static Vector3 StartPos = new Vector3(-88f, 0f, -66f);
    public static Vector3 FinishPos = new Vector3(88f, 0f, 66f);
    public static HashSet<string> Blocked = new HashSet<string>();
    public static List<Station> Stations = new List<Station>();
    public static List<NoParkZone> NoPark = new List<NoParkZone>();
    public static List<string> EventNames = new List<string>();
    public static Renderer[] StartLightR = new Renderer[3]; // vermelho, amarelo, verde
    static List<Renderer[]> nsLights = new List<Renderer[]>(), ewLights = new List<Renderer[]>();
    static List<Transform> clouds = new List<Transform>();
    static List<Transform> jets = new List<Transform>();
    static int lastPhase = -1;
    public static Transform Root;

    public static int NodeId(int i, int j) { return j * 5 + i; }
    public static Vector3 NodePos(int id) { return new Vector3(Coords[id % 5], 0f, Coords[id / 5]); }
    public static int NearestNode(Vector3 p)
    {
        int bi = 0, bj = 0; float bd = 1e9f;
        for (int i = 0; i < 5; i++) for (int j = 0; j < 5; j++)
        { float d = (NodePos(NodeId(i, j)) - p).sqrMagnitude; if (d < bd) { bd = d; bi = i; bj = j; } }
        return NodeId(bi, bj);
    }
    static string EdgeKey(int a, int b) { return a < b ? a + "-" + b : b + "-" + a; }
    public static bool EdgeBlocked(int a, int b) { return Blocked.Contains(EdgeKey(a, b)); }

    // Dijkstra no grafo de ruas (respeita ruas bloqueadas). jitter>0 varia rotas dos bots.
    public static List<Vector3> Route(Vector3 from, Vector3 to, float jitter = 0f, System.Random rnd = null)
    {
        int start = NearestNode(from), goal = NearestNode(to);
        var dist = new float[25]; var prev = new int[25]; var done = new bool[25];
        for (int i = 0; i < 25; i++) { dist[i] = 1e9f; prev[i] = -1; }
        dist[start] = 0f;
        for (int iter = 0; iter < 25; iter++)
        {
            int u = -1; float best = 1e9f;
            for (int i = 0; i < 25; i++) if (!done[i] && dist[i] < best) { best = dist[i]; u = i; }
            if (u < 0 || u == goal) break;
            done[u] = true;
            int ux = u % 5, uz = u / 5;
            int[] dx = { 1, -1, 0, 0 }, dz = { 0, 0, 1, -1 };
            for (int k = 0; k < 4; k++)
            {
                int vx = ux + dx[k], vz = uz + dz[k];
                if (vx < 0 || vx > 4 || vz < 0 || vz > 4) continue;
                int v = NodeId(vx, vz);
                if (EdgeBlocked(u, v)) continue;
                float w = 44f + (jitter > 0 && rnd != null ? (float)rnd.NextDouble() * jitter : 0f);
                if (dist[u] + w < dist[v]) { dist[v] = dist[u] + w; prev[v] = u; }
            }
        }
        var path = new List<Vector3>();
        if (prev[goal] < 0 && goal != start) { path.Add(to); return path; }
        var ids = new List<int>(); int cur = goal;
        while (cur >= 0) { ids.Add(cur); if (cur == start) break; cur = prev[cur]; }
        ids.Reverse();
        foreach (int id in ids) path.Add(NodePos(id));
        path.Add(to);
        return path;
    }
    public static float RouteLength(List<Vector3> p, Vector3 from)
    {
        float L = 0f; Vector3 c = from;
        foreach (var v in p) { L += Vector3.Distance(c, v); c = v; }
        return L;
    }

    // Semaforos: ciclo de 16s, defasado por cruzamento.
    public static int LightState(int node, bool northSouth) // 0 verde 1 amarelo 2 vermelho
    {
        float t = (Time.time + (node % 5) * 2.3f + (node / 5) * 3.7f) % 16f;
        if (northSouth) return t < 6f ? 0 : t < 7f ? 1 : 2;
        return (t >= 8f && t < 14f) ? 0 : (t >= 14f && t < 15f) ? 1 : 2;
    }
    public static int SpeedLimitAt(Vector3 p)
    {
        // Avenidas centrais (x=0 ou z=0) = 60; demais ruas = 40.
        if (Mathf.Abs(p.x) < RoadW / 2 + 2f || Mathf.Abs(p.z) < RoadW / 2 + 2f) return 60;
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
        m.mainTextureScale = new Vector2(1f, 18f); m.SetFloat("_Glossiness", 0.05f);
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
        Blocked.Clear(); Stations.Clear(); NoPark.Clear(); EventNames.Clear();
        nsLights.Clear(); ewLights.Clear(); clouds.Clear(); jets.Clear(); lastPhase = -1;
        var rnd = new System.Random(7);

        // Ceu, sol, neblina leve
        RenderSettings.fog = true; RenderSettings.fogColor = new Color(0.75f, 0.85f, 0.95f);
        RenderSettings.fogMode = FogMode.Linear; RenderSettings.fogStartDistance = 160f; RenderSettings.fogEndDistance = 420f;
        RenderSettings.ambientLight = new Color(0.78f, 0.8f, 0.84f);
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        var sun = new GameObject("Sol").AddComponent<Light>();
        sun.type = LightType.Directional; sun.intensity = 1.25f; sun.color = new Color(1f, 0.93f, 0.8f);
        sun.shadows = LightShadows.Soft; sun.shadowStrength = 0.45f; sun.transform.rotation = Quaternion.Euler(52f, -38f, 0f);

        // Chao / grama e colinas ao fundo
        U.Box(Root, "Grama", new Vector3(0, -0.55f, 0), new Vector3(520, 1, 520), new Color(0.32f, 0.56f, 0.3f));
        for (int i = 0; i < 14; i++)
        {
            float a = i / 14f * Mathf.PI * 2f;
            var hill = U.Sph(Root, "Colina", new Vector3(Mathf.Cos(a) * 235f, -6f, Mathf.Sin(a) * 235f), 55f + (i % 3) * 18f, new Color(0.3f, 0.55f, 0.35f));
            hill.transform.localScale = new Vector3(hill.transform.localScale.x, 26f, hill.transform.localScale.z);
            hill.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        for (int i = 0; i < 12; i++)
        {
            var cl = new GameObject("Nuvem").transform; cl.SetParent(Root, false);
            cl.position = new Vector3(rnd.Next(-220, 220), 62 + rnd.Next(0, 22), rnd.Next(-220, 220));
            for (int k = 0; k < 4; k++)
            {
                var puff = U.Sph(cl, "p", new Vector3(k * 6f - 9f, rnd.Next(-1, 2), rnd.Next(-3, 3)), 5f + rnd.Next(0, 4), new Color(1f, 1f, 1f));
                puff.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            clouds.Add(cl);
        }

        // Ruas
        var roadMat = RoadMat(); var zebra = ZebraMat();
        foreach (float c in Coords)
        {
            var ns = GameObject.CreatePrimitive(PrimitiveType.Plane); ns.name = "RuaNS";
            ns.transform.SetParent(Root, false); ns.transform.position = new Vector3(c, 0.02f, 0);
            ns.transform.localScale = new Vector3(RoadW / 10f, 1f, 23f);
            ns.GetComponent<Renderer>().sharedMaterial = roadMat;
            var ew = GameObject.CreatePrimitive(PrimitiveType.Plane); ew.name = "RuaEW";
            ew.transform.SetParent(Root, false); ew.transform.position = new Vector3(0, 0.03f, c);
            ew.transform.rotation = Quaternion.Euler(0, 90, 0);
            ew.transform.localScale = new Vector3(RoadW / 10f, 1f, 23f);
            ew.GetComponent<Renderer>().sharedMaterial = roadMat;
        }
        // Faixas de pedestre nos cruzamentos
        for (int i = 0; i < 5; i++) for (int j = 0; j < 5; j++)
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
                Object.Destroy(p.GetComponent<Collider>());
            }
            BuildTrafficLight(n, NodeId(i, j));
        }

        // Quarteiroes
        float[] bc = { -66f, -22f, 22f, 66f };
        Color[] palette = { new Color(0.95f,0.75f,0.55f), new Color(0.65f,0.8f,0.95f), new Color(0.95f,0.65f,0.6f),
            new Color(0.75f,0.9f,0.7f), new Color(0.9f,0.85f,0.6f), new Color(0.8f,0.7f,0.95f), new Color(0.95f,0.9f,0.85f) };
        for (int bx = 0; bx < 4; bx++) for (int bz = 0; bz < 4; bz++)
        {
            Vector3 center = new Vector3(bc[bx], 0, bc[bz]);
            U.Box(Root, "Calcada", center + Vector3.up * 0.09f, new Vector3(31, 0.18f, 31), new Color(0.78f, 0.78f, 0.75f));
            bool isStation = (bx == 1 && bz == 0) || (bx == 2 && bz == 1) || (bx == 1 && bz == 3);
            bool isHill = (bx == 3 && bz == 0);
            if (isStation) { BuildStation(center, Stations.Count); continue; }
            if (isHill) { BuildHillPark(center); continue; }
            for (int qx = 0; qx < 2; qx++) for (int qz = 0; qz < 2; qz++)
            {
                float h = 9f + rnd.Next(0, 22);
                Vector3 bp = center + new Vector3(qx == 0 ? -7.6f : 7.6f, h / 2f, qz == 0 ? -7.6f : 7.6f);
                var b = U.Box(Root, "Predio", bp, new Vector3(12.5f, h, 12.5f), Color.white);
                b.GetComponent<Renderer>().sharedMaterial = U.FacadeMat(palette[rnd.Next(palette.Length)]);
                U.Box(Root, "Telhado", bp + Vector3.up * (h / 2f + 0.3f), new Vector3(13.2f, 0.6f, 13.2f), new Color(0.45f, 0.32f, 0.28f), false);
                if (rnd.NextDouble() < 0.5)
                    U.Box(Root, "Loja", bp + new Vector3(0, -h / 2f + 1.1f, qz == 0 ? -6.6f : 6.6f), new Vector3(9f, 2.2f, 0.5f),
                        palette[rnd.Next(palette.Length)], false, 0.35f);
            }
            Tree(center + new Vector3(-14, 0, -14)); Tree(center + new Vector3(14, 0, 14));
            if (rnd.NextDouble() < 0.7) Tree(center + new Vector3(14, 0, -14));
        }
        // Arvores e postes nas avenidas, placas de limite
        foreach (float c in Coords)
        {
            for (float t = -99f; t <= 99f; t += 22f)
            {
                if (Mathf.Abs(t % 44f) < 9f) continue;
                Lamp(new Vector3(c + RoadW / 2f + 1f, 0, t));
                Lamp(new Vector3(t, 0, c - RoadW / 2f - 1f));
            }
            SpeedSign(new Vector3(c + RoadW / 2f + 1.2f, 0, -58f), c == 0 ? 60 : 40, 180f);
            SpeedSign(new Vector3(c - RoadW / 2f - 1.2f, 0, 58f), c == 0 ? 60 : 40, 0f);
            SpeedSign(new Vector3(-58f, 0, c - RoadW / 2f - 1.2f), c == 0 ? 60 : 40, 90f);
            SpeedSign(new Vector3(58f, 0, c + RoadW / 2f + 1.2f), c == 0 ? 60 : 40, 270f);
        }
        // Entorno: arvores e casinhas fora da grade (borda da cidade nao fica vazia)
        for (float t = -100f; t <= 100f; t += 16f)
        {
            Tree(new Vector3(-104f, 0, t)); Tree(new Vector3(104f, 0, t + 8f));
            Tree(new Vector3(t, 0, -104f)); Tree(new Vector3(t + 8f, 0, 104f));
        }
        for (int i = 0; i < 10; i++)
        {
            float t = -90f + i * 20f;
            var h1 = U.Box(Root, "Casa", new Vector3(-116f, 3f, t), new Vector3(10f, 6f, 12f), Color.white);
            h1.GetComponent<Renderer>().sharedMaterial = U.FacadeMat(palette[i % palette.Length]);
            U.Box(Root, "TelhadoCasa", new Vector3(-116f, 6.4f, t), new Vector3(11f, 0.8f, 13f), new Color(0.6f, 0.3f, 0.22f), false);
            var h2 = U.Box(Root, "Casa", new Vector3(t, 3f, -116f), new Vector3(12f, 6f, 10f), Color.white);
            h2.GetComponent<Renderer>().sharedMaterial = U.FacadeMat(palette[(i + 3) % palette.Length]);
            U.Box(Root, "TelhadoCasa", new Vector3(t, 6.4f, -116f), new Vector3(13f, 0.8f, 11f), new Color(0.6f, 0.3f, 0.22f), false);
        }
        BuildStartFinish();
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
        U.Cyl(Root, "Poste", p + Vector3.up * 3f, 0.12f, 6f, new Color(0.3f, 0.32f, 0.36f), false);
        U.Sph(Root, "Luz", p + Vector3.up * 6.1f, 0.32f, new Color(1f, 0.9f, 0.6f), 0.9f);
    }
    static void SpeedSign(Vector3 p, int limit, float yaw)
    {
        var g = new GameObject("Placa" + limit); g.transform.SetParent(Root, false);
        g.transform.position = p; g.transform.rotation = Quaternion.Euler(0, yaw, 0);
        U.Cyl(g.transform, "Poste", Vector3.up * 1.4f, 0.07f, 2.8f, new Color(0.5f, 0.5f, 0.52f), false);
        U.Cyl(g.transform, "Disco", Vector3.up * 3.1f, 0.85f, 0.08f, Color.white, false)
            .transform.rotation = Quaternion.Euler(90, 0, 0);
        var ring = U.Cyl(g.transform, "Anel", new Vector3(0, 3.1f, -0.01f), 0.85f, 0.06f, new Color(0.85f, 0.15f, 0.15f), false);
        ring.transform.rotation = Quaternion.Euler(90, 0, 0); ring.transform.localScale = new Vector3(1.75f, 0.03f, 1.75f);
        U.Cyl(g.transform, "Centro", new Vector3(0, 3.1f, -0.05f), 0.68f, 0.06f, Color.white, false)
            .transform.rotation = Quaternion.Euler(90, 0, 0);
        U.Text(g.transform, limit.ToString(), new Vector3(0, 3.1f, -0.12f), 0.09f, Color.black, Quaternion.Euler(0, 180, 0));
    }
    static Renderer[] LightPole(Vector3 p, float yaw)
    {
        var g = new GameObject("Semaforo"); g.transform.SetParent(Root, false);
        g.transform.position = p; g.transform.rotation = Quaternion.Euler(0, yaw, 0);
        U.Cyl(g.transform, "Poste", Vector3.up * 2.2f, 0.1f, 4.4f, new Color(0.2f, 0.2f, 0.22f), false);
        U.Box(g.transform, "Caixa", new Vector3(0, 4.6f, 0), new Vector3(0.55f, 1.5f, 0.4f), new Color(0.12f, 0.12f, 0.14f), false);
        var r = new Renderer[3];
        Color[] cols = { new Color(0.2f, 0.9f, 0.25f), new Color(1f, 0.75f, 0.1f), new Color(0.95f, 0.15f, 0.15f) };
        for (int i = 0; i < 3; i++)
        {
            var s = U.Sph(g.transform, "Luz" + i, new Vector3(0, 5.05f - i * 0.45f, -0.24f), 0.17f, cols[i]);
            var m = U.UniqueMat(cols[i] * 0.25f);
            s.GetComponent<Renderer>().sharedMaterial = m; r[i] = s.GetComponent<Renderer>();
        }
        return r; // [verde, amarelo, vermelho]
    }
    static void BuildTrafficLight(Vector3 n, int node)
    {
        float o = RoadW / 2f + 1.1f;
        nsLights.Add(LightPole(n + new Vector3(o, 0, -o), 180f));   // p/ quem vai p/ norte
        ewLights.Add(LightPole(n + new Vector3(-o, 0, -o), 90f));   // p/ quem vai p/ leste
    }
    static void SetLight(Renderer[] r, int state)
    {
        Color[] cols = { new Color(0.2f, 0.95f, 0.3f), new Color(1f, 0.78f, 0.1f), new Color(1f, 0.16f, 0.16f) };
        for (int i = 0; i < 3; i++)
        {
            bool on = i == state;
            r[i].sharedMaterial.color = cols[i] * (on ? 1f : 0.22f);
            r[i].sharedMaterial.SetColor("_EmissionColor", on ? cols[i] * 1.6f : Color.black);
        }
    }
    public static void SetStartSignal(int state) // 0 verde 1 amarelo 2 vermelho
    {
        Color[] cols = { new Color(0.2f, 0.95f, 0.3f), new Color(1f, 0.78f, 0.1f), new Color(1f, 0.16f, 0.16f) };
        int[] order = { 2, 1, 0 };
        for (int i = 0; i < 3; i++)
        {
            if (StartLightR[i] == null) continue;
            bool on = order[i] == state;
            StartLightR[i].sharedMaterial.color = cols[order[i]] * (on ? 1f : 0.22f);
            StartLightR[i].sharedMaterial.SetColor("_EmissionColor", on ? cols[order[i]] * 1.8f : Color.black);
        }
    }

    static void BuildStation(Vector3 center, int idx)
    {
        var g = new GameObject("Posto"); g.transform.SetParent(Root, false); g.transform.position = center;
        U.Box(g.transform, "Patio", Vector3.up * 0.12f, new Vector3(30, 0.24f, 30), new Color(0.62f, 0.63f, 0.66f));
        // loja
        var loja = U.Box(g.transform, "LojaPosto", new Vector3(0, 2.6f, 11f), new Vector3(18, 5.2f, 7), Color.white);
        loja.GetComponent<Renderer>().sharedMaterial = U.FacadeMat(new Color(0.95f, 0.6f, 0.3f));
        U.Box(g.transform, "Letreiro", new Vector3(0, 5.6f, 7.4f), new Vector3(14, 1.4f, 0.4f), new Color(0.9f, 0.25f, 0.15f), false, 0.4f);
        U.Text(g.transform, "POSTO GASOLINA", new Vector3(0, 5.6f, 7.1f), 0.11f, Color.white, Quaternion.Euler(0, 180, 0));
        // cobertura + bombas
        U.Box(g.transform, "Cobertura", new Vector3(0, 5.4f, -4f), new Vector3(20, 0.5f, 13), new Color(0.92f, 0.92f, 0.94f), false);
        U.Box(g.transform, "FaixaCob", new Vector3(0, 5.05f, -10.6f), new Vector3(20, 0.7f, 0.3f), new Color(0.9f, 0.25f, 0.15f), false, 0.3f);
        foreach (float px in new[] { -9f, 9f }) foreach (float pz in new[] { -9f, 1f })
            U.Cyl(g.transform, "Pilar", new Vector3(px, 2.7f, pz), 0.28f, 5.4f, new Color(0.85f, 0.85f, 0.88f));
        Vector3 pumpLocal = new Vector3(3.2f, 0, -4f);
        foreach (float px in new[] { -3.2f, 3.2f })
        {
            U.Box(g.transform, "Bomba", new Vector3(px, 0.85f, -4f), new Vector3(0.9f, 1.7f, 0.6f), new Color(0.9f, 0.3f, 0.15f));
            U.Box(g.transform, "Tela", new Vector3(px, 1.25f, -4.35f), new Vector3(0.6f, 0.45f, 0.08f), new Color(0.6f, 0.9f, 1f), false, 0.8f);
        }
        // vaga marcada p/ estacionar e abastecer
        Vector3 parkLocal = new Vector3(0, 0, -4f);
        for (int i = 0; i < 4; i++)
        {
            bool horiz = i < 2;
            U.Box(g.transform, "VagaLinha", parkLocal + new Vector3(horiz ? 0 : (i == 2 ? -2.6f : 2.6f), 0.26f, horiz ? (i == 0 ? -3.4f : 3.4f) : 0),
                horiz ? new Vector3(5.4f, 0.04f, 0.35f) : new Vector3(0.35f, 0.04f, 7f), new Color(1f, 0.85f, 0.2f), false, 0.25f);
        }
        // totem alto visivel de longe
        U.Cyl(g.transform, "Totem", new Vector3(-13f, 4.5f, -13f), 0.22f, 9f, new Color(0.4f, 0.4f, 0.44f), false);
        U.Box(g.transform, "TotemPlaca", new Vector3(-13f, 9.6f, -13f), new Vector3(5.5f, 2.6f, 0.4f), new Color(0.9f, 0.25f, 0.15f), false, 0.45f);
        U.Text(g.transform, "POSTO", new Vector3(-13f, 9.6f, -13.3f), 0.16f, Color.white, Quaternion.Euler(0, 180, 0));
        U.Text(g.transform, "POSTO", new Vector3(-13f, 9.6f, -12.7f), 0.16f, Color.white, Quaternion.identity);
        Stations.Add(new Station { ParkPos = center + parkLocal, PumpPos = center + pumpLocal, Name = "Posto " + (idx + 1) });
    }

    static void BuildHillPark(Vector3 center)
    {
        // Distrito elevado: plato gramado com rampa dirigivel (relevo sem quebrar bots).
        U.Box(Root, "Plato", center + new Vector3(4f, 1.5f, 0), new Vector3(22, 3f, 30), new Color(0.38f, 0.66f, 0.34f));
        var ramp = U.Box(Root, "Rampa", center + new Vector3(-11.5f, 1.35f, 0), new Vector3(11f, 0.5f, 9f), new Color(0.55f, 0.56f, 0.6f));
        ramp.transform.rotation = Quaternion.Euler(0, 0, -15f);
        U.Text(Root, "PARQUE DA COLINA", center + new Vector3(4f, 4.2f, -15.4f), 0.1f, new Color(0.15f, 0.4f, 0.18f), Quaternion.Euler(0, 180, 0));
        Tree(center + new Vector3(0, 3f, -10)); Tree(center + new Vector3(10, 3f, 8)); Tree(center + new Vector3(2, 3f, 11));
        U.Box(Root, "Mirante", center + new Vector3(11f, 3.6f, 0), new Vector3(4, 1.2f, 10), new Color(0.8f, 0.72f, 0.6f));
    }

    static void BuildStartFinish()
    {
        // Largada: portal + semaforo grande
        var g = new GameObject("Largada"); g.transform.SetParent(Root, false); g.transform.position = StartPos + new Vector3(0, 0, 6f);
        foreach (float px in new[] { -7.5f, 7.5f }) U.Cyl(g.transform, "Pilar", new Vector3(px, 3.5f, 0), 0.35f, 7f, new Color(0.25f, 0.5f, 0.9f));
        U.Box(g.transform, "Portal", Vector3.up * 7.2f, new Vector3(16.5f, 1.6f, 0.6f), new Color(0.25f, 0.5f, 0.9f), false, 0.25f);
        U.Text(g.transform, "LARGADA", new Vector3(0, 7.2f, -0.45f), 0.17f, Color.white, Quaternion.Euler(0, 180, 0));
        U.Box(g.transform, "CaixaSinal", new Vector3(0, 5.4f, 0), new Vector3(2.6f, 1.1f, 0.5f), new Color(0.12f, 0.12f, 0.14f), false);
        Color[] cols = { new Color(0.95f, 0.15f, 0.15f), new Color(1f, 0.78f, 0.1f), new Color(0.2f, 0.95f, 0.3f) };
        for (int i = 0; i < 3; i++)
        {
            var s = U.Sph(g.transform, "Sinal" + i, new Vector3(-0.8f + i * 0.8f, 5.4f, -0.32f), 0.34f, cols[i]);
            var m = U.UniqueMat(cols[i] * 0.25f);
            s.GetComponent<Renderer>().sharedMaterial = m; StartLightR[i] = s.GetComponent<Renderer>();
        }
        CheckerLine(StartPos + new Vector3(0, 0.06f, 6f));
        // Chegada: arco + bandeira quadriculada
        var f = new GameObject("Chegada"); f.transform.SetParent(Root, false); f.transform.position = FinishPos;
        foreach (float px in new[] { -7.5f, 7.5f }) U.Cyl(f.transform, "Pilar", new Vector3(px, 3.5f, 0), 0.35f, 7f, new Color(0.15f, 0.15f, 0.17f));
        U.Box(f.transform, "Arco", Vector3.up * 7.2f, new Vector3(16.5f, 1.7f, 0.6f), new Color(0.15f, 0.15f, 0.17f), false);
        U.Text(f.transform, "CHEGADA", new Vector3(0, 7.2f, -0.45f), 0.18f, Color.white, Quaternion.Euler(0, 180, 0));
        U.Text(f.transform, "CHEGADA", new Vector3(0, 7.2f, 0.45f), 0.18f, Color.white, Quaternion.identity);
        for (int i = 0; i < 8; i++)
            U.Box(f.transform, "Quad", new Vector3(-7f + i * 2f, 6.1f, 0), new Vector3(2f, 0.55f, 0.65f), i % 2 == 0 ? Color.white : Color.black, false);
        CheckerLine(FinishPos + Vector3.up * 0.06f);
    }
    static void CheckerLine(Vector3 pos)
    {
        for (int i = 0; i < 8; i++) for (int j = 0; j < 2; j++)
            U.Box(Root, "QuadLinha", pos + new Vector3(-5.6f + i * 1.6f, 0, -0.8f + j * 1.6f),
                new Vector3(1.6f, 0.04f, 1.6f), (i + j) % 2 == 0 ? Color.white : Color.black, false);
    }

    static void BuildNoParkZones()
    {
        Vector3[] spots = { new Vector3(7.6f, 0, -66f), new Vector3(-36.4f, 0, 22f), new Vector3(51.6f, 0, 66f), new Vector3(-66f, 0, -7.6f) };
        foreach (var s in spots)
        {
            bool vertical = Mathf.Abs(s.x % 44f) > 1f; // faixa ao longo da rua
            Vector3 size = vertical ? new Vector3(2.6f, 0.06f, 14f) : new Vector3(14f, 0.06f, 2.6f);
            U.Box(Root, "Proibido", s + Vector3.up * 0.07f, size, new Color(0.85f, 0.15f, 0.15f), false, 0.2f);
            var signPos = s + (vertical ? new Vector3(2.2f, 0, 0) : new Vector3(0, 0, 2.2f));
            U.Cyl(Root, "PosteProib", signPos + Vector3.up * 1.4f, 0.07f, 2.8f, new Color(0.5f, 0.5f, 0.52f), false);
            U.Box(Root, "PlacaProib", signPos + Vector3.up * 3.1f, new Vector3(2.4f, 1.1f, 0.12f), new Color(0.9f, 0.15f, 0.15f), false, 0.3f);
            U.Text(Root, "PROIBIDO\nESTACIONAR", signPos + new Vector3(0, 3.1f, -0.1f), 0.055f, Color.white, Quaternion.Euler(0, 180, 0));
            NoPark.Add(new NoParkZone { Center = s, Size = size });
        }
    }

    static void Cone(Vector3 p)
    {
        U.Box(Root, "ConeBase", p + Vector3.up * 0.06f, new Vector3(0.55f, 0.12f, 0.55f), new Color(0.95f, 0.45f, 0.1f), false);
        U.Cyl(Root, "Cone", p + Vector3.up * 0.45f, 0.2f, 0.75f, new Color(0.95f, 0.45f, 0.1f), false);
        U.Cyl(Root, "ConeFaixa", p + Vector3.up * 0.5f, 0.21f, 0.18f, Color.white, false);
    }
    static void Barrier(Vector3 mid, bool horizontal)
    {
        // Bloqueio fisico atravessando a rua
        Vector3 size = horizontal ? new Vector3(1.2f, 1.1f, RoadW) : new Vector3(RoadW, 1.1f, 1.2f);
        var b = U.Box(Root, "Barreira", mid + Vector3.up * 0.55f, size, new Color(0.95f, 0.55f, 0.1f));
        b.GetComponent<Renderer>().sharedMaterial = U.Mat(new Color(0.95f, 0.55f, 0.1f), 0.15f);
        for (int i = -2; i <= 2; i++)
            Cone(mid + (horizontal ? new Vector3(-2.2f, 0, i * 2.6f) : new Vector3(i * 2.6f, 0, -2.2f)));
    }

    static void BuildEvents(System.Random rnd)
    {
        // 2 eventos aleatorios por partida bloqueando trechos centrais (GPS recalcula).
        int[][] candEdges = { new[]{2,1,2,2}, new[]{1,2,2,2}, new[]{2,2,3,2}, new[]{3,1,3,2}, new[]{1,1,1,2}, new[]{2,3,3,3} };
        string[] types = { "interditada", "manifestacao", "bueiro", "acidente" };
        var usedEdges = new List<int>(); var usedTypes = new List<int>();
        for (int e = 0; e < 2; e++)
        {
            int ei, ti;
            do { ei = rnd.Next(candEdges.Length); } while (usedEdges.Contains(ei));
            do { ti = rnd.Next(types.Length); } while (usedTypes.Contains(ti));
            usedEdges.Add(ei); usedTypes.Add(ti);
            var ed = candEdges[ei];
            int a = NodeId(ed[0], ed[1]), b = NodeId(ed[2], ed[3]);
            Blocked.Add(EdgeKey(a, b));
            Vector3 mid = (NodePos(a) + NodePos(b)) / 2f;
            bool horiz = ed[0] == ed[2]; // rua norte-sul: barreira atravessa em X
            string type = types[ti];
            if (type == "interditada")
            {
                Barrier(mid, !horiz);
                U.Text(Root, "RUA INTERDITADA", mid + new Vector3(0, 2.4f, 0), 0.13f, new Color(0.9f, 0.2f, 0.1f), Quaternion.Euler(0, 180, 0));
                EventNames.Add("Rua interditada no caminho (desvie pelo GPS)");
            }
            else if (type == "manifestacao")
            {
                Barrier(mid, !horiz);
                for (int i = 0; i < 12; i++)
                {
                    Vector3 p = mid + new Vector3(rnd.Next(-5, 6), 0, rnd.Next(-5, 6));
                    Peds.BuildPerson(Root, p, new Color((float)rnd.NextDouble(), (float)rnd.NextDouble(), (float)rnd.NextDouble()),
                        new Color(0.25f, 0.25f, 0.4f), rnd.NextDouble() * 6.28);
                    U.Box(Root, "Cartaz", p + Vector3.up * 2.5f, new Vector3(1.1f, 0.8f, 0.06f), Color.white, false);
                }
                EventNames.Add("Manifestacao bloqueando uma rua");
            }
            else if (type == "bueiro")
            {
                Barrier(mid, !horiz);
                U.Cyl(Root, "Bueiro", mid + Vector3.up * 0.15f, 0.9f, 0.3f, new Color(0.25f, 0.25f, 0.28f), false);
                var jet = U.Cyl(Root, "Jato", mid + Vector3.up * 3.5f, 0.55f, 7f, new Color(0.65f, 0.85f, 1f), false);
                jet.GetComponent<Renderer>().sharedMaterial = U.Mat(new Color(0.65f, 0.85f, 1f), 0.5f);
                jets.Add(jet.transform);
                for (int i = 0; i < 6; i++) U.Sph(Root, "Espuma", mid + new Vector3(rnd.Next(-2, 3), 0.3f, rnd.Next(-2, 3)), 0.7f, Color.white);
                EventNames.Add("Bueiro explodindo com jato de agua");
            }
            else
            {
                Barrier(mid, !horiz);
                var c1 = Car.BuildCarVisual(Root, new Color(0.85f, 0.3f, 0.25f), false);
                c1.transform.position = mid + new Vector3(1.5f, 0, 1f); c1.transform.rotation = Quaternion.Euler(0, 38, 0);
                var c2 = Car.BuildCarVisual(Root, new Color(0.3f, 0.45f, 0.9f), false);
                c2.transform.position = mid + new Vector3(-1.8f, 0, -1.2f); c2.transform.rotation = Quaternion.Euler(0, -55, 0);
                EventNames.Add("Acidente entre NPCs bloqueando uma rua");
            }
        }
    }

    public static void Tick()
    {
        int phase = (int)(Time.time * 2f);
        if (phase != lastPhase)
        {
            lastPhase = phase;
            for (int n = 0; n < 25 && n < nsLights.Count; n++)
            {
                SetLight(nsLights[n], LightState(n, true));
                SetLight(ewLights[n], LightState(n, false));
            }
        }
        foreach (var c in clouds) { c.position += Vector3.right * Time.deltaTime * 1.2f; if (c.position.x > 260f) c.position = new Vector3(-260f, c.position.y, c.position.z); }
        foreach (var j in jets)
        {
            float s = 1f + Mathf.Sin(Time.time * 9f) * 0.18f;
            j.localScale = new Vector3(1.1f * s, 3.5f * (1f + Mathf.Sin(Time.time * 7f) * 0.12f), 1.1f * s);
        }
    }
}

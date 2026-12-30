using UnityEngine;
using System.Collections.Generic;
using UnityEngine.Rendering.PostProcessing;

// V6 - salto visual: materiais PBR (texturas geradas por codigo em
// Tools/textures), modelos 3D do Blender (Tools/blender) com fallback
// procedural, reflection probes e pos-processamento leve.
// Tudo nosso (sem assets/licencas externas). ArtCraft foi verificado pelo
// chat principal: apps alpha/GUI e geracao 3D paga por creditos -> nao usado.
public static class Visuals
{
    static Dictionary<string, Texture2D> texCache = new Dictionary<string, Texture2D>();
    static Dictionary<string, Material> matCache = new Dictionary<string, Material>();
    static Dictionary<string, GameObject> modelCache = new Dictionary<string, GameObject>();
    public static int ModelsLoaded, ModelsMissing;
    public static bool PostActive;
    public static string PostInfo = "nao inicializado";

    public static Texture2D Tex(string name)
    {
        Texture2D t;
        if (texCache.TryGetValue(name, out t)) return t;
        t = Resources.Load<Texture2D>("Textures/" + name);
        texCache[name] = t;
        return t;
    }

    // Material PBR a partir das texturas geradas: <name>_albedo/_normal/_ms.
    // Se a textura nao existir, cai p/ cor solida (nunca quebra).
    public static Material Pbr(string name, Color tint, Vector2 tiling, float glossiness = -1f, float metallic = -1f)
    {
        string k = name + "|" + tint.r + "," + tint.g + "," + tint.b + "|" + tiling.x + "," + tiling.y + "|" + glossiness + "|" + metallic;
        Material m;
        if (matCache.TryGetValue(k, out m)) return m;
        m = U.BaseMat();
        m.color = tint;
        var alb = Tex(name + "_albedo");
        if (alb != null)
        {
            m.mainTexture = alb;
            m.mainTextureScale = tiling;
        }
        var nor = Tex(name + "_normal");
        if (nor != null)
        {
            m.EnableKeyword("_NORMALMAP");
            m.SetTexture("_BumpMap", nor);
            m.SetTextureScale("_BumpMap", tiling);
            m.SetFloat("_BumpScale", 0.85f);
        }
        var ms = Tex(name + "_ms");
        if (ms != null)
        {
            m.EnableKeyword("_METALLICGLOSSMAP");
            m.SetTexture("_MetallicGlossMap", ms);
            m.SetTextureScale("_MetallicGlossMap", tiling);
            m.SetFloat("_Metallic", 1f);
            m.SetFloat("_Glossiness", 1f);
            m.SetFloat("_GlossMapScale", 1f);
        }
        if (glossiness >= 0f) m.SetFloat("_Glossiness", glossiness);
        if (metallic >= 0f) m.SetFloat("_Metallic", metallic);
        matCache[k] = m;
        return m;
    }

    // Fachada PBR por distrito (textura ja traz janelas/vidro; tint varia o tom).
    public static Material FacadePbr(char district, Color tint)
    {
        string name;
        switch (district)
        {
            case 'C': name = "facade_centro"; break;
            case 'M': name = "facade_comercial"; break;
            case 'I': name = "facade_industrial"; break;
            case 'U': name = "facade_universitario"; break;
            default: name = "facade_residencial"; break;
        }
        if (Tex(name + "_albedo") == null) return U.FacadeMat(tint);
        Vector2 tiling = district == 'C' ? new Vector2(2f, 1.6f) :
            district == 'I' ? new Vector2(3f, 1f) :
            district == 'U' ? new Vector2(2f, 1.4f) : new Vector2(1.8f, 1f);
        return Pbr(name, tint, tiling);
    }

    // Pintura automotiva: smoothness alta + metallic moderado = reflexo do
    // ambiente (probes) sem virar espelho (Codex: roughness 0.25-0.4).
    static Dictionary<string, Material> paintCache = new Dictionary<string, Material>();
    public static Material Paint(Color c)
    {
        string k = c.r + "," + c.g + "," + c.b;
        Material m;
        if (paintCache.TryGetValue(k, out m)) return m;
        m = U.BaseMat();
        m.color = c;
        m.SetFloat("_Glossiness", 0.84f);
        m.SetFloat("_Metallic", 0.5f);
        paintCache[k] = m;
        return m;
    }
    static Dictionary<string, Material> solidCache = new Dictionary<string, Material>();
    public static Material Solid(Color c, float gloss, float metallic = 0f)
    {
        string k = c.r + "," + c.g + "," + c.b + "," + gloss + "," + metallic;
        Material m;
        if (solidCache.TryGetValue(k, out m)) return m;
        m = U.BaseMat(); m.color = c;
        m.SetFloat("_Glossiness", gloss); m.SetFloat("_Metallic", metallic);
        solidCache[k] = m; return m;
    }
    static Material glassMat, trimMat, chromeMat, tireMat, interiorMat, plateMat;
    public static Material Glass()
    {
        if (glassMat == null)
        {
            glassMat = U.BaseMat();
            glassMat.color = new Color(0.06f, 0.08f, 0.1f);
            glassMat.SetFloat("_Glossiness", 0.92f);
            glassMat.SetFloat("_Metallic", 0.2f);
        }
        return glassMat;
    }
    public static Material Trim()
    {
        if (trimMat == null)
        {
            trimMat = U.BaseMat(); trimMat.color = new Color(0.09f, 0.1f, 0.12f);
            trimMat.SetFloat("_Glossiness", 0.35f); trimMat.SetFloat("_Metallic", 0.1f);
        }
        return trimMat;
    }
    public static Material Chrome()
    {
        if (chromeMat == null)
        {
            chromeMat = U.BaseMat(); chromeMat.color = new Color(0.85f, 0.87f, 0.9f);
            chromeMat.SetFloat("_Glossiness", 0.92f); chromeMat.SetFloat("_Metallic", 0.9f);
        }
        return chromeMat;
    }
    public static Material Tire()
    {
        if (tireMat == null)
        {
            tireMat = U.BaseMat(); tireMat.color = new Color(0.05f, 0.05f, 0.06f);
            tireMat.SetFloat("_Glossiness", 0.12f);
        }
        return tireMat;
    }
    public static Material Interior()
    {
        if (interiorMat == null)
        {
            interiorMat = U.BaseMat(); interiorMat.color = new Color(0.16f, 0.15f, 0.18f);
            interiorMat.SetFloat("_Glossiness", 0.2f);
        }
        return interiorMat;
    }
    public static Material Plate()
    {
        if (plateMat == null)
        {
            plateMat = U.BaseMat(); plateMat.color = new Color(0.94f, 0.95f, 0.97f);
            plateMat.SetFloat("_Glossiness", 0.5f);
        }
        return plateMat;
    }
    static Material headMat;
    public static Material Headlight()
    {
        if (headMat == null)
        {
            headMat = U.UniqueMat(new Color(1f, 0.96f, 0.82f));
            headMat.SetColor("_EmissionColor", new Color(1f, 0.94f, 0.75f) * 1.35f);
            headMat.SetFloat("_Glossiness", 0.9f);
        }
        return headMat;
    }

    // Carrega modelo FBX de Resources/Models (cache). null se nao existir.
    public static GameObject Model(string name)
    {
        GameObject g;
        if (modelCache.TryGetValue(name, out g)) return g;
        g = Resources.Load<GameObject>("Models/" + name);
        modelCache[name] = g;
        if (g != null) ModelsLoaded++; else ModelsMissing++;
        return g;
    }

    // Instancia modelo com materiais por NOME de objeto (contrato do Blender):
    // Body* = pintura, Glass* = vidro, Wheel_* = pneu/aro, Headlight*,
    // Taillight*/Turn* = luzes reativas (quem chama troca o material),
    // Trim* escuro, Chrome*, Interior*, Plate*, Driver, Trunk/Canopy etc.
    // Retorna null se o modelo nao existir (fallback procedural de quem chama).
    public static GameObject SpawnModel(string name, Transform parent, Color paint)
    {
        var prefab = Model(name);
        if (prefab == null) return null;
        // FBX do Blender (frente +Y, cima +Z) chega no Unity deitado:
        // comprimento no eixo Y e altura no Z (conferido em screenshot).
        // Holder externo recebe posicao/rotacao/escala de quem chama; o
        // filho corrige os eixos (frente +Z, cima +Y).
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = Vector3.one;
        var inner = Object.Instantiate(prefab);
        inner.name = name + "_mesh";
        inner.transform.SetParent(go.transform, false);
        inner.transform.localPosition = Vector3.zero;
        inner.transform.localRotation = Quaternion.Euler(0, 180, 0) * Quaternion.Euler(-90, 0, 0);
        inner.transform.localScale = Vector3.one;
        ApplyModelMaterials(go, paint);
        // Modelos nao trazem colisor: quem chama decide (carro tem o seu).
        foreach (var col in go.GetComponentsInChildren<Collider>(true))
            Object.DestroyImmediate(col);
        return go;
    }

    public static void ApplyModelMaterials(GameObject go, Color paint)
    {
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            string n = r.gameObject.name;
            Material m = null;
            if (n.StartsWith("BodyStripe")) m = Solid(new Color(0.95f, 0.95f, 0.95f), 0.7f, 0.2f);
            else if (n.StartsWith("PaintAlt")) m = Solid(new Color(0.96f, 0.96f, 0.94f), 0.7f, 0.2f);
            else if (n.StartsWith("TaxiSign")) m = Headlight();
            else if (n.StartsWith("Body")) m = Paint(paint);
            else if (n.StartsWith("Glass")) m = Glass();
            else if (n.StartsWith("Wheel")) m = Tire();
            else if (n.StartsWith("Hub") || n.StartsWith("Chrome")) m = Chrome();
            else if (n.StartsWith("Headlight")) m = Headlight();
            else if (n.StartsWith("Taillight")) m = Car.BrakeOffMaterial();
            else if (n.StartsWith("Turn")) m = Car.TurnOffMaterial();
            else if (n.StartsWith("Trim")) m = Trim();
            else if (n.StartsWith("Interior") || n.StartsWith("Seat")) m = Interior();
            else if (n.StartsWith("Plate")) m = Plate();
            else if (n.StartsWith("Trunk")) m = Pbr("concrete", new Color(0.45f, 0.32f, 0.2f), Vector2.one, 0.05f, 0f);
            else if (n.StartsWith("Canopy")) m = Pbr("grass", new Color(0.55f, 0.95f, 0.55f), new Vector2(2f, 2f), 0.05f, 0f);
            else if (n.StartsWith("ConeStripe")) m = Plate();
            else if (n.StartsWith("Cone")) m = Paint(new Color(0.95f, 0.45f, 0.1f));
            else if (n.StartsWith("PumpScreen")) m = Headlight();
            else if (n.StartsWith("PumpTop") || n.StartsWith("PumpStripe")) m = Paint(new Color(0.9f, 0.28f, 0.14f));
            else if (n.StartsWith("PumpHose") || n.StartsWith("PumpNozzle")) m = Trim();
            else if (n.StartsWith("Pump")) m = Solid(new Color(0.93f, 0.93f, 0.95f), 0.55f, 0.15f);
            else if (n.StartsWith("ArchChecker")) m = Solid(new Color(0.12f, 0.12f, 0.14f), 0.5f);
            else if (n.StartsWith("ArchLight")) m = Headlight();
            else if (n.StartsWith("Arch")) m = Paint(paint);
            else if (n.StartsWith("Hydrant")) m = Solid(new Color(0.8f, 0.14f, 0.12f), 0.6f, 0.25f);
            else if (n.StartsWith("Trash")) m = Solid(new Color(0.16f, 0.42f, 0.3f), 0.55f, 0.35f);
            else if (n.StartsWith("BenchSeat") || n.StartsWith("BenchBack")) m = Solid(new Color(0.55f, 0.36f, 0.2f), 0.35f);
            else if (n.StartsWith("Bench")) m = Trim();
            else if (n.StartsWith("BusStopRoof") || n.StartsWith("BusStopSign")) m = Solid(new Color(0.12f, 0.35f, 0.75f), 0.6f, 0.2f);
            else if (n.StartsWith("BusStopAd")) m = Solid(new Color(0.95f, 0.8f, 0.25f), 0.4f);
            else if (n.StartsWith("BusStop")) m = Chrome();
            else if (n.StartsWith("LampGlow") || n.StartsWith("LampHead")) m = Headlight();
            else if (n.StartsWith("Lamp")) m = Trim();
            else if (n.StartsWith("PumpStripe")) m = Solid(new Color(0.85f, 0.2f, 0.16f), 0.6f, 0.2f);
            else if (n.StartsWith("BuildingGlass")) m = Glass();
            else if (n.StartsWith("BuildingRoof")) m = Solid(new Color(0.4f, 0.4f, 0.42f), 0.3f);
            else if (n.StartsWith("BuildingSign")) m = Paint(new Color(0.85f, 0.25f, 0.18f));
            else if (n.StartsWith("BuildingPodium")) m = Pbr("concrete", Color.white, new Vector2(6f, 2f));
            else if (n.StartsWith("BuildingBalcony") || n.StartsWith("BuildingTrim") ||
                     n.StartsWith("BuildingColumn") || n.StartsWith("BuildingEntrance"))
                m = Solid(new Color(0.82f, 0.85f, 0.88f), 0.4f, 0.1f);
            else if (n.StartsWith("Building")) m = FacadePbr('C', new Color(0.92f, 0.95f, 1f));
            else if (n.StartsWith("Roof")) m = Pbr("roof", Color.white, new Vector2(3f, 3f));
            else if (n.StartsWith("Driver")) m = Interior();
            if (m != null) r.sharedMaterial = m;
            // Detalhe pequeno nao projeta sombra (performance).
            if (n.StartsWith("Turn") || n.StartsWith("Headlight") || n.StartsWith("Taillight") ||
                n.StartsWith("Plate") || n.StartsWith("Glass"))
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }

    // Reflection probes baked por distrito (Codex): 6 probes grandes cobrindo
    // a cidade p/ lataria/vidro refletirem predios/ceu. Baked em runtime no
    // primeiro frame (custo unico); se falhar, reflexo do skybox continua.
    public static void BuildReflectionProbes(Transform parent)
    {
        RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Skybox;
        RenderSettings.reflectionIntensity = 0.85f;
        Vector3[] spots =
        {
            new Vector3(-228, 14, 266),   // Universitario/Residencial norte
            new Vector3(38, 18, 266),     // Centro
            new Vector3(266, 14, 228),    // Parque
            new Vector3(0, 14, -38),      // Av. Comercial
            new Vector3(228, 14, -228),   // Industrial
            new Vector3(-228, 14, -228),  // Residencial
        };
        foreach (var s in spots)
        {
            var go = new GameObject("ReflectionProbe");
            go.transform.SetParent(parent, false);
            go.transform.position = s;
            var probe = go.AddComponent<ReflectionProbe>();
            probe.mode = UnityEngine.Rendering.ReflectionProbeMode.Baked;
            probe.size = new Vector3(260f, 70f, 260f);
            probe.resolution = 128;
            probe.intensity = 0.9f;
            probe.boxProjection = true;
            probe.importance = 1;
        }
    }

    // Pos-processamento v2 leve (Codex): color grading + bloom discreto +
    // vignette quase imperceptivel + AO curto. Motion blur DESLIGADO.
    // Se o pacote nao estiver presente, o jogo roda sem pos (fallback).
    public static void SetupPostProcessing(Camera cam)
    {
        try
        {
            var layer = cam.gameObject.AddComponent<PostProcessLayer>();
            layer.volumeLayer = ~0;
            layer.antialiasingMode = PostProcessLayer.Antialiasing.SubpixelMorphologicalAntialiasing;
            var profile = ScriptableObject.CreateInstance<PostProcessProfile>();

            var grading = profile.AddSettings<ColorGrading>();
            grading.enabled.value = true;
            grading.gradingMode.value = GradingMode.HighDefinitionRange;
            grading.tonemapper.value = Tonemapper.ACES;
            grading.postExposure.value = 0.12f;
            grading.contrast.value = 14f;
            grading.saturation.value = 8f;
            grading.temperature.value = 6f;
            grading.tint.value = 0f;

            var bloom = profile.AddSettings<Bloom>();
            bloom.enabled.value = true;
            bloom.intensity.value = 0.3f;
            bloom.threshold.value = 1.12f;
            bloom.softKnee.value = 0.6f;
            bloom.diffusion.value = 6f;

            var vignette = profile.AddSettings<Vignette>();
            vignette.enabled.value = true;
            vignette.intensity.value = 0.22f;
            vignette.smoothness.value = 0.55f;

            var ao = profile.AddSettings<AmbientOcclusion>();
            ao.enabled.value = true;
            ao.mode.value = AmbientOcclusionMode.ScalableAmbientObscurance;
            ao.intensity.value = 0.5f;
            ao.radius.value = 0.4f;
            ao.quality.value = AmbientOcclusionQuality.Medium;

            var volGo = new GameObject("PostProcessVolume");
            var vol = volGo.AddComponent<PostProcessVolume>();
            vol.isGlobal = true;
            vol.priority = 10f;
            vol.profile = profile;
            PostActive = true;
            PostInfo = "PostProcessing v2: grading HDR ACES exp0.12, bloom 0.3/thr1.12, vignette 0.22, AO MSVO 0.5, SMAA; motion blur off";
        }
        catch (System.Exception e)
        {
            PostActive = false;
            PostInfo = "pos indisponivel (fallback sem pos): " + e.Message;
            Debug.LogWarning("[V6] " + PostInfo);
        }
    }
}

// Marcas de pneu temporarias em derrapagem: pool de quads reutilizados que
// encolhem e somem (sem custo de alocacao por frame).
public static class SkidMarks
{
    class Mark { public GameObject Go; public float Life; }
    static List<Mark> pool = new List<Mark>();
    static int cursor;
    static float emitCd;
    const int MaxMarks = 220;

    public static void Emit(Transform car)
    {
        emitCd -= Time.deltaTime;
        if (emitCd > 0f) return;
        emitCd = 0.055f;
        foreach (float sx in new[] { -0.82f, 0.82f })
        {
            Mark m;
            if (pool.Count < MaxMarks)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
                go.name = "MarcaPneu";
                Object.DestroyImmediate(go.GetComponent<Collider>());
                go.GetComponent<Renderer>().sharedMaterial = U.SkidMaterial();
                go.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                go.GetComponent<Renderer>().receiveShadows = false;
                m = new Mark { Go = go };
                pool.Add(m);
            }
            else { m = pool[cursor]; cursor = (cursor + 1) % pool.Count; }
            Vector3 pos = car.TransformPoint(new Vector3(sx, 0f, -1.42f));
            m.Go.transform.position = new Vector3(pos.x, 0.065f, pos.z);
            m.Go.transform.rotation = Quaternion.Euler(90f, car.eulerAngles.y, 0);
            m.Go.transform.localScale = new Vector3(0.34f, 1.15f, 1f);
            m.Go.SetActive(true);
            m.Life = 7f;
        }
    }

    public static void Tick(float dt)
    {
        foreach (var m in pool)
        {
            if (m.Life <= 0f) continue;
            m.Life -= dt;
            if (m.Life <= 0f) { m.Go.SetActive(false); continue; }
            if (m.Life < 1.6f)
            {
                float k = m.Life / 1.6f;
                m.Go.transform.localScale = new Vector3(0.34f * k, 1.15f, 1f);
            }
        }
    }
    public static int ActiveCount
    {
        get { int n = 0; foreach (var m in pool) if (m.Life > 0f) n++; return n; }
    }
}

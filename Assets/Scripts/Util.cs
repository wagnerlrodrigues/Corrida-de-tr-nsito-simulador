using UnityEngine;
using System.Collections.Generic;

// Utilidades de construcao procedural (sem assets externos).
public static class U
{
    static Dictionary<string, Material> mats = new Dictionary<string, Material>();
    static Material template;
    // Material base em Resources garante que o shader Standard entre no build
    // (Shader.Find sozinho e removido pelo shader stripping).
    public static Material BaseMat()
    {
        if (template == null) template = Resources.Load<Material>("StandardMat");
        return template != null ? new Material(template) : new Material(Shader.Find("Standard"));
    }
    public static Material UniqueMat(Color c)
    {
        var m = BaseMat(); m.color = c;
        m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.black);
        return m;
    }
    public static Material Mat(Color c, float emission = 0f)
    {
        string k = c.r + "," + c.g + "," + c.b + "," + emission;
        Material m;
        if (mats.TryGetValue(k, out m)) return m;
        m = BaseMat();
        m.color = c;
        m.SetFloat("_Glossiness", 0.15f);
        if (emission > 0f) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", c * emission); }
        mats[k] = m; return m;
    }
    public static GameObject Box(Transform parent, string name, Vector3 pos, Vector3 size, Color c, bool collider = true, float emission = 0f)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name; go.transform.SetParent(parent, false);
        go.transform.localPosition = pos; go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = Mat(c, emission);
        if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
        return go;
    }
    public static GameObject Cyl(Transform parent, string name, Vector3 pos, float r, float h, Color c, bool collider = true)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = name; go.transform.SetParent(parent, false);
        go.transform.localPosition = pos; go.transform.localScale = new Vector3(r * 2, h / 2f, r * 2);
        go.GetComponent<Renderer>().sharedMaterial = Mat(c);
        if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
        return go;
    }
    public static GameObject Sph(Transform parent, string name, Vector3 pos, float r, Color c, float emission = 0f)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = name; go.transform.SetParent(parent, false);
        go.transform.localPosition = pos; go.transform.localScale = Vector3.one * r * 2;
        go.GetComponent<Renderer>().sharedMaterial = Mat(c, emission);
        Object.DestroyImmediate(go.GetComponent<Collider>());
        return go;
    }
    static Material textMat;
    // Material de texto com profundidade (paineis 3D V9 usam o mesmo).
    public static Material TextDepthMaterial(Texture fontTex = null)
    {
        if (textMat == null)
        {
            textMat = new Material(Shader.Find("Corrida/TextDepth"));
            if (fontTex != null) textMat.mainTexture = fontTex;
        }
        else if (textMat.mainTexture == null && fontTex != null)
            textMat.mainTexture = fontTex;
        return textMat;
    }
    public static TextMesh Text(Transform parent, string txt, Vector3 pos, float size, Color c, Quaternion rot)
    {
        var go = new GameObject("Txt_" + txt);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos; go.transform.localRotation = rot;
        var tm = go.AddComponent<TextMesh>();
        tm.text = txt; tm.fontSize = 64; tm.characterSize = size;
        tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center;
        tm.color = c; tm.fontStyle = FontStyle.Bold;
        // Material da fonte ignora profundidade (ZTest Always): as duas
        // faces do letreiro apareciam sobrepostas, uma espelhada. Forca
        // teste de profundidade p/ a placa esconder a face de tras.
        var mr = go.GetComponent<MeshRenderer>();
        if (mr != null && mr.sharedMaterial != null)
        {
            mr.sharedMaterial = TextDepthMaterial(mr.sharedMaterial.mainTexture);
        }
        return tm;
    }
    // Letreiro legivel dos DOIS lados (V6.1). Convencao do TextMesh: com
    // rotacao identidade ele e lido corretamente por quem esta em -Z
    // (sul) olhando p/ +Z; ou seja, a "frente" do texto aponta p/ rot*-Z.
    // `pos` e o CENTRO da placa/painel e `surfaceOffset` a distancia do
    // centro ate cada face do texto (metade da espessura + folga). Cria a
    // face da frente em pos+frente*offset e a do verso girada 180 graus em
    // pos-frente*offset: de costas le-se o verso correto, nunca o espelho
    // da frente (bug do "POSTO" invertido no playtest).
    public static void TextDouble(Transform parent, string txt, Vector3 pos, float size,
        Color c, Quaternion rot, float surfaceOffset = 0.05f)
    {
        Vector3 front = rot * Vector3.back; // TextMesh le-se do lado -Z local
        Text(parent, txt, pos + front * surfaceOffset, size, c, rot);
        Text(parent, txt, pos - front * surfaceOffset, size, c,
            rot * Quaternion.Euler(0f, 180f, 0f));
    }
    public static void TextFitDouble(Transform parent, string txt, Vector3 pos, float size,
        Color c, Quaternion rot, float maxWidth, float surfaceOffset = 0.05f)
    {
        Vector3 front = rot * Vector3.back; // TextMesh le-se do lado -Z local
        TextFit(parent, txt, pos + front * surfaceOffset, size, c, rot, maxWidth);
        TextFit(parent, txt, pos - front * surfaceOffset, size, c,
            rot * Quaternion.Euler(0f, 180f, 0f), maxWidth);
    }
    // Pintura de carro: smoothness 0.55, metallic 0.15 (Gemini/Claude), cacheada.
    static Dictionary<string, Material> paintMats = new Dictionary<string, Material>();
    public static Material PaintMat(Color c)
    {
        string k = c.r + "," + c.g + "," + c.b;
        Material m;
        if (paintMats.TryGetValue(k, out m)) return m;
        m = Visuals.Paint(c);
        paintMats[k] = m; return m;
    }
    static Material glassMat;
    public static Material GlassMat()
    {
        if (glassMat == null)
        {
            glassMat = Visuals.Glass();
        }
        return glassMat;
    }
    // Textura de fachada com janelas (gerada por codigo).
    static Texture2D facade;
    static Dictionary<string, Material> facadeMats = new Dictionary<string, Material>();
    public static Material FacadeMat(Color tint)
    {
        string fk = tint.r + "," + tint.g + "," + tint.b;
        Material cached;
        if (facadeMats.TryGetValue(fk, out cached)) return cached;
        if (facade == null)
        {
            // Atlas de fachada V5 (Gemini+Claude): janelas com moldura e reflexo
            // diagonal; 70% reflexo azulado, 20% apagadas, 10% acesas; base mais
            // escura no terreo. 256x512 compartilhado por todos os predios.
            facade = new Texture2D(256, 512);
            var frnd = new System.Random(1234);
            for (int wy = 0; wy < 16; wy++) for (int wx = 0; wx < 8; wx++)
            {
                double roll = frnd.NextDouble();
                int kind = roll < 0.10 ? 2 : roll < 0.30 ? 1 : 0; // acesa/apagada/reflexo
                for (int y = 0; y < 32; y++) for (int x = 0; x < 32; x++)
                {
                    int px = wx * 32 + x, py = wy * 32 + y;
                    bool win = x >= 9 && x <= 22 && y >= 9 && y <= 24;
                    bool frame = x >= 7 && x <= 24 && y >= 7 && y <= 26 && !win;
                    Color c;
                    if (frame) c = new Color(0.32f, 0.34f, 0.38f);
                    else if (!win) c = wy == 0 ? new Color(0.82f, 0.82f, 0.84f) : Color.white;
                    else if (kind == 2) c = new Color(1f, 0.88f, 0.5f);
                    else if (kind == 1) c = new Color(0.14f, 0.2f, 0.28f);
                    else
                    {
                        float diag = (x + y) / 64f;
                        c = Color.Lerp(new Color(0.36f, 0.54f, 0.66f), new Color(0.62f, 0.78f, 0.9f), diag);
                        if (Mathf.Abs(x - y) < 3) c = Color.Lerp(c, Color.white, 0.45f); // brilho diagonal
                    }
                    facade.SetPixel(px, py, c);
                }
            }
            facade.Apply();
            facade.wrapMode = TextureWrapMode.Repeat;
            facade.filterMode = FilterMode.Trilinear;
            facade.anisoLevel = 4;
        }
        var m = BaseMat();
        m.mainTexture = facade; m.mainTextureScale = new Vector2(0.8f, 0.7f); m.color = tint; m.SetFloat("_Glossiness", 0.28f); m.SetFloat("_Metallic", 0.05f);
        facadeMats[fk] = m;
        return m;
    }
    // Material de fumaca (particulas): textura radial suave gerada, alpha blend.
    static Material smokeMat, skidMat;
    public static Material SmokeMaterial()
    {
        if (smokeMat != null) return smokeMat;
        var tex = new Texture2D(64, 64);
        for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++)
        {
            float d = Vector2.Distance(new Vector2(x, y), new Vector2(32, 32)) / 32f;
            float a = Mathf.Clamp01(1f - d); a *= a;
            tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
        }
        tex.Apply();
        smokeMat = BaseMat();
        smokeMat.mainTexture = tex;
        smokeMat.SetFloat("_Mode", 3f);
        smokeMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        smokeMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        smokeMat.SetInt("_ZWrite", 0);
        smokeMat.DisableKeyword("_ALPHATEST_ON"); smokeMat.EnableKeyword("_ALPHABLEND_ON");
        smokeMat.renderQueue = 3100;
        return smokeMat;
    }
    static Material blobMat;
    // Sombra de contato translucida (blob) p/ props/pedestres nao flutuarem.
    public static Material BlobMaterial()
    {
        if (blobMat != null) return blobMat;
        blobMat = BaseMat();
        blobMat.color = new Color(0.02f, 0.03f, 0.05f, 0.34f);
        blobMat.SetFloat("_Mode", 3f);
        blobMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        blobMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        blobMat.SetInt("_ZWrite", 0);
        blobMat.DisableKeyword("_ALPHATEST_ON"); blobMat.EnableKeyword("_ALPHABLEND_ON");
        blobMat.renderQueue = 2930;
        blobMat.SetFloat("_Glossiness", 0f);
        return blobMat;
    }
    public static Material SkidMaterial()
    {
        if (skidMat != null) return skidMat;
        skidMat = BaseMat();
        skidMat.color = new Color(0.05f, 0.05f, 0.06f, 0.55f);
        skidMat.SetFloat("_Mode", 3f);
        skidMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        skidMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        skidMat.SetInt("_ZWrite", 0);
        skidMat.DisableKeyword("_ALPHATEST_ON"); skidMat.EnableKeyword("_ALPHABLEND_ON");
        skidMat.renderQueue = 2950;
        return skidMat;
    }
    // Texto 3D dimensionado p/ caber numa largura-alvo (letreiros nao cortam):
    // mede com a fonte e reduz characterSize se passar da largura.
    public static TextMesh TextFit(Transform parent, string txt, Vector3 pos, float size, Color c, Quaternion rot, float maxWidth)
    {
        var tm = Text(parent, txt, pos, size, c, rot);
        float w = TextWidth(txt, size);
        if (w > maxWidth && w > 0f) tm.characterSize = size * maxWidth / w;
        return tm;
    }
    public static float TextWidth(string txt, float characterSize)
    {
        // Aproximacao da largura do TextMesh (fonte padrao, bold): ~0.62*size*10 por caractere
        float widest = 0f;
        foreach (string line in txt.Split('\n'))
            widest = Mathf.Max(widest, line.Length * characterSize * 6.4f);
        return widest;
    }
    public static AudioClip Tone(float freq, float dur, float vol = 0.5f, float freq2 = 0f, bool noise = false)
    {
        int rate = 22050; int n = (int)(rate * dur);
        var clip = AudioClip.Create("tone", n, 1, rate, false);
        var data = new float[n]; var rnd = new System.Random(42);
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / rate;
            float f = freq2 > 0 ? Mathf.Lerp(freq, freq2, t / dur) : freq;
            float env = Mathf.Min(1f, (n - i) / (rate * 0.05f)) * Mathf.Min(1f, i / (rate * 0.01f));
            data[i] = (noise ? (float)(rnd.NextDouble() * 2 - 1) * 0.6f : Mathf.Sin(2 * Mathf.PI * f * t)) * vol * env;
        }
        clip.SetData(data, 0); return clip;
    }
    public static AudioClip Loop(float freq, float dur, bool siren = false)
    {
        int rate = 22050; int n = (int)(rate * dur);
        var clip = AudioClip.Create("loop", n, 1, rate, false);
        var data = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / rate;
            float f = siren ? (Mathf.Sin(2 * Mathf.PI * 0.7f * t) > 0 ? 950f : 650f) : freq;
            data[i] = (Mathf.Sin(2 * Mathf.PI * f * t) * 0.7f + Mathf.Sin(4 * Mathf.PI * f * t) * 0.3f) * 0.35f;
        }
        clip.SetData(data, 0); return clip;
    }
}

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
    public static TextMesh Text(Transform parent, string txt, Vector3 pos, float size, Color c, Quaternion rot)
    {
        var go = new GameObject("Txt_" + txt);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos; go.transform.localRotation = rot;
        var tm = go.AddComponent<TextMesh>();
        tm.text = txt; tm.fontSize = 64; tm.characterSize = size;
        tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center;
        tm.color = c; tm.fontStyle = FontStyle.Bold;
        return tm;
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
            facade = new Texture2D(128, 256);
            for (int y = 0; y < 256; y++) for (int x = 0; x < 128; x++)
            {
                bool win = (x % 16 >= 3 && x % 16 <= 12) && (y % 16 >= 4 && y % 16 <= 12);
                bool lit = win && ((x / 16 + y / 16 * 3) % 5 == 0);
                facade.SetPixel(x, y, lit ? new Color(1f, 0.85f, 0.45f) : win ? new Color(0.16f, 0.24f, 0.34f) : Color.white);
            }
            facade.Apply();
        }
        var m = BaseMat();
        m.mainTexture = facade; m.color = tint; m.SetFloat("_Glossiness", 0.1f);
        facadeMats[fk] = m;
        return m;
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

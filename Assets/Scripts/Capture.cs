using UnityEngine;
using UnityEngine.Rendering;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;

// Captura + telemetria do playtest (pedido do Wagner: "consegue monitorar
// tirar print enquanto jogo?"). Salva prints da tela inteira (com HUD) e um
// log de telemetria em %USERPROFILE%\Pictures\CorridaTransito\ para o Mestre
// ler via SSH enquanto ele joga, sem ele precisar mandar screenshot.
//   F9  = print manual agora
//   F10 = liga/desliga print automatico a cada 20 s (comeca LIGADO)
//   F11 = liga/desliga o contador de FPS no HUD (comeca LIGADO; fica acima
//         do minimapa, fora do painel de pontos - V6.1)
// Mantem no maximo ~200 prints (apaga os mais antigos, so os nossos).
// V6.1: print leve p/ nao engasgar o FPS (antes PNG tela cheia sincrono
// derrubava o FPS minimo p/ ~10 no segundo do print). Agora: captura da
// tela final (com HUD) p/ RenderTexture de no maximo 1280 px de largura,
// AsyncGPUReadback (sem travar a GPU/CPU esperando), JPEG qualidade 75 e
// escrita do arquivo em thread separada. Fallback p/ PNG antigo se o
// readback assincrono nao estiver disponivel/falhar.
public class Capture : MonoBehaviour
{
    public const float ShotInterval = 20f;   // print automatico
    public const float LogInterval = 5f;     // linha de telemetria
    public const int MaxShots = 200;         // teto de prints na pasta
    public const string FolderName = "CorridaTransito";
    public const string LogName = "telemetria.log";
    public const int ShotMaxWidth = 1280;    // largura maxima do print (HUD legivel)
    public const int ShotJpegQuality = 75;   // JPEG: arquivo ~10x menor que PNG

    public static string CaptureDir { get; private set; }
    public static bool AutoShots = true;
    public static bool ShowFps = true;

    int shotCounter;
    float shotTimer, logTimer;
    // FPS: janela de 0,5 s p/ o HUD; acumulado do intervalo de log p/ media/min
    float fpsWindowT; int fpsWindowFrames; float fpsDisplay;
    float logFpsT; int logFpsFrames; float logFpsMin = float.MaxValue;
    string toast = ""; float toastT, toastDelay;
    GameState lastState = GameState.Menu;
    bool lastRaceStarted;
    float raceClock; // segundos desde a largada (verde), p/ a telemetria
    GUIStyle fpsStyle, toastStyle;
    bool shotPending; // um readback por vez (nunca enfileira prints)

    // ---------- logica pura (testavel headless) ----------
    public static string ShotFileName(DateTime when, int counter)
    {
        return "corrida_" + when.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) +
               "_" + counter.ToString("000", CultureInfo.InvariantCulture) + ".jpg";
    }
    // So os prints NOSSOS: corrida_AAAAMMDD_HHMMSS_NNN.jpg (V6.1) ou .png
    // (prints antigos da V6, p/ contador/limpeza continuarem valendo).
    public static bool IsOurShot(string fileName)
    {
        if (string.IsNullOrEmpty(fileName)) return false;
        string n = Path.GetFileName(fileName);
        if (!n.StartsWith("corrida_") || !(n.EndsWith(".jpg") || n.EndsWith(".png"))) return false;
        string core = n.Substring(8, n.Length - 8 - 4); // AAAAMMDD_HHMMSS_NNN
        string[] parts = core.Split('_');
        if (parts.Length != 3) return false;
        return AllDigits(parts[0], 8) && AllDigits(parts[1], 6) && AllDigits(parts[2], 3);
    }
    static bool AllDigits(string s, int len)
    {
        if (s == null || s.Length != len) return false;
        foreach (char c in s) if (c < '0' || c > '9') return false;
        return true;
    }
    public static int ShotCounterOf(string fileName)
    {
        if (!IsOurShot(fileName)) return 0;
        string n = Path.GetFileName(fileName);
        int v; return int.TryParse(n.Substring(n.Length - 7, 3), out v) ? v : 0;
    }
    // Tamanho do print: no maximo ShotMaxWidth de largura, mesma proporcao
    // da tela, dimensoes pares (JPEG/GPU gostam). Tela menor nao amplia.
    public static void ShotSize(int screenW, int screenH, out int w, out int h)
    {
        w = Math.Max(2, screenW); h = Math.Max(2, screenH);
        if (w > ShotMaxWidth)
        {
            h = Math.Max(2, (int)Math.Round(h * (double)ShotMaxWidth / w));
            w = ShotMaxWidth;
        }
        if ((w & 1) == 1) w--;
        if ((h & 1) == 1) h--;
    }
    // Retangulo do contador FPS (pixels reais): acima do minimapa, com
    // fundo proprio, sem encostar no painel de pontos (canto superior
    // esquerdo) nem no minimapa (canto inferior esquerdo, 260x260 na
    // escala virtual do HUD). V6.1: antes ficava SOBRE o painel PONTOS.
    public static Rect FpsRect(int screenW, int screenH)
    {
        float scale = Mathf.Clamp(Mathf.Min(screenW / 1600f, screenH / 900f), 0.62f, 1.05f);
        float minimapTop = screenH - 274f * scale;
        return new Rect(14f * scale, minimapTop - 34f, 92f, 26f);
    }
    // Quais apagar p/ manter no maximo `max` prints (os mais antigos saem;
    // o nome comeca com data-hora, entao ordem alfabetica = ordem cronologica).
    public static List<string> ShotsToDelete(IEnumerable<string> fileNames, int max)
    {
        var ours = new List<string>();
        foreach (string f in fileNames) if (IsOurShot(f)) ours.Add(Path.GetFileName(f));
        ours.Sort(StringComparer.Ordinal);
        var del = new List<string>();
        for (int i = 0; i < ours.Count - max; i++) del.Add(ours[i]);
        return del;
    }
    public static string JsonEscape(string s)
    {
        if (s == null) return "";
        return s.Replace("\\", "\\\\").Replace("\"", "\\\"")
                .Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t");
    }
    static string F(float v, string fmt)
    {
        return v.ToString(fmt, CultureInfo.InvariantCulture);
    }
    // Linha JSON da telemetria periodica (uma por linha no telemetria.log).
    public static string TelemetryLine(DateTime when, float raceSeconds, float fpsAvg, float fpsMin,
        Vector3 pos, float kmh, int points, int checkpoint, int checkpointsTotal, float fuel,
        string state, bool onFoot, int npcNear)
    {
        return "{\"hora\":\"" + when.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture) +
            "\",\"tipo\":\"telemetria\",\"corrida_s\":" + F(raceSeconds, "0.0") +
            ",\"fps_media\":" + F(fpsAvg, "0.0") + ",\"fps_min\":" + F(fpsMin, "0.0") +
            ",\"pos\":[" + F(pos.x, "0.0") + "," + F(pos.y, "0.0") + "," + F(pos.z, "0.0") + "]" +
            ",\"kmh\":" + F(kmh, "0") + ",\"pontos\":" + points +
            ",\"checkpoint\":" + checkpoint + ",\"checkpoints\":" + checkpointsTotal +
            ",\"gasolina\":" + F(fuel, "0") + ",\"estado\":\"" + JsonEscape(state) +
            "\",\"a_pe\":" + (onFoot ? "true" : "false") + ",\"npc_perto\":" + npcNear + "}";
    }
    public static string EventLine(DateTime when, float raceSeconds, string evento)
    {
        return "{\"hora\":\"" + when.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture) +
            "\",\"tipo\":\"evento\",\"corrida_s\":" + F(raceSeconds, "0.0") +
            ",\"evento\":\"" + JsonEscape(evento) + "\"}";
    }
    // Pasta dos prints: Imagens do usuario (Pictures\CorridaTransito).
    public static string DefaultCaptureDir()
    {
        string pics = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        if (string.IsNullOrEmpty(pics))
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            pics = string.IsNullOrEmpty(home) ? Application.persistentDataPath
                                               : Path.Combine(home, "Pictures");
        }
        return Path.Combine(pics, FolderName);
    }

    // ---------- runtime ----------
    void Awake()
    {
        // Nos testes headless nao polui a pasta de prints do Wagner.
        if (Game.TestMode != null) { enabled = false; return; }
        CaptureDir = DefaultCaptureDir();
        try
        {
            Directory.CreateDirectory(CaptureDir);
            shotCounter = 0;
            foreach (string f in Directory.GetFiles(CaptureDir, "corrida_*.*"))
                shotCounter = Math.Max(shotCounter, ShotCounterOf(f));
            CleanupShots();
        }
        catch (Exception e) { Debug.LogWarning("[Capture] pasta indisponivel: " + e.Message); }
        Game.FeedEvent += OnFeedEvent;
        LogEvent("sessao iniciada - prints em " + CaptureDir +
                 " (F9 manual, F10 automatico " + (AutoShots ? "LIGADO" : "desligado") +
                 ", F11 FPS " + (ShowFps ? "LIGADO" : "desligado") + ")");
    }
    void OnDestroy() { Game.FeedEvent -= OnFeedEvent; }

    void OnFeedEvent(string txt) { LogEvent(txt); }

    bool InRace()
    {
        return Game.State == GameState.Racing || Game.State == GameState.Dialogue ||
               Game.State == GameState.FuelGame || Game.State == GameState.Countdown;
    }

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        // FPS (janela curta p/ HUD + acumulado p/ telemetria)
        if (dt > 0f)
        {
            fpsWindowT += dt; fpsWindowFrames++;
            logFpsT += dt; logFpsFrames++;
            float inst = 1f / dt;
            if (dt < 0.25f && inst < logFpsMin) logFpsMin = inst; // ignora engasgo de carga
            if (fpsWindowT >= 0.5f)
            {
                fpsDisplay = fpsWindowFrames / fpsWindowT;
                fpsWindowT = 0f; fpsWindowFrames = 0;
            }
        }
        if (toastDelay > 0f) { toastDelay -= dt; if (toastDelay <= 0f) toastT = 2f; }
        else if (toastT > 0f) toastT -= dt;

        // Teclas (funcionam em qualquer estado, inclusive menu)
        if (Input.GetKeyDown(KeyCode.F9)) TakeShot("manual");
        if (Input.GetKeyDown(KeyCode.F10))
        {
            AutoShots = !AutoShots; shotTimer = 0f;
            ShowToast("Prints automaticos: " + (AutoShots ? "LIGADO (a cada 20s)" : "DESLIGADO"));
            LogEvent("prints automaticos " + (AutoShots ? "ligados" : "desligados") + " (F10)");
        }
        if (Input.GetKeyDown(KeyCode.F11))
        {
            ShowFps = !ShowFps;
            ShowToast("FPS no HUD: " + (ShowFps ? "LIGADO" : "DESLIGADO"));
        }

        // Transicoes de estado / largada viram evento no log
        if (Game.State != lastState)
        {
            LogEvent("estado: " + lastState + " -> " + Game.State);
            lastState = Game.State;
        }
        if (Game.RaceStarted && !lastRaceStarted)
        {
            raceClock = 0f; shotTimer = 0f; logTimer = 0f;
            LogEvent("LARGADA (sinal verde)");
            if (AutoShots) TakeShot("largada");
        }
        lastRaceStarted = Game.RaceStarted;
        if (Game.RaceStarted && Game.State != GameState.Finished) raceClock += Time.deltaTime;

        if (!InRace()) return;
        if (AutoShots)
        {
            shotTimer += dt;
            if (shotTimer >= ShotInterval) { shotTimer = 0f; TakeShot("automatico"); }
        }
        logTimer += dt;
        if (logTimer >= LogInterval) { logTimer = 0f; LogTelemetry(); }
    }

    public void TakeShot(string motivo)
    {
        if (shotPending) return; // readback anterior ainda voando: pula este
        try
        {
            Directory.CreateDirectory(CaptureDir);
            shotCounter++;
            string name = ShotFileName(DateTime.Now, shotCounter);
            string path = Path.Combine(CaptureDir, name);
            if (SystemInfo.supportsAsyncGPUReadback)
            {
                shotPending = true;
                StartCoroutine(CaptureLight(path, name, motivo));
            }
            else
            {
                // Sem readback assincrono: PNG antigo (funciona, mas engasga).
                string pngPath = Path.ChangeExtension(path, ".png");
                ScreenCapture.CaptureScreenshot(pngPath, 1);
                CleanupShots();
                LogEvent("print " + motivo + " salvo (fallback PNG): " + Path.GetFileName(pngPath));
            }
            // Toast com atraso p/ nao sair dentro do proprio print.
            toast = "Print salvo"; toastDelay = 0.2f; toastT = 0f;
        }
        catch (Exception e) { shotPending = false; Debug.LogWarning("[Capture] print falhou: " + e.Message); }
    }

    // Captura leve: espera o fim do frame (HUD IMGUI ja desenhado), copia a
    // tela final p/ uma RenderTexture menor e pede o readback ASSINCRONO.
    // O callback roda alguns frames depois; so o encode JPEG 1280x720 fica
    // na thread principal (medido e registrado no log), a escrita do
    // arquivo vai p/ thread separada. Nada de PNG tela cheia sincrono.
    IEnumerator CaptureLight(string path, string name, string motivo)
    {
        yield return new WaitForEndOfFrame();
        int w, h;
        ShotSize(Screen.width, Screen.height, out w, out h);
        // V10: captura na resolucao REAL da tela e reduz depois. Capturar
        // direto no RT menor cortava as bordas do HUD (IMGUI desenha na
        // resolucao da tela; o print saia sem pontos/ranking/velocimetro).
        var rtFull = new RenderTexture(Screen.width, Screen.height, 0, RenderTextureFormat.ARGB32);
        rtFull.Create();
        var rt = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32);
        rt.Create();
        try
        {
            ScreenCapture.CaptureScreenshotIntoRenderTexture(rtFull);
            Graphics.Blit(rtFull, rt);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Capture] captura p/ RT falhou: " + e.Message);
            rtFull.Release(); Destroy(rtFull);
            rt.Release(); Destroy(rt); shotPending = false; yield break;
        }
        rtFull.Release(); Destroy(rtFull);
        AsyncGPUReadback.Request(rt, 0, TextureFormat.RGB24, req =>
        {
            try
            {
                if (req.hasError)
                {
                    LogEvent("print " + motivo + " falhou no readback (sem engasgo, sem arquivo)");
                    return;
                }
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.LoadRawTextureData(req.GetData<byte>());
                tex.Apply(false, false);
                // O readback vem de baixo p/ cima: vira as linhas p/ o JPEG
                // sair com o HUD em cima (conferido em screenshot).
                var px = tex.GetPixels32();
                var flipped = new Color32[px.Length];
                for (int y = 0; y < h; y++)
                    Array.Copy(px, y * w, flipped, (h - 1 - y) * w, w);
                tex.SetPixels32(flipped);
                byte[] jpg = tex.EncodeToJPG(ShotJpegQuality);
                Destroy(tex);
                sw.Stop();
                string p2 = path;
                Task.Run(() =>
                {
                    try { File.WriteAllBytes(p2, jpg); }
                    catch (Exception e2) { Debug.LogWarning("[Capture] escrita do print falhou: " + e2.Message); }
                });
                CleanupShots();
                LogEvent("print " + motivo + " salvo: " + name + " (" + w + "x" + h +
                         " JPEG q" + ShotJpegQuality + ", " + (jpg.Length / 1024) +
                         " KB, encode " + sw.ElapsedMilliseconds + " ms na thread principal)");
            }
            catch (Exception e) { Debug.LogWarning("[Capture] print leve falhou: " + e.Message); }
            finally
            {
                rt.Release(); Destroy(rt);
                shotPending = false;
            }
        });
    }

    void CleanupShots()
    {
        try
        {
            string[] files = Directory.GetFiles(CaptureDir, "corrida_*.*");
            foreach (string name in ShotsToDelete(files, MaxShots))
                File.Delete(Path.Combine(CaptureDir, name));
        }
        catch (Exception e) { Debug.LogWarning("[Capture] limpeza falhou: " + e.Message); }
    }

    int NpcNearPlayer(float radius)
    {
        if (Game.Player == null) return 0;
        Vector3 p = Game.Player.transform.position;
        int n = 0;
        foreach (var c in Game.AllCars)
            if (c != null && c.IsTraffic && Vector3.Distance(c.transform.position, p) <= radius) n++;
        return n;
    }

    void LogTelemetry()
    {
        var pl = Game.Player;
        float fpsAvg = logFpsT > 0f ? logFpsFrames / logFpsT : 0f;
        float fpsMin = logFpsMin == float.MaxValue ? fpsAvg : logFpsMin;
        logFpsT = 0f; logFpsFrames = 0; logFpsMin = float.MaxValue;
        int cpTotal = City.Checkpoints != null ? City.Checkpoints.Length : 0;
        string line = TelemetryLine(DateTime.Now, raceClock, fpsAvg, fpsMin,
            pl != null ? pl.transform.position : Vector3.zero,
            pl != null ? pl.Kmh : 0f,
            pl != null ? pl.Points : 0,
            pl != null ? Math.Min(pl.CheckpointIndex + 1, Math.Max(cpTotal, 1)) : 0,
            cpTotal,
            pl != null ? pl.Fuel : 0f,
            Game.State.ToString(), Game.OnFoot, NpcNearPlayer(60f));
        AppendLog(line);
    }

    void LogEvent(string evento)
    {
        AppendLog(EventLine(DateTime.Now, raceClock, evento));
    }

    // Append + fecha a cada escrita: o Mestre le via SSH em tempo real.
    void AppendLog(string line)
    {
        try
        {
            Directory.CreateDirectory(CaptureDir);
            File.AppendAllText(Path.Combine(CaptureDir, LogName), line + "\n");
        }
        catch (Exception e) { Debug.LogWarning("[Capture] log falhou: " + e.Message); }
    }

    void ShowToast(string txt) { toast = txt; toastDelay = 0f; toastT = 2f; }

    void OnGUI()
    {
        GUI.depth = -20; // por cima do HUD do jogo, discreto
        if (fpsStyle == null)
        {
            fpsStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 15, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperLeft
            };
            toastStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 15, fontStyle = FontStyle.Bold, alignment = TextAnchor.LowerLeft
            };
        }
        if (ShowFps && fpsDisplay > 0f)
        {
            string txt = "FPS " + Mathf.RoundToInt(fpsDisplay);
            var r = FpsRect(Screen.width, Screen.height); // acima do minimapa
            GUI.color = new Color(0.05f, 0.09f, 0.16f, 0.72f);
            GUI.DrawTexture(r, Texture2D.whiteTexture); // fundo discreto proprio
            GUI.color = fpsDisplay >= 45f ? new Color(0.55f, 1f, 0.6f)
                      : fpsDisplay >= 25f ? new Color(1f, 0.85f, 0.4f)
                                          : new Color(1f, 0.45f, 0.4f);
            GUI.Label(new Rect(r.x + 8, r.y + 3, r.width - 8, r.height), txt, fpsStyle);
            GUI.color = Color.white;
        }
        if (toastT > 0f && toast.Length > 0)
        {
            // Ao lado do FPS (acima do minimapa), nao sobre o mapa.
            var fr = FpsRect(Screen.width, Screen.height);
            var r = new Rect(fr.xMax + 10, fr.y + 2, 420, 24);
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), toast, toastStyle);
            GUI.color = new Color(0.85f, 0.95f, 1f, 0.95f);
            GUI.Label(r, toast, toastStyle);
            GUI.color = Color.white;
        }
    }
}

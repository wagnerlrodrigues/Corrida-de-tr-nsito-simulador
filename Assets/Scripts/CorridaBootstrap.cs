using UnityEngine;

// Ponto de entrada: a cena tem so este objeto; o jogo inteiro e montado por codigo.
public class CorridaBootstrap : MonoBehaviour
{
    void Awake()
    {
        if (GetComponent<Game>() == null) gameObject.AddComponent<Game>();
        // Prints automaticos + telemetria p/ o Mestre acompanhar o playtest
        // (Pictures\CorridaTransito; F9 manual, F10 automatico, F11 FPS).
        if (GetComponent<Capture>() == null) gameObject.AddComponent<Capture>();
    }
}

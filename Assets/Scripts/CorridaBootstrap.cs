using UnityEngine;

// Ponto de entrada: a cena tem so este objeto; o jogo inteiro e montado por codigo.
public class CorridaBootstrap : MonoBehaviour
{
    void Awake()
    {
        if (GetComponent<Game>() == null) gameObject.AddComponent<Game>();
    }
}

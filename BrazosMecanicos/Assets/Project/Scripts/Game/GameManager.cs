using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

public class GameManager : MonoBehaviour
{
    public enum Result { Playing, Win, Lose }

    [Header("Partida")]
    [Min(1.0f)] public float timeLimit = 60.0f;
    public Grabbable spiderman;
    public float warningTime = 10.0f;

    [Header("Final de partida")]
    [Min(0.0f)] public float freezeDelay = 0.5f;
    [Min(0.01f)] public float slowdownDuration = 1.5f;

    [Header("Interfaz (Canvas de la escena)")]
    public TMP_Text timerText;
    public GameObject resultPanel;
    public TMP_Text resultText;

    [Header("Textos")]
    public string winText = "¡HAS GANADO!";
    public string loseText = "¡HAS PERDIDO!";
    public Color winColor = new Color(0.35f, 1.0f, 0.35f);
    public Color loseColor = new Color(1.0f, 0.3f, 0.3f);

    public Result CurrentResult { get; private set; }
    public float RemainingTime { get; private set; }

    private Color timerNormalColor = Color.white;
    private float timeSinceEnd = 0.0f;   // en tiempo real, no le afecta timeScale

    void Start()
    {
        Time.timeScale = 1.0f;

        if (spiderman == null) spiderman = FindAnyObjectByType<Grabbable>();
        if (spiderman != null)
        {
            spiderman.Grabbed += OnSpidermanGrabbed;
        }
        else
        {
            Debug.LogWarning("GameManager: no hay ningun Grabbable en la escena, no se podra ganar.");
        }

        CurrentResult = Result.Playing;
        RemainingTime = timeLimit;

        if (timerText != null) timerNormalColor = timerText.color;
        if (resultPanel != null) resultPanel.SetActive(false);
        UpdateTimerText();
    }

    void OnDestroy()
    {
        if (spiderman != null) spiderman.Grabbed -= OnSpidermanGrabbed;
        Time.timeScale = 1.0f;
    }

    void Update()
    {
        if (CurrentResult != Result.Playing)
        {
            SlowDownToStop();
            return;
        }

        // Por si el evento se ha disparado antes de que nos suscribieramos
        if (spiderman != null && spiderman.IsHeld)
        {
            EndGame(Result.Win);
            return;
        }

        RemainingTime = MyMath.Max(0.0f, RemainingTime - Time.deltaTime);
        UpdateTimerText();

        if (RemainingTime <= 0.0f) EndGame(Result.Lose);
    }

    void OnSpidermanGrabbed(TentacleArm arm)
    {
        if (CurrentResult == Result.Playing) EndGame(Result.Win);
    }

    // Al acabar, el juego sigue un momento a velocidad normal y despues frena
    // poco a poco hasta pararse (camara lenta). Se usa el tiempo real porque
    // con Time.deltaTime la propia frenada se iria parando y no llegaria a 0.
    void SlowDownToStop()
    {
        if (Time.timeScale <= 0.0f) return;

        timeSinceEnd += Time.unscaledDeltaTime;
        float t = MyMath.Clamp01((timeSinceEnd - freezeDelay) / slowdownDuration);
        float smooth = t * t * (3.0f - 2.0f * t);   // smoothstep: frena suave al principio y al final
        Time.timeScale = 1.0f - smooth;
    }

    void EndGame(Result result)
    {
        CurrentResult = result;
        timeSinceEnd = 0.0f;

        bool won = result == Result.Win;
        if (resultText != null)
        {
            resultText.text = won ? winText : loseText;
            resultText.color = won ? winColor : loseColor;
        }
        if (resultPanel != null) resultPanel.SetActive(true);
    }

    // Se asigna al OnClick del boton de reintentar. Recarga la escena actual
    // (tiene que estar en la lista de escenas de Build Profiles).
    // timeScale no se reinicia al cambiar de escena, asi que lo devolvemos a 1.
    public void Retry()
    {
        Time.timeScale = 1.0f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    void UpdateTimerText()
    {
        if (timerText == null) return;

        int totalSeconds = (int)System.Math.Ceiling(RemainingTime);
        timerText.text = (totalSeconds / 60).ToString("00") + ":" + (totalSeconds % 60).ToString("00");
        timerText.color = RemainingTime <= warningTime ? loseColor : timerNormalColor;
    }
}
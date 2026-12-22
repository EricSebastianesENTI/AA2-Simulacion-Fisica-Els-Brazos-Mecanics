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

    void Start()
    {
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
    }

    void Update()
    {
        if (CurrentResult != Result.Playing) return;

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

    void EndGame(Result result)
    {
        CurrentResult = result;

        bool won = result == Result.Win;
        if (resultText != null)
        {
            resultText.text = won ? winText : loseText;
            resultText.color = won ? winColor : loseColor;
        }
        if (resultPanel != null) resultPanel.SetActive(true);
    }

    // Se asigna al OnClick del boton de reintentar. Recarga la escena actual.
    // En el editor se carga por ruta para que funcione aunque la escena no este en Build Settings.
    public void Retry()
    {
        Scene scene = SceneManager.GetActiveScene();
#if UNITY_EDITOR
        UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(
            scene.path, new LoadSceneParameters(LoadSceneMode.Single));
#else
        SceneManager.LoadScene(scene.buildIndex);
#endif
    }

    void UpdateTimerText()
    {
        if (timerText == null) return;

        int totalSeconds = (int)System.Math.Ceiling(RemainingTime);
        timerText.text = (totalSeconds / 60).ToString("00") + ":" + (totalSeconds % 60).ToString("00");
        timerText.color = RemainingTime <= warningTime ? loseColor : timerNormalColor;
    }
}
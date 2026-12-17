using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public enum DonutDifficulty { Easy, Normal, Hard }

[System.Serializable]
public class DifficultySettings
{
    public DonutDifficulty difficulty = DonutDifficulty.Normal;
    [Tooltip("Seconds a donut must stay at the center of the screen to be caught.")]
    [Min(0.1f)] public float collectionTime = 2f;
    [Tooltip("Multiplies how fast donuts drift.")]
    [Min(0.1f)] public float donutSpeedMultiplier = 1f;
    [Tooltip("Base points for catching one donut, before the combo bonus.")]
    [Min(1)] public int pointsPerDonut = 10;

    public DifficultySettings() { }

    public DifficultySettings(DonutDifficulty difficulty, float collectionTime, float donutSpeedMultiplier, int pointsPerDonut)
    {
        this.difficulty = difficulty;
        this.collectionTime = collectionTime;
        this.donutSpeedMultiplier = donutSpeedMultiplier;
        this.pointsPerDonut = pointsPerDonut;
    }
}
public class DonutGameManager : MonoBehaviour
{
    public enum GameState { Menu, Playing, RoundOver }

    [Header("Scene references")]
    [Tooltip("Defaults to the first DonutCollector in the scene.")]
    public DonutCollector collector;
    [Tooltip("Defaults to the first RandomPrefabSpawner in the scene.")]
    public RandomPrefabSpawner spawner;
    [Tooltip("Objects shown only while a round is being played (e.g. the crosshair).")]
    public GameObject[] showWhilePlaying;

    [Header("Round")]
    [Tooltip("Length of every round in seconds, the same for all difficulties.")]
    [Min(5f)] public float roundDuration = 60f;
    public DifficultySettings[] difficulties =
    {
        new DifficultySettings(DonutDifficulty.Easy,   1f, 0.6f, 5),
        new DifficultySettings(DonutDifficulty.Normal, 2f, 1.0f, 10),
        new DifficultySettings(DonutDifficulty.Hard,   2f, 1.8f, 20)
    };

    [Header("Combo")]
    [Tooltip("Catch another donut within this many seconds to keep the combo going.")]
    [Min(0.5f)] public float comboWindow = 4f;
    [Tooltip("The combo bonus stops growing at this combo count.")]
    [Min(1)] public int maxComboStep = 5;
    [Tooltip("Extra fraction of the base points added for each combo step. 0.25 = +25% per step.")]
    [Range(0f, 1f)] public float bonusPerComboStep = 0.25f;

    [Header("Menu UI")]
    public GameObject menuPanel;
    public Button easyButton;
    public Button normalButton;
    public Button hardButton;

    [Header("HUD UI")]
    public GameObject hudPanel;
    public Text scoreText;
    public Text timerText;
    public Text comboText;
    public Color timerWarningColor = new Color(1f, 0.35f, 0.3f, 1f);

    [Header("Game Over UI")]
    public GameObject gameOverPanel;
    public Text finalScoreText;
    public Text detailsText;
    public Button playAgainButton;
    public Button menuButton;

    public GameState State { get; private set; } = GameState.Menu;
    public int Score { get; private set; }
    public float TimeLeft { get; private set; }

    private DifficultySettings current;
    private int donutsCaught;
    private int combo;
    private int bestCombo;
    private float lastCatchTime;
    private float comboTextHideTime;
    private bool comboTextVisible;
    private Color timerNormalColor = Color.white;
    private Coroutine punchRoutine;

    private void Awake()
    {
        if (collector == null) collector = FindFirstObjectByType<DonutCollector>();
        if (spawner == null) spawner = FindFirstObjectByType<RandomPrefabSpawner>();

        // The manager decides when donuts spawn, so the spawner must not start on its own.
        if (spawner != null) spawner.autoSpawn = false;

        if (timerText != null) timerNormalColor = timerText.color;

        Hook(easyButton, () => StartRound(DonutDifficulty.Easy));
        Hook(normalButton, () => StartRound(DonutDifficulty.Normal));
        Hook(hardButton, () => StartRound(DonutDifficulty.Hard));
        Hook(playAgainButton, () => StartRound(current != null ? current.difficulty : DonutDifficulty.Normal));
        Hook(menuButton, ShowMenu);
    }

    private void Start()
    {
        if (collector != null)
            collector.onCollected.AddListener(OnDonutCollected);

        ShowMenu();
    }

    private void OnDestroy()
    {
        if (collector != null)
            collector.onCollected.RemoveListener(OnDonutCollected);

        DonutDrifter.SpeedMultiplier = 1f;
    }

    private void Update()
    {
        if (State != GameState.Playing) return;

        TimeLeft -= Time.deltaTime;
        if (TimeLeft <= 0f)
        {
            TimeLeft = 0f;
            UpdateTimerText();
            EndRound();
            return;
        }

        UpdateTimerText();

        if (comboTextVisible && Time.time >= comboTextHideTime)
        {
            comboTextVisible = false;
            if (comboText != null) comboText.text = "";
        }
    }



    public void ShowMenu()
    {
        State = GameState.Menu;
        StopGameplay();
        DonutDrifter.SpeedMultiplier = 1f;
        ApplyPanels();
    }

    public void StartRound(DonutDifficulty difficulty)
    {
        current = FindSettings(difficulty);

 
        if (collector != null) collector.collectionTime = current.collectionTime;
        DonutDrifter.SpeedMultiplier = current.donutSpeedMultiplier;

        //reset
        Score = 0;
        donutsCaught = 0;
        combo = 0;
        bestCombo = 0;
        lastCatchTime = -999f;
        TimeLeft = roundDuration;
        comboTextVisible = false;
        if (comboText != null) comboText.text = "";

        State = GameState.Playing;
        ApplyPanels();
        UpdateScoreText();
        UpdateTimerText();

        if (spawner != null)
        {
            spawner.ClearAll();
            spawner.StartSpawning();
        }
        if (collector != null) collector.enabled = true;
    }

    private void EndRound()
    {
        State = GameState.RoundOver;
        StopGameplay();

        string key = "DonutBest_" + current.difficulty;
        int best = PlayerPrefs.GetInt(key, 0);
        bool newBest = Score > best;
        if (newBest)
        {
            best = Score;
            PlayerPrefs.SetInt(key, best);
            PlayerPrefs.Save();
        }

        if (finalScoreText != null) finalScoreText.text = Score.ToString();
        if (detailsText != null)
        {
            string text =
                "Difficulty: " + current.difficulty + "\n" +
                "Donuts caught: " + donutsCaught + "\n" +
                "Best combo: x" + Mathf.Max(bestCombo, 0) + "\n" +
                "Best score: " + best;
            if (newBest && Score > 0) text += "\n<color=#FFD54A>NEW BEST!</color>";
            detailsText.text = text;
        }

        ApplyPanels();
    }

    private void StopGameplay()
    {
        if (spawner != null)
        {
            spawner.StopSpawning();
            spawner.ClearAll();
        }
        if (collector != null) collector.enabled = false;
    }



    private void OnDonutCollected(GameObject donut)
    {
        if (State != GameState.Playing || current == null) return;


        if (Time.time - lastCatchTime <= comboWindow) combo++;
        else combo = 1;
        lastCatchTime = Time.time;
        bestCombo = Mathf.Max(bestCombo, combo);

        int step = Mathf.Min(combo, maxComboStep) - 1;
        int points = Mathf.RoundToInt(current.pointsPerDonut * (1f + bonusPerComboStep * step));

        Score += points;
        donutsCaught++;
        UpdateScoreText();

        if (comboText != null)
        {
            comboText.text = combo >= 2 ? "+" + points + "   Combo x" + combo : "+" + points;
            comboTextVisible = true;
            comboTextHideTime = Time.time + 1.5f;
        }

        if (scoreText != null)
        {
            if (punchRoutine != null) StopCoroutine(punchRoutine);
            punchRoutine = StartCoroutine(Punch(scoreText.transform));
        }
    }



    private void ApplyPanels()
    {
        if (menuPanel != null) menuPanel.SetActive(State == GameState.Menu);
        if (hudPanel != null) hudPanel.SetActive(State == GameState.Playing);
        if (gameOverPanel != null) gameOverPanel.SetActive(State == GameState.RoundOver);

        if (showWhilePlaying != null)
            foreach (GameObject go in showWhilePlaying)
                if (go != null) go.SetActive(State == GameState.Playing);
    }

    private void UpdateScoreText()
    {
        if (scoreText != null) scoreText.text = "Score: " + Score;
    }

    private void UpdateTimerText()
    {
        if (timerText == null) return;
        int secs = Mathf.CeilToInt(TimeLeft);
        timerText.text = (secs / 60) + ":" + (secs % 60).ToString("00");
        timerText.color = TimeLeft <= 10f ? timerWarningColor : timerNormalColor;
    }

    private IEnumerator Punch(Transform target)
    {
        const float duration = 0.2f;
        for (float elapsed = 0f; elapsed < duration; elapsed += Time.unscaledDeltaTime)
        {
            target.localScale = Vector3.one * (1f + 0.3f * Mathf.Sin(elapsed / duration * Mathf.PI));
            yield return null;
        }
        target.localScale = Vector3.one;
        punchRoutine = null;
    }



    private DifficultySettings FindSettings(DonutDifficulty difficulty)
    {
        foreach (DifficultySettings s in difficulties)
            if (s.difficulty == difficulty) return s;
        return difficulties[0];
    }

    private static void Hook(Button button, UnityAction action)
    {
        if (button != null) button.onClick.AddListener(action);
    }
}

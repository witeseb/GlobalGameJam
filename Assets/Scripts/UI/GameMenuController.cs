using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Pause menu, win screen and game over screen (the GameMenus prefab in each level scene).
//
//   Esc / P / gamepad Start --> Pause (time stops) --Resume / Esc--> back to the game
//   ExtractionPoint.OnEscaped --> Win screen (after winDelay)
//   PlayerLives.OnGameOver    --> Game Over screen (after gameOverDelay, so the catch plays)
//   Restart reloads the level, Main Menu loads mainMenuScene, Quit leaves the game.
//
// The screens freeze the game (timeScale 0), take player control away and show the cursor.
// Everything here runs on unscaled time.
public class GameMenuController : MonoBehaviour
{
    public enum MenuScreenType { None, Pause, Win, GameOver }

    [Serializable]
    public class MenuScreen
    {
        [Tooltip("Root of the screen. Faded in and out.")]
        public CanvasGroup group;
        [Tooltip("Everything but the dimmed background. Pops in with a small scale.")]
        public RectTransform content;
        [Tooltip("Button selected when the screen opens (keyboard / gamepad).")]
        public Selectable firstSelected;
    }

    [Header("Screens")]
    public MenuScreen pauseScreen;
    public MenuScreen winScreen;
    public MenuScreen gameOverScreen;

    [Header("Pause buttons")]
    public Button resumeButton;
    public Button pauseRestartButton;
    public Button pauseMainMenuButton;
    public Button pauseQuitButton;

    [Header("Win screen")]
    public Button winRestartButton;
    public Button winMainMenuButton;
    public TMP_Text winCheeseText;
    public TMP_Text winTimeText;
    public TMP_Text winLivesText;

    [Header("Game over screen")]
    public Button gameOverRestartButton;
    public Button gameOverMainMenuButton;
    public TMP_Text gameOverReasonText;
    public TMP_Text gameOverCheeseText;
    public TMP_Text gameOverTimeText;
    [TextArea] public string caughtByBossMessage = "The boss cat sniffed you out.";
    [TextArea] public string outOfLivesMessage = "The cats caught you one time too many.";

    [Header("Flow")]
    [Tooltip("Scene loaded by the Main Menu buttons. Must match the scene name in Build Settings.")]
    public string mainMenuScene = "Main Menu";
    [Tooltip("Seconds (real time) between the final catch and the game over screen.")]
    public float gameOverDelay = 1.2f;
    [Tooltip("Seconds (real time) between reaching the exit and the win screen.")]
    public float winDelay = 0.4f;
    [Tooltip("Fade-in / fade-out time of a screen.")]
    public float fadeTime = 0.25f;
    [Tooltip("Content scale a screen pops in from.")]
    public float popFromScale = 0.92f;

    [Header("Audio (optional)")]
    public AudioSource uiAudio;
    public AudioClip openClip;
    public AudioClip winClip;
    public AudioClip gameOverClip;

    public MenuScreenType Current { get; private set; } = MenuScreenType.None;
    public bool IsPaused => Current == MenuScreenType.Pause;
    public bool IsEndScreen => Current == MenuScreenType.Win || Current == MenuScreenType.GameOver;

    public static GameMenuController Instance { get; private set; }

    private PlayerController player;
    private PlayerLives lives;
    private PlayerInventory inventory;
    private bool savedCursorVisible;
    private CursorLockMode savedCursorLock;
    private float savedTimeScale = 1f;
    private Coroutine pendingScreen;
    private Coroutine fade;

    void Awake()
    {
        Instance = this;
        EnsureEventSystem();

        Bind(resumeButton, Resume);
        Bind(pauseRestartButton, Restart);
        Bind(pauseMainMenuButton, GoToMainMenu);
        Bind(pauseQuitButton, Quit);
        Bind(winRestartButton, Restart);
        Bind(winMainMenuButton, GoToMainMenu);
        Bind(gameOverRestartButton, Restart);
        Bind(gameOverMainMenuButton, GoToMainMenu);

        HideInstant(pauseScreen);
        HideInstant(winScreen);
        HideInstant(gameOverScreen);
    }

    void OnEnable()
    {
        ExtractionPoint.OnEscaped += HandleEscaped;
    }

    void OnDisable()
    {
        ExtractionPoint.OnEscaped -= HandleEscaped;
    }

    void Start()
    {
        player = FindAnyObjectByType<PlayerController>();
        lives = FindAnyObjectByType<PlayerLives>();
        inventory = FindAnyObjectByType<PlayerInventory>();

        if (lives != null)
        {
            // The game over screen replaces the old "reload the scene after a few seconds".
            lives.AutoReloadOnGameOver = false;
            lives.OnGameOver += HandleGameOver;
        }
    }

    void OnDestroy()
    {
        if (lives != null)
            lives.OnGameOver -= HandleGameOver;
        if (Instance == this)
            Instance = null;

        // Never leave the next scene frozen.
        Time.timeScale = 1f;
        AudioListener.pause = false;
    }

    void Update()
    {
        if (PausePressed())
        {
            if (Current == MenuScreenType.None)
                Pause();
            else if (Current == MenuScreenType.Pause)
                Resume();
        }
    }

    // ================= PUBLIC =================

    public void Pause()
    {
        if (Current != MenuScreenType.None)
            return;
        Open(MenuScreenType.Pause, pauseScreen);
        AudioListener.pause = true;
        Play(openClip);
    }

    public void Resume()
    {
        if (Current != MenuScreenType.Pause)
            return;

        Current = MenuScreenType.None;
        AudioListener.pause = false;
        Time.timeScale = savedTimeScale;

        // Only lifts the menu's own block: a catch or the debug overlay keeps theirs.
        if (player != null)
            player.SetControlBlocked(this, false);

        Cursor.lockState = savedCursorLock;
        Cursor.visible = savedCursorVisible;

        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(null);
        StartFade(pauseScreen, false);
    }

    public void ShowWin()
    {
        if (IsEndScreen)
            return;
        CloseInstant();
        FillWinStats();
        Open(MenuScreenType.Win, winScreen);
        Play(winClip);
    }

    public void ShowGameOver()
    {
        if (IsEndScreen)
            return;
        CloseInstant();
        FillGameOverStats();
        Open(MenuScreenType.GameOver, gameOverScreen);
        Play(gameOverClip);
    }

    public void Restart()
    {
        Unfreeze();
        PlayerLives.ReloadScene();
    }

    public void GoToMainMenu()
    {
        Unfreeze();
        SceneManager.LoadScene(mainMenuScene);
    }

    public void Quit()
    {
        Unfreeze();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // ================= EVENTS =================

    void HandleEscaped()
    {
        if (player != null)
            player.SetControlEnabled(false);
        ShowAfter(winDelay, ShowWin);
    }

    void HandleGameOver()
    {
        ShowAfter(gameOverDelay, ShowGameOver);
    }

    void ShowAfter(float delay, Action show)
    {
        if (pendingScreen != null)
            StopCoroutine(pendingScreen);
        pendingScreen = StartCoroutine(ShowAfterRoutine(delay, show));
    }

    IEnumerator ShowAfterRoutine(float delay, Action show)
    {
        if (delay > 0f)
            yield return new WaitForSecondsRealtime(delay);
        pendingScreen = null;
        show();
    }

    // ================= STATS =================

    void FillWinStats()
    {
        SetText(winCheeseText, CheeseText());
        SetText(winTimeText, FormatTime(Time.timeSinceLevelLoad));
        if (lives != null)
            SetText(winLivesText, $"{lives.CurrentLives} of {lives.MaxLives}");
    }

    void FillGameOverStats()
    {
        SetText(gameOverCheeseText, CheeseText());
        SetText(gameOverTimeText, FormatTime(Time.timeSinceLevelLoad));
        if (lives != null)
            SetText(gameOverReasonText, lives.CaughtByBoss ? caughtByBossMessage : outOfLivesMessage);
    }

    string CheeseText()
    {
        int collected = inventory != null ? inventory.smallCheeseCount : 0;
        int total = collected + FindObjectsByType<SmallCheese>().Length;
        return $"{collected} of {total}"; // the CuteRoti font has no "/" glyph
    }

    static string FormatTime(float seconds)
    {
        int s = Mathf.FloorToInt(seconds);
        return $"{s / 60:00}:{s % 60:00}";
    }

    static void SetText(TMP_Text text, string value)
    {
        if (text != null)
            text.text = value;
    }

    // ================= SCREENS =================

    void Open(MenuScreenType type, MenuScreen screen)
    {
        if (Current == MenuScreenType.None)
        {
            savedTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
            savedCursorVisible = Cursor.visible;
            savedCursorLock = Cursor.lockState;
        }

        Current = type;
        Time.timeScale = 0f;
        if (player != null)
            player.SetControlBlocked(this, true);
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        StartFade(screen, true);

        if (screen.firstSelected != null && EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(screen.firstSelected.gameObject);
    }

    // Closes whatever is open without restoring the game (an end screen is about to replace it).
    void CloseInstant()
    {
        if (Current == MenuScreenType.Pause)
            HideInstant(pauseScreen);
    }

    void Unfreeze()
    {
        Time.timeScale = 1f;
        AudioListener.pause = false;
    }

    void StartFade(MenuScreen screen, bool show)
    {
        if (screen == null || screen.group == null)
            return;
        if (fade != null)
            StopCoroutine(fade);
        fade = StartCoroutine(FadeRoutine(screen, show));
    }

    IEnumerator FadeRoutine(MenuScreen screen, bool show)
    {
        CanvasGroup group = screen.group;
        group.gameObject.SetActive(true);
        group.interactable = show;
        group.blocksRaycasts = show;

        float from = group.alpha;
        float to = show ? 1f : 0f;
        float duration = Mathf.Max(0.0001f, fadeTime * Mathf.Abs(to - from));
        for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
        {
            float k = t / duration;
            float eased = 1f - (1f - k) * (1f - k);
            group.alpha = Mathf.Lerp(from, to, eased);
            if (screen.content != null)
            {
                float s = show ? Mathf.Lerp(popFromScale, 1f, EaseOutBack(k)) : Mathf.Lerp(1f, popFromScale, k);
                screen.content.localScale = Vector3.one * s;
            }
            yield return null;
        }

        group.alpha = to;
        if (screen.content != null)
            screen.content.localScale = Vector3.one;
        if (!show)
            group.gameObject.SetActive(false);
        fade = null;
    }

    static float EaseOutBack(float k)
    {
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        float x = k - 1f;
        return 1f + c3 * x * x * x + c1 * x * x;
    }

    static void HideInstant(MenuScreen screen)
    {
        if (screen == null || screen.group == null)
            return;
        screen.group.alpha = 0f;
        screen.group.interactable = false;
        screen.group.blocksRaycasts = false;
        screen.group.gameObject.SetActive(false);
    }

    // ================= HELPERS =================

    bool PausePressed()
    {
        var keyboard = Keyboard.current;
        if (keyboard != null && (keyboard.escapeKey.wasPressedThisFrame || keyboard.pKey.wasPressedThisFrame))
            return true;
        var gamepad = Gamepad.current;
        return gamepad != null && gamepad.startButton.wasPressedThisFrame;
    }

    void Play(AudioClip clip)
    {
        if (uiAudio != null && clip != null)
            uiAudio.PlayOneShot(clip);
    }

    static void Bind(Button button, UnityEngine.Events.UnityAction action)
    {
        if (button != null)
            button.onClick.AddListener(action);
    }

    // The menus need an EventSystem to receive clicks; not every level scene has one.
    static void EnsureEventSystem()
    {
        if (FindAnyObjectByType<EventSystem>() != null)
            return;
        var go = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        go.transform.SetParent(null);
    }
}

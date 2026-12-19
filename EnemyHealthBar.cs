using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Barra HP sopra la testa del nemico
/// Attacca questo al Canvas EnemyHealthBar (world space)
/// </summary>
public class EnemyHealthBar : MonoBehaviour
{
    [Header("Riferimenti UI")]
    [SerializeField] private RectTransform healthFill;
    [SerializeField] private TextMeshProUGUI nameText;
    [Tooltip("Opzionale. Se lasciato vuoto, il livello viene scritto dentro nameText come prefisso (\"Lv.3 Goblin\"), così la targhetta funziona anche senza modificare il prefab.")]
    [SerializeField] private TextMeshProUGUI levelText;

    [Header("Livello")]
    [SerializeField] private bool showLevel = true;
    [Tooltip("Colora il livello in base alla differenza col player: grigio = banale, rosso = molto più forte di te. È l'informazione che rende la targhetta utile invece che decorativa.")]
    [SerializeField] private bool colorLevelByDifficulty = true;
    [SerializeField] private Color levelTrivialColor = new Color(0.6f, 0.6f, 0.6f);
    [SerializeField] private Color levelEasyColor = new Color(0.4f, 0.85f, 0.4f);
    [SerializeField] private Color levelEvenColor = new Color(0.95f, 0.9f, 0.35f);
    [SerializeField] private Color levelHardColor = new Color(0.95f, 0.55f, 0.2f);
    [SerializeField] private Color levelDeadlyColor = new Color(0.9f, 0.25f, 0.25f);

    [Header("Riferimento Nemico")]
    [SerializeField] private MMOSystems.Enemy enemy;

    [Header("Impostazioni")]
    [SerializeField] private float maxBarWidth = 1.9f;
    [SerializeField] private Vector3 offset = new Vector3(0, 2.5f, 0); // Altezza sopra nemico
    [SerializeField] private bool alwaysFaceCamera = true;

    [Header("Colori Dinamici")]
    [SerializeField] private bool useHealthColors = true;
    [SerializeField] private Color fullHealthColor = Color.green;
    [SerializeField] private Color halfHealthColor = Color.yellow;
    [SerializeField] private Color lowHealthColor = Color.red;

    [Header("Colori Nome")]
    [SerializeField] private Color nameColorNormal = Color.white;      // Colore quando non ha aggro
    [SerializeField] private Color nameColorAggro = Color.red;         // Colore quando ha aggro
    [Tooltip("I boss si devono distinguere a colpo d'occhio dai nemici comuni.")]
    [SerializeField] private Color nameColorBoss = new Color(1f, 0.82f, 0.25f);

    [Header("🌀 Stati (stordito, sanguinamento...)")]
    [Tooltip("Slot icona+countdown (lo stesso BuffSlot della buff bar del player). Vuoto = nessuna riga di stati.")]
    [SerializeField] private GameObject statusSlotPrefab;
    [Tooltip("Centro della riga di icone, in unità del canvas (la barra è larga 2).")]
    [SerializeField] private Vector2 statusRowPosition = new Vector2(0f, 0.02f);
    [Tooltip("Altezza delle icone in unità del canvas.")]
    [SerializeField] private float statusIconSize = 0.3f;

    [Header("🎯 Selezione (soft-target)")]
    [Tooltip("Quanto si ingrandisce la targhetta da selezionata. Un segnale diverso da colore aggro/tinta telegraph, che restano invariati.")]
    [SerializeField] private float selectedScale = 1.2f;
    private bool isSelected;

    private Camera mainCamera;
    private Image healthFillImage;
    private Canvas canvas;
    private float targetWidth;

    // Ultimi valori scritti a schermo. La targhetta sta in Update per ogni nemico vivo:
    // ricomporre le stringhe ogni frame allocherebbe di continuo per nulla, visto che
    // cambiano solo al level up del player o quando lo spawner ricicla il nemico.
    private string lastRenderedName;
    private int lastRenderedEnemyLevel = int.MinValue;
    private int lastRenderedPlayerLevel = int.MinValue;

    private MMOSystems.PlayerStats playerStats;

    private void Awake()
    {
        mainCamera = Camera.main;

        if (healthFill != null)
        {
            healthFillImage = healthFill.GetComponent<Image>();
        }

        canvas = GetComponent<Canvas>();
    }

    private void Start()
    {
        // Se enemy non è assegnato, prova a trovarlo nel parent
        if (enemy == null)
        {
            enemy = GetComponentInParent<MMOSystems.Enemy>();
        }

        if (enemy == null)
        {
            Debug.LogWarning("⚠️ Enemy non trovato! Assegna il riferimento Enemy a EnemyHealthBar.");
            return;
        }

        playerStats = MMOSystems.GameManager.GetPlayerStats();

        BuildStatusRow();

        // Aggiorna iniziale
        UpdateHealthBar();
        RefreshLabels();
    }

    /// <summary>
    /// Riga di icone sopra la barra vita con gli stati attivi del nemico (stesso
    /// BuffBarUI/BuffSlot della buff bar del player, puntato sul BuffManager del nemico).
    /// Si scala la riga intera, non le singole icone: così il layout lavora in pixel
    /// "normali" (slot da 56) e la spaziatura resta corretta.
    /// </summary>
    private void BuildStatusRow()
    {
        if (statusSlotPrefab == null) return;
        MMOSystems.BuffManager enemyBuffs = enemy.GetBuffManager();
        if (enemyBuffs == null) enemyBuffs = enemy.GetComponent<MMOSystems.BuffManager>();
        if (enemyBuffs == null) return;

        float slotPixels = 56f;
        float scale = statusIconSize / slotPixels;

        GameObject row = new GameObject("StatusRow", typeof(RectTransform));
        RectTransform rowRect = (RectTransform)row.transform;
        rowRect.SetParent(transform, false);
        rowRect.localScale = Vector3.one * scale;
        rowRect.sizeDelta = new Vector2(2f / scale, slotPixels);
        rowRect.anchoredPosition = statusRowPosition;

        HorizontalLayoutGroup layout = row.AddComponent<HorizontalLayoutGroup>();
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.spacing = 6f;
        layout.childControlWidth = false;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;

        row.AddComponent<MMOSystems.BuffBarUI>().Configure(rowRect, statusSlotPrefab, enemyBuffs);
    }

    /// <summary>
    /// Rimette in piedi la targhetta quando l'object pool ricicla il nemico.
    ///
    /// Alla morte si fa <c>canvas.enabled = false</c>, ma quello è un flag del componente e
    /// non viene toccato da SetActive: un nemico ripescato dal pool tornava vivo e senza
    /// targhetta. Stessa famiglia degli altri bug da riciclo già trovati.
    /// </summary>
    private void OnEnable()
    {
        if (canvas != null) canvas.enabled = true;

        // Forza la ricomposizione: il nemico riciclato può avere nome e livello diversi
        lastRenderedName = null;
        lastRenderedEnemyLevel = int.MinValue;
        lastRenderedPlayerLevel = int.MinValue;

        // Un nemico riciclato dal pool non deve tornare in scena ancora ingrandito
        // come se fosse il bersaglio selezionato della vita precedente.
        SetSelected(false);
    }

    private void Update()
    {
        if (enemy == null) return;

        // Posiziona sopra il nemico
        transform.position = enemy.transform.position + offset;

        // Camera.main può essere ancora null in Awake, ad esempio per i nemici che il pool
        // istanzia prima che il player esista: senza riprovare, la targhetta resterebbe
        // girata di taglio per tutta la partita.
        if (mainCamera == null) mainCamera = Camera.main;

        // Ruota sempre verso la camera
        if (alwaysFaceCamera && mainCamera != null)
        {
            transform.LookAt(transform.position + mainCamera.transform.rotation * Vector3.forward,
                             mainCamera.transform.rotation * Vector3.up);
        }

        // Aggiorna barra (smooth animation)
        UpdateHealthBar();

        // Nome e livello: ricomposti solo se qualcosa è davvero cambiato
        RefreshLabels();

        // Aggiorna colore del nome based on aggro
        UpdateNameColor();

        // Nascondi se nemico morto
        if (enemy.GetCurrentHealth() <= 0)
        {
            canvas.enabled = false;
        }
    }

    /// <summary>Evidenzia/deevidenzia la targhetta come bersaglio del soft-target (TargetInspector).</summary>
    public void SetSelected(bool selected)
    {
        isSelected = selected;
        transform.localScale = selected ? Vector3.one * selectedScale : Vector3.one;
    }

    /// <summary>
    /// Aggiorna la barra HP
    /// </summary>
    private void UpdateHealthBar()
    {
        if (healthFill == null || enemy == null) return;

        float healthPercent = enemy.GetHealthPercent();

        // Controlla che healthPercent sia valido (0-1)
        // Questo fix il problema di execution order quando la barra viene creata prima che l'Enemy sia inizializzato
        if (float.IsNaN(healthPercent) || healthPercent < 0f || healthPercent > 1f)
        {
            return; // Salta l'aggiornamento se il valore non è valido
        }

        targetWidth = maxBarWidth * healthPercent;

        // Animazione smooth
        float currentWidth = healthFill.sizeDelta.x;
        float newWidth = Mathf.Lerp(currentWidth, targetWidth, Time.deltaTime * 5f);
        healthFill.sizeDelta = new Vector2(newWidth, healthFill.sizeDelta.y);

        // Cambia colore in base alla vita
        if (useHealthColors && healthFillImage != null)
        {
            if (healthPercent > 0.6f)
            {
                healthFillImage.color = fullHealthColor;
            }
            else if (healthPercent > 0.3f)
            {
                healthFillImage.color = halfHealthColor;
            }
            else
            {
                healthFillImage.color = lowHealthColor;
            }
        }
    }

    /// <summary>
    /// Scrive nome e livello, ricomponendo le stringhe solo quando cambiano davvero.
    ///
    /// Il nome ora arriva da <c>Enemy.GetEnemyName()</c>: prima si leggeva il nome del
    /// GameObject, cioè il nome del prefab, perché il campo non era esposto.
    /// </summary>
    private void RefreshLabels()
    {
        if (enemy == null) return;

        string currentName = enemy.GetEnemyName();
        int currentEnemyLevel = enemy.GetEnemyLevel();

        // Il player può salire di livello mentre il nemico è a schermo, e questo cambia
        // il colore di difficoltà: va riletto, non solo cachato allo spawn.
        if (playerStats == null) playerStats = MMOSystems.GameManager.GetPlayerStats();
        int currentPlayerLevel = playerStats != null ? playerStats.Level : 0;

        bool unchanged = currentName == lastRenderedName
                         && currentEnemyLevel == lastRenderedEnemyLevel
                         && currentPlayerLevel == lastRenderedPlayerLevel;
        if (unchanged) return;

        lastRenderedName = currentName;
        lastRenderedEnemyLevel = currentEnemyLevel;
        lastRenderedPlayerLevel = currentPlayerLevel;

        string levelLabel = showLevel ? $"Lv.{currentEnemyLevel}" : string.Empty;

        if (levelText != null)
        {
            // Elemento dedicato: nome e livello restano indipendenti e stilabili a parte
            levelText.text = levelLabel;
            levelText.gameObject.SetActive(showLevel);
            if (nameText != null) nameText.text = currentName;
        }
        else if (nameText != null)
        {
            // Nessun elemento dedicato: si scrive tutto dentro il nome, così la targhetta
            // mostra il livello anche senza toccare il prefab. Il colore di difficoltà si
            // ottiene con un tag rich text di TMP invece che con un secondo componente:
            // il tag vince sul colore base del testo, quindi il livello resta leggibile
            // anche quando UpdateNameColor tinge il nome di rosso per l'aggro.
            string levelSpan = levelLabel;
            if (showLevel && colorLevelByDifficulty && currentPlayerLevel > 0)
            {
                Color tint = GetDifficultyColor(currentEnemyLevel, currentPlayerLevel);
                levelSpan = $"<color=#{ColorUtility.ToHtmlStringRGB(tint)}>{levelLabel}</color>";
            }

            nameText.text = showLevel ? $"{levelSpan} {currentName}" : currentName;
        }

        if (levelText != null && colorLevelByDifficulty && currentPlayerLevel > 0)
        {
            levelText.color = GetDifficultyColor(currentEnemyLevel, currentPlayerLevel);
        }
    }

    /// <summary>
    /// Colore del livello in base a quanto il nemico è sopra o sotto il player.
    /// È quello che trasforma un numero in un'informazione: dice a colpo d'occhio se
    /// vale la pena attaccare o se conviene girare alla larga.
    /// </summary>
    private Color GetDifficultyColor(int currentEnemyLevel, int currentPlayerLevel)
    {
        int difference = currentEnemyLevel - currentPlayerLevel;

        if (difference <= -5) return levelTrivialColor;
        if (difference <= -3) return levelEasyColor;
        if (difference <= 2) return levelEvenColor;
        if (difference <= 4) return levelHardColor;
        return levelDeadlyColor;
    }

    /// <summary>
    /// Aggiorna il colore del nome based on aggro state
    /// </summary>
    private void UpdateNameColor()
    {
        if (nameText == null || enemy == null) return;

        if (enemy.IsInAggro())
        {
            nameText.color = nameColorAggro;  // Rosso quando ha aggro
        }
        else
        {
            // I boss restano riconoscibili anche quando non ti stanno inseguendo
            nameText.color = enemy.IsBoss() ? nameColorBoss : nameColorNormal;
        }
    }

    /// <summary>
    /// Mostra/nascondi la barra
    /// </summary>
    public void SetVisible(bool visible)
    {
        if (canvas != null)
        {
            canvas.enabled = visible;
        }
    }

    /// <summary>
    /// Imposta il colore della barra manualmente
    /// </summary>
    public void SetBarColor(Color color)
    {
        if (healthFillImage != null)
        {
            healthFillImage.color = color;
            useHealthColors = false; // Disabilita colori dinamici
        }
    }
}
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using MMOSystems;

/// <summary>
/// Spawner di nemici configurabile
/// Spawna nemici in punti specifici con timer e limite massimo
/// Con Object Pooling per ottimizzare la performance
/// </summary>
public class EnemySpawner : MonoBehaviour
{
    /// <summary>
    /// Pool di nemici per evitare Instantiate/Destroy ripetuti
    /// </summary>
    private class EnemyPool
    {
        public GameObject prefab;
        public Queue<GameObject> available = new Queue<GameObject>();
        public HashSet<GameObject> active = new HashSet<GameObject>();
        public int createdCount = 0;
    }

    [Header("Nemici da Spawnare")]
    [Tooltip("Lista dei prefab nemici che possono essere spawnati")]
    [SerializeField] private GameObject[] enemyPrefabs;

    [Header("Impostazioni Spawn")]
    [Tooltip("Numero massimo di nemici vivi contemporaneamente")]
    [SerializeField] private int maxEnemies = 10;

    [Tooltip("Intervallo tra uno spawn e l'altro (secondi)")]
    [SerializeField] private float spawnInterval = 3f;

    [Tooltip("Inizia a spawnare automaticamente all'avvio")]
    [SerializeField] private bool autoStart = true;

    [Tooltip("Spawna nemici infinitamente")]
    [SerializeField] private bool infiniteSpawn = true;

    [Tooltip("Numero totale di nemici da spawnare (se non infinito)")]
    [SerializeField] private int totalSpawnCount = 20;

    [Header("Object Pooling")]
    [Tooltip("Numero di nemici da pre-creare per ogni prefab")]
    [SerializeField] private int poolSizePerEnemy = 3;

    [Tooltip("Se true, espande il pool dinamicamente se necessario")]
    [SerializeField] private bool dynamicPoolExpansion = true;

    [Header("Area di Spawn")]
    [Tooltip("Tipo di area di spawn")]
    [SerializeField] private SpawnAreaType areaType = SpawnAreaType.Circle;

    [Tooltip("Raggio dell'area di spawn (per Circle/Sphere)")]
    [SerializeField] private float spawnRadius = 20f;

    [Tooltip("Dimensioni dell'area di spawn (per Box)")]
    [SerializeField] private Vector3 spawnBoxSize = new Vector3(10, 0, 10);

    [Tooltip("Punti di spawn specifici (se usi SpawnPoints)")]
    [SerializeField] private Transform[] spawnPoints;

    [Header("🌍 Aggancio al terreno")]
    [Tooltip("Appoggia i nemici al terreno invece di usare l'altezza dello spawner.")]
    [SerializeField] private bool snapToGround = true;
    [Tooltip("Su quali layer cercare il terreno. Deve includere Ground.")]
    [SerializeField] private LayerMask groundLayers = ~0;
    [Tooltip("Da quanto sopra la posizione parte il raggio verso il basso.")]
    [SerializeField] private float groundSearchHeight = 50f;
    [Tooltip("Quanto sollevare il nemico dal suolo, per non incastrarlo dentro.")]
    [SerializeField] private float groundOffset = 0.1f;

    [Header("Opzioni Avanzate")]
    [Tooltip("Spawna solo se il player è vicino")]
    [SerializeField] private bool onlySpawnNearPlayer = false;

    [Tooltip("Distanza massima dal player per spawnare")]
    [SerializeField] private float playerDetectionRange = 20f;

    [Tooltip("Disabilita i nemici quando troppo lontani dal player (streaming)")]
    [SerializeField] private bool disableFarEnemies = true;

    [Tooltip("Distanza massima dal player prima di disabilitare i nemici")]
    [SerializeField] private float enemyLoadingDistance = 50f;

    [Tooltip("Variazione casuale dell'altezza spawn (Y)")]
    [SerializeField] private float heightVariation = 0f;

    [Header("Debug")]
    [SerializeField] private bool showDebugGizmos = true;
    [SerializeField] private Color gizmoColor = Color.yellow;

    // Variabili private
    private List<GameObject> spawnedEnemies = new List<GameObject>();
    private Dictionary<GameObject, EnemyPool> enemyPools = new Dictionary<GameObject, EnemyPool>();
    private int totalSpawned = 0;
    private bool isSpawning = false;
    private Transform playerTransform;
    private float lastCleanupTime = 0f;  // ← Track pulizia della lista
    private const float cleanupInterval = 2f;  // ← Pulisci ogni 2 secondi
    private float lastStreamingCheckTime = 0f;  // ← Track streaming check
    private const float streamingCheckInterval = 0.5f;  // ← Controlla ogni 0.5 secondi

    public enum SpawnAreaType
    {
        Circle,      // Spawna in un cerchio 2D
        Sphere,      // Spawna in una sfera 3D
        Box,         // Spawna in un box
        SpawnPoints  // Spawna in punti specifici
    }

    private void Start()
    {
        // Trova il player
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player != null)
        {
            playerTransform = player.transform;
        }

        // Valida configurazione
        if (enemyPrefabs == null || enemyPrefabs.Length == 0)
        {
            Debug.LogError("❌ EnemySpawner: Nessun prefab nemico assegnato!");
            return;
        }

        if (areaType == SpawnAreaType.SpawnPoints && (spawnPoints == null || spawnPoints.Length == 0))
        {
            Debug.LogError("❌ EnemySpawner: Spawn Points non assegnati!");
            return;
        }

        // Inizializza i pool di nemici
        InitializeEnemyPools();

        // Subscribe all'evento di morte nemico (GameEvents - nuova architettura)
        GameEvents.OnEnemyDied += OnEnemyDied_Handler;

        // Inizia a spawnare se auto start
        if (autoStart)
        {
            StartSpawning();
        }
    }

    private void OnDestroy()
    {
        // Unsubscribe dall'evento (GameEvents - nuova architettura)
        GameEvents.OnEnemyDied -= OnEnemyDied_Handler;

        // Cleanup: disabilita tutti i pool quando lo spawner viene distrutto
        foreach (var pool in enemyPools.Values)
        {
            foreach (var enemy in pool.available)
            {
                if (enemy != null) Destroy(enemy);
            }
            foreach (var enemy in pool.active)
            {
                if (enemy != null) Destroy(enemy);
            }
        }
        enemyPools.Clear();
    }

    private void Update()
    {
        // Pulisci la lista da nemici distrutti SOLO ogni 2 secondi (non ogni frame!)
        if (Time.time - lastCleanupTime >= cleanupInterval)
        {
            spawnedEnemies.RemoveAll(enemy => enemy == null);
            lastCleanupTime = Time.time;

            // Debug
            if (spawnedEnemies.Count > 0)
            {
                // Spawn cleanup eseguito
            }
        }

        // Controlla distanza nemici dal player per abilitare/disabilitare
        if (disableFarEnemies && playerTransform != null && Time.time - lastStreamingCheckTime >= streamingCheckInterval)
        {
            UpdateEnemyStreaming();
            lastStreamingCheckTime = Time.time;
        }
    }

    /// <summary>
    /// Abilita/Disabilita i nemici in base alla loro distanza dal player
    /// </summary>
    private void UpdateEnemyStreaming()
    {
        if (spawnedEnemies.Count == 0) return;

        Vector3 playerPos = playerTransform.position;
        float loadDistanceSq = enemyLoadingDistance * enemyLoadingDistance; // Usa squared distance per performance

        var enemiesToCheck = spawnedEnemies.ToList(); // Copia per evitare modifiche durante iterazione

        foreach (GameObject enemy in enemiesToCheck)
        {
            if (enemy == null) continue;

            float distanceSq = Vector3.SqrMagnitude(enemy.transform.position - playerPos);
            bool shouldBeActive = distanceSq <= loadDistanceSq;

            if (enemy.activeSelf != shouldBeActive)
            {
                enemy.SetActive(shouldBeActive);
            }
        }
    }

    /// <summary>
    /// Inizia a spawnare nemici
    /// </summary>
    public void StartSpawning()
    {
        if (!isSpawning)
        {
            isSpawning = true;
            StartCoroutine(SpawnRoutine());
            Debug.Log($"✅ Spawner avviato: {gameObject.name}");
        }
    }

    /// <summary>
    /// Ferma lo spawning
    /// </summary>
    public void StopSpawning()
    {
        isSpawning = false;
        StopAllCoroutines();
        Debug.Log($"⏸️ Spawner fermato: {gameObject.name}");
    }

    /// <summary>
    /// Coroutine principale di spawn
    /// </summary>
    private IEnumerator SpawnRoutine()
    {
        while (isSpawning)
        {
            // Verifica se possiamo spawnare
            if (CanSpawn())
            {
                SpawnEnemy();
            }

            // Aspetta prima del prossimo spawn
            yield return new WaitForSeconds(spawnInterval);
        }
    }

    /// <summary>
    /// Verifica se possiamo spawnare un nemico
    /// </summary>
    private bool CanSpawn()
    {
        // Controlla limite massimo nemici vivi
        if (spawnedEnemies.Count >= maxEnemies)
        {
            return false;
        }

        // Controlla limite totale spawn (se non infinito)
        if (!infiniteSpawn && totalSpawned >= totalSpawnCount)
        {
            StopSpawning();
            return false;
        }

        // Controlla se player è vicino (se richiesto)
        if (onlySpawnNearPlayer && playerTransform != null)
        {
            float distance = Vector3.Distance(transform.position, playerTransform.position);
            if (distance > playerDetectionRange)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Spawna un nemico
    /// </summary>
    private void SpawnEnemy()
    {
        // Scegli nemico casuale
        GameObject enemyPrefab = enemyPrefabs[Random.Range(0, enemyPrefabs.Length)];

        // Calcola posizione spawn
        Vector3 spawnPosition = GetSpawnPosition();

        // Ottieni un nemico dal pool
        GameObject enemy = GetEnemyFromPool(enemyPrefab);

        if (enemy == null)
        {
            Debug.LogWarning($"❌ Impossibile ottenere nemico dal pool!");
            return;
        }

        // Configura posizione e abilita
        enemy.transform.position = spawnPosition;
        enemy.name = enemyPrefab.name;
        enemy.SetActive(true);

        // Aggiungi alla lista
        spawnedEnemies.Add(enemy);
        totalSpawned++;
    }

    /// <summary>
    /// Calcola posizione di spawn in base al tipo di area
    /// </summary>
    private Vector3 GetSpawnPosition()
    {
        Vector3 position = transform.position;

        switch (areaType)
        {
            case SpawnAreaType.Circle:
                // Spawna in un cerchio 2D
                Vector2 randomCircle = Random.insideUnitCircle * spawnRadius;
                position += new Vector3(randomCircle.x, 0, randomCircle.y);
                break;

            case SpawnAreaType.Sphere:
                // Spawna in una sfera 3D
                Vector3 randomSphere = Random.insideUnitSphere * spawnRadius;
                position += randomSphere;
                break;

            case SpawnAreaType.Box:
                // Spawna in un box
                float randomX = Random.Range(-spawnBoxSize.x / 2, spawnBoxSize.x / 2);
                float randomY = Random.Range(-spawnBoxSize.y / 2, spawnBoxSize.y / 2);
                float randomZ = Random.Range(-spawnBoxSize.z / 2, spawnBoxSize.z / 2);
                position += new Vector3(randomX, randomY, randomZ);
                break;

            case SpawnAreaType.SpawnPoints:
                // Spawna in un punto specifico casuale
                if (spawnPoints.Length > 0)
                {
                    Transform spawnPoint = spawnPoints[Random.Range(0, spawnPoints.Length)];
                    position = spawnPoint.position;
                }
                break;
        }

        // Aggiungi variazione altezza
        if (heightVariation > 0)
        {
            position.y += Random.Range(-heightVariation, heightVariation);
        }

        // Appoggia al terreno: la posizione finora eredita l'altezza dello spawner,
        // quindi uno spawner piazzato in alto faceva comparire i nemici a mezz'aria
        // e li faceva cadere dal cielo (#11).
        if (snapToGround)
        {
            position = SnapToGround(position);
        }

        return position;
    }

    /// <summary>
    /// Cerca il terreno sotto (e poco sopra) la posizione e ci appoggia il nemico.
    /// </summary>
    private Vector3 SnapToGround(Vector3 position)
    {
        // Si parte da sopra la posizione così il raggio prende anche i rilievi
        Vector3 origin = position + Vector3.up * groundSearchHeight;
        float maxDistance = groundSearchHeight * 2f;

        if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, maxDistance,
                            groundLayers, QueryTriggerInteraction.Ignore))
        {
            position.y = hit.point.y + groundOffset;
        }
        else
        {
            Debug.LogWarning($"⚠️ {name}: nessun terreno trovato sotto {position}, il nemico potrebbe cadere.");
        }

        return position;
    }

    /// <summary>
    /// Spawna immediatamente un nemico (chiamabile da altri script)
    /// </summary>
    public GameObject SpawnNow()
    {
        if (enemyPrefabs.Length == 0) return null;

        GameObject enemyPrefab = enemyPrefabs[Random.Range(0, enemyPrefabs.Length)];
        Vector3 spawnPosition = GetSpawnPosition();

        GameObject enemy = GetEnemyFromPool(enemyPrefab);
        if (enemy == null) return null;

        enemy.transform.position = spawnPosition;
        enemy.SetActive(true);

        spawnedEnemies.Add(enemy);
        totalSpawned++;

        return enemy;
    }

    /// <summary>
    /// Distruggi tutti i nemici spawnati (li rimette nel pool)
    /// </summary>
    public void ClearAllEnemies()
    {
        // Copia della lista perché ReturnEnemyToPool la modifica
        List<GameObject> enemiesToReturn = new List<GameObject>(spawnedEnemies);

        foreach (GameObject enemy in enemiesToReturn)
        {
            if (enemy != null)
            {
                ReturnEnemyToPool(enemy);
            }
        }

        spawnedEnemies.Clear();
        Debug.Log("🧹 Tutti i nemici sono stati rimossi e ritornati nei pool.");
    }

    /// <summary>
    /// Resetta lo spawner e la configurazione di pool
    /// </summary>
    public void Reset()
    {
        StopSpawning();
        ClearAllEnemies();
        totalSpawned = 0;

        // Reinizializza i pool
        InitializeEnemyPools();
        Debug.Log("🔄 EnemySpawner resettato completamente.");
    }

    // ═══════════════════════════════════════════════════════
    // METODI PRIVATI - OBJECT POOLING
    // ═══════════════════════════════════════════════════════

    /// <summary>
    /// Inizializza i pool di nemici all'avvio
    /// </summary>
    private void InitializeEnemyPools()
    {
        enemyPools.Clear();

        foreach (var prefab in enemyPrefabs)
        {
            if (prefab == null) continue;

            EnemyPool pool = new EnemyPool
            {
                prefab = prefab
            };

            // Crea i nemici iniziali
            for (int i = 0; i < poolSizePerEnemy; i++)
            {
                GameObject enemy = Instantiate(prefab, transform);
                enemy.name = $"{prefab.name}_Pool_{i}";
                enemy.SetActive(false); // Disabilita finché non viene usato

                pool.available.Enqueue(enemy);
                pool.createdCount++;
            }

            enemyPools[prefab] = pool;
            Debug.Log($"✅ Pool inizializzato per nemico '{prefab.name}': {poolSizePerEnemy} nemici creati");
        }
    }

    /// <summary>
    /// Ottiene un nemico dal pool (o ne crea uno nuovo se necessario)
    /// </summary>
    private GameObject GetEnemyFromPool(GameObject enemyPrefab)
    {
        if (!enemyPools.ContainsKey(enemyPrefab))
        {
            Debug.LogWarning($"❌ Pool non trovato per nemico '{enemyPrefab.name}'!");
            return null;
        }

        EnemyPool pool = enemyPools[enemyPrefab];

        // Se il pool è vuoto, crea un nuovo nemico se expansion è abilitata
        if (pool.available.Count == 0)
        {
            if (dynamicPoolExpansion)
            {
                GameObject newEnemy = Instantiate(enemyPrefab, transform);
                newEnemy.name = $"{enemyPrefab.name}_Pool_{pool.createdCount}";
                newEnemy.SetActive(false);
                pool.createdCount++;

                Debug.Log($"📈 Pool espanso per '{enemyPrefab.name}': creato nuovo nemico (totale: {pool.createdCount})");
                return newEnemy;
            }
            else
            {
                Debug.LogWarning($"⚠️ Pool esaurito per '{enemyPrefab.name}' e dynamic expansion disabilitato!");
                return null;
            }
        }

        // Ottieni dalla coda
        GameObject enemy = pool.available.Dequeue();
        pool.active.Add(enemy);

        return enemy;
    }

    /// <summary>
    /// Rimette un nemico nel pool quando muore
    /// </summary>
    private void ReturnEnemyToPool(GameObject enemy)
    {
        if (enemy == null) return;

        // Cerca il pool corretto in base al prefab
        foreach (var kvp in enemyPools)
        {
            EnemyPool pool = kvp.Value;
            if (pool.active.Contains(enemy))
            {
                pool.active.Remove(enemy);
                pool.available.Enqueue(enemy);
                enemy.SetActive(false);
                spawnedEnemies.Remove(enemy);

                Debug.Log($"🔄 Nemico '{enemy.name}' rimesso nel pool ({kvp.Value.available.Count + kvp.Value.active.Count} totali nel pool)");
                return;
            }
        }
    }

    /// <summary>
    /// Registra un nemico come morto e lo rimette nel pool
    /// Viene chiamato automaticamente dall'evento GameEvents.OnEnemyDied
    /// </summary>
    private void OnEnemyDied_Handler(Enemy enemy, Vector3 position)
    {
        if (enemy == null) return;
        ReturnEnemyToPool(enemy.gameObject);
    }

    // ═══════════════════════════════════════════════════════
    // METODI PRIVATI - SPAWN LOGIC
    // ═══════════════════════════════════════════════════════
    private void OnDrawGizmos()
    {
        if (!showDebugGizmos) return;

        Gizmos.color = gizmoColor;

        switch (areaType)
        {
            case SpawnAreaType.Circle:
                // Disegna cerchio
                DrawCircle(transform.position, spawnRadius, 32);
                break;

            case SpawnAreaType.Sphere:
                // Disegna sfera
                Gizmos.DrawWireSphere(transform.position, spawnRadius);
                break;

            case SpawnAreaType.Box:
                // Disegna box
                Gizmos.DrawWireCube(transform.position, spawnBoxSize);
                break;

            case SpawnAreaType.SpawnPoints:
                // Disegna punti spawn
                if (spawnPoints != null)
                {
                    foreach (Transform point in spawnPoints)
                    {
                        if (point != null)
                        {
                            Gizmos.DrawWireSphere(point.position, 0.5f);
                            Gizmos.DrawLine(transform.position, point.position);
                        }
                    }
                }
                break;
        }
    }

    private void DrawCircle(Vector3 center, float radius, int segments)
    {
        float angleStep = 360f / segments;
        Vector3 prevPoint = center + new Vector3(radius, 0, 0);

        for (int i = 1; i <= segments; i++)
        {
            float angle = i * angleStep * Mathf.Deg2Rad;
            Vector3 newPoint = center + new Vector3(Mathf.Cos(angle) * radius, 0, Mathf.Sin(angle) * radius);
            Gizmos.DrawLine(prevPoint, newPoint);
            prevPoint = newPoint;
        }
    }

    // ═══════════════════════════════════════════════════════
    // METODI PUBBLICI per info
    // ═══════════════════════════════════════════════════════

    public int GetAliveEnemiesCount() => spawnedEnemies.Count;
    public int GetTotalSpawnedCount() => totalSpawned;
    public bool IsSpawning() => isSpawning;

    /// <summary>
    /// Ottieni statistiche attuali dei pool
    /// </summary>
    public string GetPoolStats()
    {
        string stats = "📊 ENEMY POOL STATISTICS:\n";

        foreach (var kvp in enemyPools)
        {
            EnemyPool pool = kvp.Value;
            int totalInPool = pool.available.Count + pool.active.Count;
            stats += $"  {kvp.Key.name}: {pool.active.Count} attivi, {pool.available.Count} disponibili (totale creato: {pool.createdCount})\n";
        }

        return stats;
    }

    /// <summary>
    /// Stampa le statistiche del pool nella console
    /// </summary>
    public void LogPoolStats()
    {
        Debug.Log(GetPoolStats());
    }
}
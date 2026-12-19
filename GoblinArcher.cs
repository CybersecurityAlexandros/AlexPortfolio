using UnityEngine;
using MMOSystems;

namespace MMOSystems
{
    /// <summary>
    /// Goblin Arciere - un nemico ranged specifico
    /// Implementazione di esempio che estende RangedEnemy
    /// </summary>
    public class GoblinArcher : RangedEnemy
    {
        [Header("Stats Specifici Goblin Arciere")]
        [SerializeField] private bool useSmartTargeting = true;  // Predice movimento del player

        private int attackCount = 0;  // Numero di attacchi consecutivi

        protected override void Start()
        {
            base.Start();

            // Configurazione stats goblin arciere (override del base)
            if (GetComponent<Enemy>() != null)
            {
                Debug.Log("🏹 Goblin Arciere spawnato!");
            }
        }

        /// <summary>
        /// Il momento in cui la freccia parte.
        /// La mira, il telegrafo e il trigger dell'animazione li gestisce già
        /// AttackRoutine nella classe base: qui resta solo il tiro.
        /// </summary>
        protected override void PerformAttack()
        {
            // Calcola la direzione di tiro
            Vector3 shootPos = GetShootPosition();
            Vector3 shootDir = CalculateShootDirection();

            // Crea il proiettile (freccia)
            if (projectilePrefab != null)
            {
                GameObject proj = Instantiate(projectilePrefab, shootPos, Quaternion.identity);

                // Orienta il proiettile nella direzione di tiro
                proj.transform.rotation = Quaternion.LookRotation(shootDir);

                // Collega danno e sorgente, e segnala eventuali pezzi mancanti nel prefab
                ConfigureProjectile(proj);

                Rigidbody projRb = proj.GetComponent<Rigidbody>();
                if (projRb != null)
                {
                    projRb.linearVelocity = shootDir * projectileSpeed;
                }

                // Aggiungi un effetto particellare se possibile
                ParticleSystem particleSystem = proj.GetComponent<ParticleSystem>();
                if (particleSystem != null)
                {
                    particleSystem.Play();
                }

                Destroy(proj, 10f);

                Debug.Log($"🏹 {gameObject.name} (Goblin Arciere) spara una freccia!");
                attackCount++;
            }
            else
            {
                Debug.LogWarning("⚠️ GoblinArcher: projectilePrefab non assegnato!");
            }
        }

        /// <summary>
        /// Calcola la direzione di tiro con smart targeting (predice il movimento del player)
        /// </summary>
        private Vector3 CalculateShootDirection()
        {
            Vector3 shootPos = GetShootPosition();
            // Mira al petto: puntando all'origine del bersaglio la freccia va verso i piedi
            Vector3 targetPos = GetAimPosition();

            if (!useSmartTargeting || CurrentTargetTransform == null)
            {
                // Semplice: tira direttamente al bersaglio
                return (targetPos - shootPos).normalized;
            }

            // Smart targeting: predice dove sarà il bersaglio (player o pet, #47).
            // Funziona simmetricamente: il player di solito non ha Rigidbody (ripiega
            // sul tiro semplice come sempre), il pet sì, quindi la predizione ora
            // funziona anche contro un pet in movimento.
            Rigidbody targetRb = CurrentTargetTransform.GetComponent<Rigidbody>();
            if (targetRb != null)
            {
                // Estima il tempo di volo del proiettile
                float timeToHit = distanceToPlayer / projectileSpeed;

                // Predici la posizione del bersaglio dopo timeToHit secondi
                Vector3 predictedPos = targetPos + (targetRb.linearVelocity * timeToHit);

                return (predictedPos - shootPos).normalized;
            }

            // Fallback al tiro semplice
            return (targetPos - shootPos).normalized;
        }

        /// <summary>
        /// Override del movimento del Goblin Arciere
        /// È un po' più veloce del base
        /// </summary>
        protected override void MoveTowardsPlayer()
        {
            moveSpeed = 6f;  // Leggermente più veloce
            base.MoveTowardsPlayer();
        }

        /// <summary>
        /// I dati del Goblin Arciere per debug
        /// </summary>
        private void OnGUI()
        {
            // Debug info (puoi rimuovere se non vuoi)
            if (CurrentTargetTransform != null && GetCurrentHealth() > 0)
            {
                GUI.Label(new Rect(10, 100, 300, 100),
                    $"Goblin Arciere - Distanza: {distanceToPlayer:F1}m\n" +
                    $"Attacchi: {attackCount}\n" +
                    $"Cooldown: {(attackCooldown - (Time.time - lastAttackTime)):F1}s");
            }
        }
    }
}

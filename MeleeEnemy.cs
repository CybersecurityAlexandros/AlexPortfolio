using UnityEngine;
using MMOSystems;
using System.Runtime.CompilerServices;

namespace MMOSystems
{
    /// <summary>
    /// Comportamento condiviso da TUTTI i nemici corpo a corpo.
    ///
    /// Lo usano SkeletonWarrior, GoblinWarrior, DemonGoblinWarrior, Scorpion e
    /// AxedGolem: le differenze fra loro sono solo valori nell'Inspector
    /// (windupTime, attackRange, moveSpeed, danno), non codice diverso.
    /// Modificare questa classe cambia il comportamento di tutti e cinque.
    ///
    /// Ciclo di attacco: carica (telegrafo) → colpo → recupero.
    /// </summary>
    public class MeleeEnemy : Enemy
    {
        [Header("Stats Melee")]
        [SerializeField] private float detectionRange = 25f;
        [SerializeField] private float attackRange = 2.5f;      // Melee, quindi range ridotto
        [SerializeField] private float moveSpeed = 7f;           // Veloce rispetto ai goblin (5)
        [SerializeField] private float attackCooldown = 1.6f;    // Attacca frequentemente!

        [Header("⚠️ Telegrafo attacco")]
        [Tooltip("Quanto dura la carica prima del colpo. È la finestra in cui il giocatore può reagire.")]
        [SerializeField] private float windupTime = 0.6f;
        [Tooltip("Tempo di recupero dopo il colpo, in cui il nemico resta fermo e vulnerabile.")]
        [SerializeField] private float recoveryTime = 0.4f;
        [Tooltip("Margine extra sul range al momento dell'impatto: schivare deve richiedere tempismo, non un passetto.")]
        [SerializeField] private float hitRangeTolerance = 0.6f;

        private float lastAttackTime = 0f;
        private Rigidbody rb;
        private Animator animator;
        private AttackTelegraph telegraph;

        // Durante carica/colpo/recupero il nemico è impegnato: non insegue e non riattacca
        private bool isAttacking = false;

        protected override void Start()
        {
            base.Start();

            rb = GetComponent<Rigidbody>();
            animator = GetComponent<Animator>();
            telegraph = GetComponent<AttackTelegraph>();

            if (animator == null)
            {
                Debug.LogError($"❌ {gameObject.name} - NESSUN ANIMATOR TROVATO! Cercando nei figli...");
                animator = GetComponentInChildren<Animator>();
            }

            if (animator != null && animator.runtimeAnimatorController == null)
            {
                Debug.LogError($"❌ {gameObject.name} - Animator esiste ma il Controller è NULL! Assegnalo nell'Inspector!");
            }

            // Il riferimento al player è già impostato da Enemy.Start() (base.Start() sopra).
        }

        private void Update()
        {
            // Chiama esplicitamente Enemy.Update() — vedi il commento lì sopra sul
            // motivo per cui questo è ora indispensabile e non solo "buona pratica".
            base.Update();

            // Se morto, non fare nulla
            if (GetCurrentHealth() <= 0) return;

            // Knockback in corso: Enemy.TickHitReaction() sta già scrivendo rb.linearVelocity
            // questo stesso frame. Se continuassimo sotto, MoveTowardsPlayer/StopMoving la
            // sovrascriverebbero subito dopo e il colpo diventerebbe invisibile.
            if (IsInHitReaction) return;

            // Stordito (es. Pommel Strike): fermo, niente inseguimento né attacchi
            if (IsStaggered)
            {
                StopMoving();
                return;
            }

            // Attacco in corso: il nemico è impegnato e non può inseguire o girarsi liberamente.
            // È questo impegno a rendere la schivata una scelta vera e non un passo indietro gratis.
            // Il target resta bloccato per tutta la durata dell'attacco: non ha senso
            // ricalcolarlo mentre non ci si può comunque muovere o riattaccare.
            if (isAttacking || IsCastingAbility)
            {
                StopMoving();
                return;
            }

            // 🎯 Risolve il bersaglio dal threat table (player o pet, #47) — sostituisce
            // il vecchio controllo a distanza fisso sul solo player.
            UpdateCurrentTarget(detectionRange, Time.deltaTime);

            if (CurrentTargetTransform == null)
            {
                // Nessun bersaglio valido in range (né player né pet, o nessuno mi ha
                // ancora colpito da fuori detectionRange) — prima restava fermo per
                // sempre se il player non veniva trovato, ora pattuglia normalmente.
                SetInAggro(false);
                PatrolMovement();
                return;
            }

            SetInAggro(true);

            // Un'abilità a lungo raggio ha priorità sul chiudere la distanza: un nemico
            // melee con un'abilità ranged assegnata deve poterla lanciare da lontano,
            // non essere costretto ad arrivare prima a distanza di mischia. Controllato
            // qui, PRIMA del movimento — se restasse dentro TryAttack() (chiamato solo
            // quando già in attackRange) l'abilità a lungo raggio non scatterebbe mai.
            if (TryUseAbility())
            {
                StopMoving();
                LookAtPlayer(CurrentTargetTransform.position);
                return;
            }

            float distanceToTarget = Vector3.Distance(transform.position, CurrentTargetTransform.position);

            // Range d'attacco piccolo, quindi muoviti sempre verso il bersaglio
            if (distanceToTarget > attackRange)
            {
                MoveTowardsPlayer(CurrentTargetTransform.position);
            }
            else
            {
                // Sei nel range, attacca!
                StopMoving();
                TryAttack();
            }
            LookAtPlayer(CurrentTargetTransform.position);
        }
        /// <summary>
        /// I nemici vengono riciclati dal pool: senza questo reset, uno skeleton
        /// disattivato durante la carica tornerebbe in scena con isAttacking bloccato
        /// a true, quindi immobile e incapace di attaccare per sempre.
        /// </summary>
        private void OnDisable()
        {
            StopAllCoroutines();
            isAttacking = false;

            if (telegraph != null)
            {
                telegraph.Stop();
            }
        }

        private void MoveTowardsPlayer(Vector3 playerPos)
        {
            Vector3 direction = (playerPos - transform.position).normalized;
            direction.y = 0;
            ApplySmoothedVelocity(rb, direction * moveSpeed * MoveSpeedMultiplier);

            if (animator != null && animator.runtimeAnimatorController != null)
            {
                // Letta dalla vera velocità (ora con rampa di accelerazione) invece di un 1f
                // fisso: prima il nemico compariva già a piena velocità di corsa nello stesso
                // frame in cui iniziava a inseguire, senza alcuna transizione.
                SafeSetFloat(animator, "speed", CurrentPlanarSpeedRatio(moveSpeed));
            }
            else if (animator == null)
            {
                Debug.LogError($"❌ {gameObject.name} - ANIMATOR É NULL!");
            }
            else
            {
                Debug.LogError($"❌ {gameObject.name} - RuntimeAnimatorController é NULL!");
            }
        }
        private void StopMoving()
        {
            ApplySmoothedVelocity(rb, Vector3.zero);

            if (animator != null && animator.runtimeAnimatorController != null)
            {
                SafeSetFloat(animator, "speed", CurrentPlanarSpeedRatio(moveSpeed));
            }
        }

        /// <summary>Velocità orizzontale reale del Rigidbody, normalizzata su referenceSpeed (0..1).</summary>
        private float CurrentPlanarSpeedRatio(float referenceSpeed)
        {
            if (rb == null || referenceSpeed <= 0f) return 0f;
            Vector3 planar = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
            return Mathf.Clamp01(planar.magnitude / referenceSpeed);
        }
        private void LookAtPlayer(Vector3 playerPos)
        {
            Vector3 direction = (playerPos - transform.position).normalized;
            direction.y = 0;

            if (direction.magnitude > 0)
            {
                Quaternion rotation = Quaternion.LookRotation(direction);
                transform.rotation = Quaternion.Slerp(transform.rotation, rotation, Time.deltaTime * 5f);
            }
        }
        private void TryAttack()
        {
            // L'abilità è già stata tentata in Update() prima di arrivare qui — vedi
            // Enemy.TryUseAbility. Questo resta il solo attacco base.
            if (Time.time - lastAttackTime >= attackCooldown / AttackSpeedMultiplier)
            {
                PerformAttack();
                lastAttackTime = Time.time;
            }
        }
        private void PerformAttack()
        {
            StartCoroutine(AttackRoutine());
        }

        /// <summary>
        /// Ciclo di attacco completo: carica → colpo → recupero.
        ///
        /// La carica è la parte importante: dà al giocatore una finestra per leggere
        /// l'attacco e decidere se schivare, allontanarsi o incassare. Prima il danno
        /// arrivava senza preavviso, quindi non c'era nessuna decisione da prendere.
        /// </summary>
        private System.Collections.IEnumerator AttackRoutine()
        {
            isAttacking = true;
            StopMoving();

            // 1️⃣ CARICA — il nemico si illumina e resta fermo: è il momento di reagire
            if (telegraph != null)
            {
                telegraph.Play(windupTime);
            }

            if (animator != null && animator.runtimeAnimatorController != null)
            {
                SafeSetTrigger(animator, "attack");
            }
            else if (animator == null)
            {
                Debug.LogError($"❌ {gameObject.name} - ANIMATOR É NULL in PerformAttack!");
            }
            else
            {
                Debug.LogError($"❌ {gameObject.name} - RuntimeAnimatorController é NULL in PerformAttack!");
            }

            yield return new WaitForSeconds(windupTime);

            // 2️⃣ COLPO — il danno esce solo se il bersaglio (player o pet, #47) è ancora
            // nel raggio. La tolleranza serve a rendere la schivata una questione di
            // tempismo: un mezzo passo indietro non deve bastare a rendere il nemico
            // inoffensivo.
            // Stordito durante la carica = attacco interrotto, nessun danno
            if (CurrentTargetTransform != null && !IsStaggered)
            {
                float distanceToTarget = Vector3.Distance(transform.position, CurrentTargetTransform.position);

                if (distanceToTarget <= attackRange + hitRangeTolerance)
                {
                    float scaledDamage = GetAttackDamage();  // Usa il danno scalato per livello
                    CurrentTargetDamageable?.TakeDamage(scaledDamage);
                    Debug.Log($"💀 {gameObject.name} infligge {scaledDamage:F0} danno a {CurrentTargetTransform.name}! (Livello: {GetEnemyLevel()})");
                }
                else
                {
                    Debug.Log($"💨 {gameObject.name} - attacco schivato!");
                }
            }

            // 3️⃣ RECUPERO — resta scoperto: è la finestra in cui conviene colpirlo
            yield return new WaitForSeconds(recoveryTime);

            isAttacking = false;
        }
    }
}
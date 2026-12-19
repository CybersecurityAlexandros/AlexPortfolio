using System.Collections;
using UnityEngine;
using MMOSystems;

namespace MMOSystems
{
    /// <summary>
    /// Classe base per nemici che attaccano da distanza (arcieri, maghi, ecc)
    /// Estende Enemy per aggiungere comportamento ranged
    /// </summary>
    public class RangedEnemy : Enemy
    {
        [Header("Comportamento Ranged")]
        [SerializeField] protected float detectionRange = 30f;        // Distanza per rilevare il player
        [SerializeField] protected float preferredAttackDistance = 15f; // Distanza a cui vuole restare
        [SerializeField] protected float stoppingDistance = 1f;       // Distanza prima di fermarsi quando si muove
        [SerializeField] protected float moveSpeed = 5f;              // Velocità di movimento

        [Header("Attacco Ranged")]
        [SerializeField] protected float attackCooldown = 2f;         // Cooldown tra attacchi
        [SerializeField] protected GameObject projectilePrefab;       // Prefab del proiettile
        [SerializeField] protected Transform shootPoint;              // Punto da cui sparare (idealmente la mano)
        [SerializeField] protected float projectileSpeed = 20f;       // Velocità del proiettile

        [Header("⚠️ Telegrafo attacco")]
        [Tooltip("Durata della mira prima del tiro. È la finestra in cui il giocatore può coprirsi o rompere la linea di tiro.")]
        [SerializeField] protected float windupTime = 0.8f;
        [Tooltip("Pausa dopo il tiro, in cui l'arciere resta scoperto.")]
        [SerializeField] protected float recoveryTime = 0.3f;

        [Tooltip("Altezza di tiro usata quando shootPoint non è assegnato. A 0 il proiettile nascerebbe a terra.")]
        [SerializeField] protected float shootHeightFallback = 1.5f;

        [Header("🎯 Linea di tiro")]
        [Tooltip("Non spara se qualcosa blocca la traiettoria (muri, dislivelli, alberi).")]
        [SerializeField] protected bool requireLineOfSight = true;
        [Tooltip("Cosa può bloccare la freccia. Nemici e player NON vanno inclusi qui.")]
        [SerializeField] protected LayerMask lineOfSightBlockers = 0;
        [Tooltip("Disegna in Scene view la traiettoria di ogni tiro: rosso = bloccato, verde = libero.")]
        [SerializeField] protected bool debugDrawShots = true;

        protected float lastAttackTime = 0f;
        protected float distanceToPlayer = 0f;
        protected Rigidbody rb;

        // Animator se renderizzato
        protected Animator animator;
        protected AttackTelegraph telegraph;

        // Durante mira/tiro/recupero l'arciere è impegnato e non si riposiziona
        protected bool isAttacking = false;

        protected override void Start()
        {
            base.Start();

            rb = GetComponent<Rigidbody>();
            animator = GetComponent<Animator>();
            telegraph = GetComponent<AttackTelegraph>();

            // Il riferimento al player è già impostato da Enemy.Start() (base.Start() sopra).

            if (shootPoint == null)
            {
                // Se non è stato assegnato, usa la posizione del nemico
                Debug.LogWarning($"{gameObject.name}: shootPoint non assegnato, userò la posizione del nemico");
            }
        }

        protected virtual void FixedUpdate()
        {
            // Se morto, non fare nulla
            if (!IsAlive()) return;

            // Knockback in corso: Enemy.TickHitReaction() sta già scrivendo rb.linearVelocity
            // questo stesso frame — vedi lo stesso guard in MeleeEnemy.Update() per il motivo.
            if (IsInHitReaction) return;

            // Stordito (es. Pommel Strike): fermo, niente mira né tiri
            if (IsStaggered)
            {
                StopMoving();
                return;
            }

            // Sta mirando o si sta riprendendo: resta fermo. È questo impegno che rende
            // il tiro leggibile e schivabile invece di una sorpresa istantanea.
            // Il target resta bloccato per tutta la durata dell'attacco.
            if (isAttacking || IsCastingAbility)
            {
                StopMoving();
                LookAtPlayer();
                return;
            }

            // 🎯 Risolve il bersaglio dal threat table (player o pet, #47) — FixedUpdate
            // usa fixedDeltaTime per il decay, coerente col proprio tick.
            UpdateCurrentTarget(detectionRange, Time.fixedDeltaTime);

            if (CurrentTargetTransform == null)
            {
                // Nessun bersaglio valido — prima restava fermo per sempre se il player
                // non veniva trovato, ora pattuglia normalmente.
                SetInAggro(false);
                PatrolMovement();
                return;
            }

            SetInAggro(true);
            distanceToPlayer = Vector3.Distance(transform.position, CurrentTargetTransform.position);

            // Un'abilità a lungo raggio ha priorità sul riposizionamento: se è pronta e
            // il bersaglio è nel suo range, va lanciata subito, non solo quando si è
            // già alla preferredAttackDistance (che potrebbe essere più corta del range
            // dell'abilità). Controllato PRIMA del movimento — vedi lo stesso fix in
            // MeleeEnemy.Update() per lo stesso motivo.
            if (TryUseAbility())
            {
                StopMoving();
                LookAtPlayer();
                return;
            }

            // Decidi se muoverti o attaccare
            if (distanceToPlayer > preferredAttackDistance)
            {
                // Il bersaglio è troppo lontano, avvicinati
                MoveTowardsPlayer();
            }
            else
            {
                // Sei nella distanza ideale, attacca e rimani fermo!
                StopMoving();
                TryAttack();
            }

            // Guarda il bersaglio
            LookAtPlayer();
        }

        /// <summary>
        /// Muoviti verso il player
        /// </summary>
        protected virtual void MoveTowardsPlayer()
        {
            Vector3 direction = (CurrentTargetTransform.position - transform.position).normalized;
            direction.y = 0; // Non muoverti in verticale

            if (rb != null)
            {
                ApplySmoothedVelocity(rb, direction * moveSpeed * MoveSpeedMultiplier);
            }
            else
            {
                transform.Translate(direction * moveSpeed * MoveSpeedMultiplier * Time.fixedDeltaTime);
            }

            AnimateMovement();
        }

        /// <summary>
        /// Muoviti lontano dal player
        /// </summary>
        protected virtual void MoveAwayFromPlayer()
        {
            Vector3 direction = (transform.position - CurrentTargetTransform.position).normalized;
            direction.y = 0;

            if (rb != null)
            {
                ApplySmoothedVelocity(rb, direction * moveSpeed * MoveSpeedMultiplier);
            }
            else
            {
                transform.Translate(direction * moveSpeed * MoveSpeedMultiplier * Time.fixedDeltaTime);
            }

            AnimateMovement();
        }

        /// <summary>
        /// Ferma il movimento
        /// </summary>
        protected virtual void StopMoving()
        {
            if (rb != null)
            {
                ApplySmoothedVelocity(rb, Vector3.zero);
            }

            AnimateMovement();
        }

        /// <summary>
        /// Aggiorna i parametri Animator dalla vera velocità del Rigidbody (ora con rampa
        /// di accelerazione) invece che da un bool impostato una volta sola: isMoving resta
        /// vero anche durante la decelerazione finale, non si spegne di scatto a metà frenata.
        /// "speed" è aggiunto in più per eventuali controller futuri con blend tree — è un
        /// no-op sicuro (SafeSetFloat) su quelli che non lo dichiarano, come oggi l'arciere.
        /// </summary>
        private void AnimateMovement()
        {
            if (animator == null) return;

            float ratio = 0f;
            if (rb != null && moveSpeed > 0f)
            {
                Vector3 planar = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
                ratio = Mathf.Clamp01(planar.magnitude / moveSpeed);
            }

            SafeSetBool(animator, "isMoving", ratio > 0.05f);
            SafeSetFloat(animator, "speed", ratio);
        }

        /// <summary>
        /// Guarda il player
        /// </summary>
        protected virtual void LookAtPlayer()
        {
            if (CurrentTargetTransform == null) return;

            Vector3 lookDirection = (CurrentTargetTransform.position - transform.position).normalized;
            lookDirection.y = 0; // Non ruotare in verticale

            if (lookDirection.magnitude > 0)
            {
                Quaternion targetRotation = Quaternion.LookRotation(lookDirection);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, Time.deltaTime * 5f);
            }
        }

        /// <summary>
        /// Prova ad attaccare il player
        /// </summary>
        protected virtual void TryAttack()
        {
            // L'abilità è già stata tentata in FixedUpdate() prima di arrivare qui —
            // vedi Enemy.TryUseAbility. Questo resta il solo attacco base a proiettile.
            if (Time.time - lastAttackTime >= attackCooldown / AttackSpeedMultiplier)
            {
                // Inutile caricare un tiro che finirebbe contro una collina
                if (requireLineOfSight && !HasLineOfSightToPlayer()) return;

                lastAttackTime = Time.time;
                StartCoroutine(AttackRoutine());
            }
        }

        /// <summary>
        /// Ciclo di attacco ranged: mira → tiro → recupero.
        ///
        /// La mira è la parte che rende il nemico leggibile: prima la freccia
        /// partiva senza preavviso, quindi non c'era modo di reagire se non a caso.
        /// PerformAttack viene chiamato alla fine, quindi le sottoclassi (GoblinArcher)
        /// ereditano il telegrafo senza dover cambiare nulla.
        /// </summary>
        protected virtual IEnumerator AttackRoutine()
        {
            isAttacking = true;
            StopMoving();

            // 1️⃣ MIRA — il nemico si illumina e resta fermo
            if (telegraph != null)
            {
                telegraph.Play(windupTime);
            }

            if (animator != null)
            {
                SafeSetTrigger(animator, "attack");
            }

            yield return new WaitForSeconds(windupTime);

            // 2️⃣ TIRO — qui parte il proiettile vero e proprio
            // Stordito durante la mira = tiro interrotto
            if (IsAlive() && CurrentTargetTransform != null && !IsStaggered)
            {
                PerformAttack();
            }

            // 3️⃣ RECUPERO — resta scoperto
            yield return new WaitForSeconds(recoveryTime);

            isAttacking = false;
        }

        /// <summary>
        /// Il momento del tiro. Chiamato da AttackRoutine dopo la mira:
        /// le sottoclassi lo sovrascrivono per sparare proiettili diversi.
        /// </summary>
        protected virtual void PerformAttack()
        {
            // Crea il proiettile se hai il prefab
            if (projectilePrefab != null)
            {
                Vector3 shootPos = GetShootPosition();
                // Mira al petto, non ai piedi
                Vector3 targetPos = GetAimPosition();
                Vector3 shootDir = (targetPos - shootPos).normalized;

                GameObject proj = Instantiate(projectilePrefab, shootPos, Quaternion.LookRotation(shootDir));
                ConfigureProjectile(proj);

                Rigidbody projRb = proj.GetComponent<Rigidbody>();
                if (projRb != null)
                {
                    projRb.linearVelocity = shootDir * projectileSpeed;
                }

                // Distruggi il proiettile dopo 10 secondi se non è stato colpito
                Destroy(proj, 10f);

                Debug.Log($"🏹 {gameObject.name} spara un proiettile verso il player!");
            }
            else
            {
                // Se non hai il prefab, infliggi solo danno (tipo magia hitscan)
                Debug.Log($"⚡ {gameObject.name} attacca il player a distanza!");
            }
        }

        /// <summary>
        /// Visualizza le aree di attacco nel debug
        /// </summary>
        private void OnDrawGizmosSelected()
        {
            // Cerchio di rilevamento
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, detectionRange);

            // Cerchio di distanza preferita di attacco
            Gizmos.color = Color.green;
            Gizmos.DrawWireSphere(transform.position, preferredAttackDistance);

            // Zona troppo vicina (attacco - 2)
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, preferredAttackDistance - 2f);
        }

        /// <summary>
        /// Da dove parte il proiettile. Senza shootPoint assegnato si usa l'altezza
        /// del petto invece dell'origine del nemico, che è a terra: un proiettile
        /// nato a terra colpisce subito il terreno e sparisce senza fare nulla.
        /// </summary>
        protected Vector3 GetShootPosition()
        {
            return shootPoint != null
                ? shootPoint.position
                : transform.position + Vector3.up * shootHeightFallback;
        }

        /// <summary>
        /// Il punto a cui mirare, ricavato dal collider vero del bersaglio (player o pet, #47).
        ///
        /// Un offset fisso non funziona: l'origine di un personaggio può stare ai piedi
        /// oppure al centro, a seconda di com'è configurato il CharacterController.
        /// Qui l'origine è già all'altezza del petto (center = 0, height = 1.69), quindi
        /// aggiungere un metro faceva passare le frecce sopra la testa.
        /// Leggendo il centro del collider il bersaglio è corretto in entrambi i casi.
        /// </summary>
        protected Vector3 GetAimPosition()
        {
            if (CurrentTargetTransform == null) return transform.position;

            CharacterController cc = CurrentTargetTransform.GetComponent<CharacterController>();
            if (cc != null)
            {
                return CurrentTargetTransform.TransformPoint(cc.center);
            }

            Collider col = CurrentTargetTransform.GetComponent<Collider>();
            if (col != null)
            {
                return col.bounds.center;
            }

            // Nessun collider trovato: ripiego sull'origine così com'è
            return CurrentTargetTransform.position;
        }

        /// <summary>
        /// Controlla che la traiettoria sia libera.
        ///
        /// Serve soprattutto sui dislivelli: se l'arciere è più in alto del player,
        /// la freccia parte verso il basso e spesso incontra subito il bordo del
        /// terreno davanti a lui, sparendo senza arrivare a destinazione. Meglio
        /// non sparare affatto e riprovare, che sprecare il colpo contro una collina.
        /// </summary>
        protected bool HasLineOfSightToPlayer()
        {
            Vector3 from = GetShootPosition();
            Vector3 to = GetAimPosition();
            Vector3 dir = to - from;
            float dist = dir.magnitude;

            if (dist < 0.01f) return true;

            // Niente maschera impostata = nessun ostacolo da controllare
            RaycastHit hit = default;
            bool blocked = false;

            if (lineOfSightBlockers.value != 0)
            {
                blocked = Physics.Raycast(from, dir.normalized, out hit, dist,
                                          lineOfSightBlockers, QueryTriggerInteraction.Ignore);
            }

            if (debugDrawShots)
            {
                Debug.DrawLine(from, to, blocked ? Color.red : Color.green, 1.5f);
            }

            if (blocked)
            {
                Debug.Log($"🚧 {gameObject.name}: linea di tiro bloccata da '{hit.collider.name}'");
            }

            return !blocked;
        }

        /// <summary>
        /// Collega il proiettile appena creato al nemico che lo ha sparato.
        ///
        /// Senza questo il proiettile usa il danno fisso del suo prefab e ignora
        /// completamente lo scaling per livello del nemico. Segnala anche i pezzi
        /// mancanti: un prefab senza EnemyProjectile o senza Rigidbody sembra
        /// funzionare (l'effetto appare) ma non si muove e non fa danno.
        /// </summary>
        protected void ConfigureProjectile(GameObject proj)
        {
            if (proj == null) return;

            EnemyProjectile projectile = proj.GetComponent<EnemyProjectile>();
            if (projectile != null)
            {
                projectile.SetDamage(GetAttackDamage());
                projectile.SetSourceEnemy(this);
            }
            else
            {
                Debug.LogError($"❌ {gameObject.name}: il prefab '{proj.name}' non ha il componente EnemyProjectile, quindi non farà MAI danno.");
            }

            if (proj.GetComponent<Rigidbody>() == null)
            {
                Debug.LogError($"❌ {gameObject.name}: il prefab '{proj.name}' non ha un Rigidbody, quindi resterà fermo dov'è nato.");
            }

            if (proj.GetComponent<Collider>() == null)
            {
                Debug.LogError($"❌ {gameObject.name}: il prefab '{proj.name}' non ha un Collider, quindi non potrà colpire nulla.");
            }
        }

        /// <summary>
        /// Controlla se il nemico è ancora vivo
        /// </summary>
        protected bool IsAlive()
        {
            return GetCurrentHealth() > 0;
        }

        /// <summary>
        /// I nemici vengono riciclati dal pool: senza questo reset, un arciere
        /// disattivato mentre mira tornerebbe in scena con isAttacking bloccato
        /// a true, quindi immobile per sempre.
        /// </summary>
        protected virtual void OnDisable()
        {
            StopAllCoroutines();
            isAttacking = false;

            if (telegraph != null)
            {
                telegraph.Stop();
            }
        }
    }
}

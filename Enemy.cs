using UnityEngine;
using MMOSystems;
using System.Collections;
using System.Collections.Generic;
using System;

namespace MMOSystems
{
    /// <summary>
    /// Script per i nemici che possono dare XP e droppare oggetti
    /// Attacca questo al tuo nemico
    /// </summary>
    public class Enemy : MonoBehaviour, IInspectable
    {
        // ═══════════════════════════════════════════════════════
        // STATISTICHE DEL NEMICO
        // ═══════════════════════════════════════════════════════
        [Header("Statistiche Nemico - VALORI BASE (Livello 1)")]
        [SerializeField] private string enemyName = "Goblin";
        [SerializeField] private int enemyLevel = 1;
        [SerializeField] private float maxHealth = 50f;                  // Valore base per livello 1
        [SerializeField] protected int attackDamage = 10;                // Valore base per livello 1
        [SerializeField] private int defenseValue = 0;                  // Valore base per livello 1

        [Header("Ricompense - VALORI BASE (Livello 1)")]
        [SerializeField] private int xpReward = 25;                     // Valore base per livello 1
        [SerializeField] private int goldReward = 10;                   // Valore base per livello 1

        [Header("Level Scaling - Moltiplicatori per livello")]
        [SerializeField] private float healthPerLevel = 1.15f;          // Health cresce del 15% per livello
        [SerializeField] private float attackDamagePerLevel = 1.10f;    // ATK cresce del 10% per livello
        [SerializeField] private float defensePerLevel = 1.10f;         // DEF cresce del 10% per livello
        [SerializeField] private float xpRewardPerLevel = 1.20f;        // XP cresce del 20% per livello
        [SerializeField] private float goldRewardPerLevel = 1.15f;      // GOLD cresce del 15% per livello

        // Valori finali calcolati (dopo il scaling di livello)
        private float scaledMaxHealth;
        private float scaledAttackDamage;
        private float scaledDefense;
        private float scaledXPReward;
        private float scaledGoldReward;

        [Header("Boss Configuration")]
        [SerializeField] private bool isBoss = false;
        [SerializeField] private LootTable bossLootTable;  // Tabella di drop per boss

        [Header("Bersaglio in mischia")]
        [Tooltip("Metri di portata in più per gli attacchi in mischia del player (PlayerCombat.FindTargetsInArc) contro questo nemico. Per i nemici grossi il cui corpo visibile va oltre il collider (es. il boss a scala 3.5 con braccia e arma). 0 = nessuno. Negativo = portata ridotta (collider largo rispetto al corpo visibile). Toccarlo conta sempre come colpo (PlayerCombat.touchDistance).")]
        [SerializeField] private float meleeReachBonus = 0f;

        /// <summary>Portata extra in mischia contro questo nemico (vedi meleeReachBonus).</summary>
        public float MeleeReachBonus => meleeReachBonus;

        [Header("Loot Table")]
        [Tooltip("Tabella di drop ScriptableObject (prioritaria rispetto a possibleDrops)")]
        [SerializeField] private LootTable lootTable;
        [Tooltip("Oggetti che può droppare questo nemico (usato solo se lootTable è null)")]
        [SerializeField] private LootDrop[] possibleDrops;

        [Header("Pet System")]
        [SerializeField] private WildSoulAsset wildSoulAsset;
        [Tooltip("Percentuale della XP di questa kill condivisa col pet evocato (se c'è). Il pet cresce insieme al player, non colpendo per conto suo.")]
        [SerializeField, Range(0f, 1f)] private float petXPSharePercent = 0.5f;

        [Header("Corpo nemico")]
        [SerializeField] private float bodyDisappearDelay = 10f;  // Quanto tempo prima che il corpo sparisca se non c'è loot

        [Header("Audio")]
        [Tooltip("Suono riprodotto quando il nemico muore")]
        [SerializeField] private AudioClip deathSound;
        [Tooltip("Suono riprodotto quando il nemico prende danno")]
        [SerializeField] private AudioClip hurtSound;

        [Header("💥 Reazione al colpo")]
        [Tooltip("Altezza a cui spawnare il feedback visivo del colpo (flash/VFX), rispetto ai piedi del nemico.")]
        [SerializeField] private float hitEffectHeight = 1f;
        [Tooltip("Forza della spinta all'indietro quando incassa un colpo. 0 = nessun knockback.")]
        [SerializeField] private float hitKnockbackForce = 4f;
        [Tooltip("Per quanto tempo la spinta prevale sul movimento dell'IA.")]
        [SerializeField] private float hitKnockbackDuration = 0.15f;

        [Header("Movimento Idle (Patrol)")]
        [SerializeField] protected float idleRange = 5f;             // Range di movimento quando non è in aggro
        [SerializeField] protected float idleSpeed = 2f;             // Velocità di patrol (più lenta del combat)
        [SerializeField] protected float patrolWaitTime = 2f;        // Tempo di pausa prima di muoversi verso un nuovo punto
        [SerializeField] protected bool enablePatrol = true;         // Abilita/disabilita il patrol

        private float currentHealth;
        private bool isDead = false;  // Flag per evitare danni multipli
        private int lootDroppedCount = 0;  // Quanti loots sono stati dropati
        private float deathTime = 0f;  // Quando il nemico è morto
        private bool isInAggro = false;  // Se il nemico ha notato il player

        // Patrol
        protected Vector3 spawnPoint;                                // Posizione iniziale di spawn
        protected Vector3 patrolTarget;                              // Target di patrol corrente
        protected float lastPatrolChangeTime = 0f;                   // Quando è stato scelto l'ultimo target di patrol

        // ═══════════════════════════════════════════════════════
        // 🎯 THREAT / TARGETING (player + pet, #47)
        // ═══════════════════════════════════════════════════════
        [Header("🎯 Threat / Aggro")]
        [Tooltip("Quanta minaccia per punto di danno. 1 = puro danno.")]
        [SerializeField] private float threatPerDamage = 1f;
        [Tooltip("Minaccia persa al secondo per ogni fonte.")]
        [SerializeField] private float threatDecayPerSecond = 3f;
        [Tooltip("Il nuovo bersaglio deve superare quello attuale di questa % prima che il nemico cambi target (anti flip-flop).")]
        [SerializeField, Range(0f, 1f)] private float threatSwitchThreshold = 0.2f;

        protected Transform playerTransform;
        protected IDamageable playerDamageable;
        protected Transform petTransform;
        protected IDamageable petDamageable;

        private readonly Dictionary<GameObject, float> threatTable = new Dictionary<GameObject, float>();
        private GameObject currentThreatTargetGO;

        // ═══════════════════════════════════════════════════════
        // 💥 REAZIONE AL COLPO (hit flash / knockback)
        // ═══════════════════════════════════════════════════════
        private HitFlash hitFlash;
        private float hitReactionTimer;
        private Vector3 hitReactionVelocityXZ;

        // Stati applicati con ApplyStatus (stordito, congelato, sanguinamento...): quanti
        // crowd control sono attivi (IsStaggered finché > 0) e quali id rimuovere alla morte.
        private int activeCrowdControls;
        private readonly HashSet<string> activeStatusIds = new HashSet<string>();

        // ═══════════════════════════════════════════════════════
        // 💊 BUFF/DEBUFF (soft-target inspect panel)
        // ═══════════════════════════════════════════════════════
        // Stesso BuffManager del player (AbilityManager.Start() fa lo stesso identico
        // GetComponent-o-AddComponent) — la classe non ha nulla di specifico per il
        // player, è solo che finora veniva attaccata solo a lui. Nessuna abilità oggi
        // applica debuff ai nemici: serve solo perché EnemyInspectPanelUI abbia dove
        // leggere, per quando/se un'abilità del genere verrà aggiunta.
        private BuffManager buffManager;
        private TargetHighlight targetHighlight;

        /// <summary>
        /// Vero mentre dura la spinta da knockback: MeleeEnemy/RangedEnemy la leggono per
        /// non sovrascrivere la velocità impostata qui sotto nello stesso frame — altrimenti
        /// il loro stesso movimento (che scrive rb.linearVelocity ad ogni tick) la
        /// annullerebbe un istante dopo, rendendo il colpo invisibile.
        /// </summary>
        public bool IsInHitReaction => hitReactionTimer > 0f;
        //<summary> Enemy Ability
        public EnemyAbilityData[] abilities;
        private EnemyAbilityData currentAbility;
        private float lastAbilityTime;
        private Coroutine currentAbilityRoutine;

        /// <summary>Vero mentre il nemico sta castando un'abilità (mira/carica): usato da
        /// MeleeEnemy/RangedEnemy per restare fermi, come già fanno con isAttacking.</summary>
        public bool IsCastingAbility { get; private set; }


        /// <summary>Bersaglio attuale risolto dal threat table (o dal fallback a distanza in cold-start).</summary>
        protected Transform CurrentTargetTransform { get; private set; }
        /// <summary>IDamageable corrispondente a CurrentTargetTransform — a chi infliggere danno.</summary>
        protected IDamageable CurrentTargetDamageable { get; private set; }

        [System.Serializable]
        public class LootDrop
        {
            public Item item;
            [Range(0f, 100f)]
            public float dropChance = 50f; // Percentuale
            public int minQuantity = 1;
            public int maxQuantity = 1;
        }

        protected virtual void Awake()
        {
            // 🎯 CALCOLA LE STAT SCALATE IN BASE AL LIVELLO
            // In Awake (non Start) perché deve girare una sola volta per tutta la vita
            // dell'oggetto, anche per i nemici riciclati dall'object pool.
            CalculateScaledStats();

            // Opzionale, stesso pattern di AttackTelegraph: se il prefab non ha il
            // componente, il nemico semplicemente non lampeggia quando colpito.
            hitFlash = GetComponent<HitFlash>();

            buffManager = GetComponent<BuffManager>();
            if (buffManager == null) buffManager = gameObject.AddComponent<BuffManager>();

            // A differenza di HitFlash, ogni nemico deve poter essere evidenziato da
            // soft-target — non solo quelli con un prefab configurato apposta.
            targetHighlight = GetComponent<TargetHighlight>();
            if (targetHighlight == null) targetHighlight = gameObject.AddComponent<TargetHighlight>();
        }

        /// <summary>
        /// Reset dello stato "di vita" ad ogni (ri)attivazione del GameObject.
        /// Gira sia alla prima creazione sia ogni volta che l'object pool riattiva
        /// un nemico morto in precedenza: senza questo, un nemico riciclato torna
        /// "attivo" con isDead ancora true, collider disabilitati e HP a zero.
        /// </summary>
        private void OnEnable()
        {
            isDead = false;
            currentHealth = scaledMaxHealth;
            deathTime = 0f;
            lootDroppedCount = 0;
            isInAggro = false;
            DamageTakenMultiplier = 1f;
            MoveSpeedMultiplier = 1f;
            AttackSpeedMultiplier = 1f;

            // Salva la posizione di spawn (già aggiornata dallo spawner prima di SetActive)
            spawnPoint = transform.position;
            patrolTarget = spawnPoint;
            lastPatrolChangeTime = Time.time;

            foreach (Collider col in GetComponents<Collider>())
            {
                col.enabled = true;
            }

            Rigidbody rb = GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.isKinematic = false;
                rb.linearVelocity = Vector3.zero;
            }

            Animator animator = GetComponent<Animator>();
            if (animator == null)
            {
                animator = GetComponentInChildren<Animator>();
            }
            if (animator != null && animator.runtimeAnimatorController != null)
            {
                // Rebind riporta l'Animator allo stato di default e pulisce il trigger
                // "death"/lo stato di morte in cui era rimasto bloccato
                animator.Rebind();
                animator.Update(0f);
            }

            // 🎯 Un nemico riciclato dal pool non deve ricordarsi chi lo aveva colpito
            // nella vita precedente, né restare puntato su un target ormai morto/lontano.
            threatTable.Clear();
            currentThreatTargetGO = null;
            CurrentTargetTransform = null;
            CurrentTargetDamageable = null;

            // Un nemico riciclato non deve restare "bloccato a metà cast" né ricordare
            // il cooldown della vita precedente — stesso motivo per cui isAttacking va
            // resettato in MeleeEnemy/RangedEnemy.OnDisable.
            currentAbility = null;
            lastAbilityTime = 0f;
            currentAbilityRoutine = null;
            IsCastingAbility = false;

            // Un nemico riciclato non deve tornare in scena ancora "a metà" di un
            // knockback della vita precedente.
            hitReactionTimer = 0f;
            hitReactionVelocityXZ = Vector3.zero;

            // Il pet può già esistere quando questo nemico (ri)compare — es. riciclo dal
            // pool con un pet già evocato, o un nemico che spawna dopo il summon. Gli
            // eventi sotto coprono i cambi successivi in tempo reale.
            GameEvents.OnPetSummoned += HandlePetSummoned;
            GameEvents.OnPetRetired += HandlePetRetired;
            SyncPetReference();
        }

        private void OnDisable()
        {
            GameEvents.OnPetSummoned -= HandlePetSummoned;
            GameEvents.OnPetRetired -= HandlePetRetired;
        }

        protected virtual void Start()
        {
            // Registrati all'evento di raccolta loot (una sola volta per tutta la vita dell'oggetto)
            LootPickup.OnLootPickedUp += OnLootCollected;

            // ═══════════════════════════════════════════════════════
            // 🎮 IGNORA COLLISIONI CON IL PLAYER
            // ═══════════════════════════════════════════════════════
            // Evita che il player spinga il nemico quando cammina verso di esso
            Collider enemyCollider = GetComponent<Collider>();
            GameObject playerGO = GameObject.FindGameObjectWithTag("Player");
            if (enemyCollider != null && playerGO != null)
            {
                Collider[] playerColliders = playerGO.GetComponents<Collider>();
                foreach (Collider playerCollider in playerColliders)
                {
                    Physics.IgnoreCollision(enemyCollider, playerCollider, ignore: true);
                }
            }

            // 🎯 Riferimento al player per il threat table (#47). Una volta sola per tutta
            // la vita dell'oggetto — a differenza del pet, il player non cambia mai identità.
            if (playerGO != null)
            {
                playerTransform = playerGO.transform;
                playerDamageable = playerGO.GetComponent<IDamageable>();
            }
        }

        /// <summary>
        /// Calcola tutte le stat scalate in base al livello del nemico
        /// </summary>
        private void CalculateScaledStats()
        {
            // Se livello 1, usa i valori base senza scaling
            if (enemyLevel <= 1)
            {
                scaledMaxHealth = maxHealth;
                scaledAttackDamage = attackDamage;
                scaledDefense = defenseValue;
                scaledXPReward = xpReward;
                scaledGoldReward = goldReward;
                return;
            }

            // Calcola il moltiplicatore totale basato sul livello
            // Formula: valore_base * (moltiplicatore_per_livello ^ (livello - 1))
            scaledMaxHealth = maxHealth * Mathf.Pow(healthPerLevel, enemyLevel - 1);
            scaledAttackDamage = attackDamage * Mathf.Pow(attackDamagePerLevel, enemyLevel - 1);
            scaledDefense = defenseValue * Mathf.Pow(defensePerLevel, enemyLevel - 1);
            scaledXPReward = xpReward * Mathf.Pow(xpRewardPerLevel, enemyLevel - 1);
            scaledGoldReward = goldReward * Mathf.Pow(goldRewardPerLevel, enemyLevel - 1);

            // Assicura che i valori siano sempre positivi
            scaledMaxHealth = Mathf.Max(scaledMaxHealth, maxHealth);
        }

        private void OnDestroy()
        {
            // Deregistrati quando il nemico viene distrutto
            LootPickup.OnLootPickedUp -= OnLootCollected;
        }

        /// <summary>
        /// 🐛 Era "private void Update()": MeleeEnemy dichiara il proprio "private void
        /// Update()" (non "override", perché questo non era virtual) e in C#/Unity un
        /// metodo Update privato nella classe derivata NASCONDE quello della base agli
        /// occhi del message dispatch di Unity — che chiama SOLO il più derivato. Per
        /// ogni nemico melee (Skeleton/Goblin/DemonGoblin/Scorpion/AxedGolem) questo
        /// Update non è MAI girato: bug preesistente, i corpi senza loot non sparivano
        /// mai dopo bodyDisappearDelay. Ora è virtual e MeleeEnemy.Update() chiama
        /// base.Update() esplicitamente — necessario anche perché TickHitReaction()
        /// qui sotto (knockback da colpo) altrimenti non girerebbe sui nemici melee.
        /// </summary>
        protected virtual void Update()
        {
            // Se il nemico è morto e non ha loot pendente, fallo sparire dopo un timeout
            if (isDead && lootDroppedCount == 0 && Time.time - deathTime > bodyDisappearDelay)
            {
                Destroy(gameObject);
            }

            TickHitReaction();
        }

        /// <summary>
        /// Applica uno stato (stordito, congelato, sanguinamento...) per <paramref name="duration"/>
        /// secondi, tramite il BuffManager del nemico: icona e countdown compaiono da soli nel
        /// pannello Tab e sopra la barra vita, il VFX resta attaccato per tutta la durata.
        /// Un crowd control blocca movimento e attacchi (IsStaggered, vedi MeleeEnemy/RangedEnemy).
        /// Ritorna false sui morti e, per i crowd control, sui boss (immuni: il loro stagger
        /// da interrupt resta gestito da BossController).
        /// </summary>
        public bool ApplyStatus(StatusEffectDefinition status, float duration)
        {
            if (status == null || isDead || buffManager == null) return false;
            if (status.isCrowdControl && (isBoss || GetComponent<BossController>() != null)) return false;

            Animator animator = GetComponent<Animator>();
            activeStatusIds.Add(status.id);

            buffManager.ApplyBuff(
                id: status.id,
                displayName: status.displayName,
                icon: status.icon,
                duration: duration,
                isDebuff: true,
                onApply: () =>
                {
                    if (status.isCrowdControl)
                    {
                        activeCrowdControls++;
                        IsStaggered = true;
                    }
                    if (animator != null && !string.IsNullOrEmpty(status.animatorBool) && HasAnimatorParam(animator, status.animatorBool))
                    {
                        animator.SetBool(status.animatorBool, true);
                        // Il colpo che ha causato lo stato (es. Pommel Strike) ha appena armato
                        // "hitReact": senza questo il sussulto interrompeva subito l'animazione
                        // di stordimento. I colpi successivi durante lo stato sussultano normalmente.
                        if (HasAnimatorParam(animator, "hitReact")) animator.ResetTrigger("hitReact");
                    }
                    if (animator != null && status.freezeAnimator)
                        animator.speed = 0f;
                    // Il BuffManager chiama onExpire prima di riapplicare lo stesso stato: non si somma
                    if (status.damageTakenMultiplier > 0f)
                        DamageTakenMultiplier *= status.damageTakenMultiplier;
                    if (status.moveSpeedMultiplier > 0f)
                        MoveSpeedMultiplier *= status.moveSpeedMultiplier;
                    if (status.attackSpeedMultiplier > 0f)
                        AttackSpeedMultiplier *= status.attackSpeedMultiplier;
                },
                onExpire: () =>
                {
                    if (status.isCrowdControl)
                    {
                        activeCrowdControls = Mathf.Max(0, activeCrowdControls - 1);
                        IsStaggered = activeCrowdControls > 0;
                    }
                    if (animator != null && !string.IsNullOrEmpty(status.animatorBool) && HasAnimatorParam(animator, status.animatorBool))
                        animator.SetBool(status.animatorBool, false);
                    if (animator != null && status.freezeAnimator)
                        animator.speed = 1f;
                    if (status.damageTakenMultiplier > 0f)
                        DamageTakenMultiplier /= status.damageTakenMultiplier;
                    if (status.moveSpeedMultiplier > 0f)
                        MoveSpeedMultiplier /= status.moveSpeedMultiplier;
                    if (status.attackSpeedMultiplier > 0f)
                        AttackSpeedMultiplier /= status.attackSpeedMultiplier;
                },
                vfxPrefab: status.vfxPrefab,
                vfxOffset: status.anchorToHead ? status.vfxOffset + Vector3.up * GetLocalHeadHeight() : status.vfxOffset,
                vfxScale: status.scaleWithEnemySize ? GetSizeScale() : 1f
            );
            return true;
        }

        /// <summary>
        /// Altezza della cima della testa, in coordinate locali del nemico (per i VFX di
        /// stato "sopra la testa"): osso Head sugli umanoidi, cima del collider sugli altri.
        /// </summary>
        /// <summary>Altezza del nemico rispetto a un umanoide di 2 m (1 = taglia umana), per scalare i VFX di stato.</summary>
        private float GetSizeScale()
        {
            Collider col = GetComponentInChildren<Collider>();
            float height = col != null ? col.bounds.size.y : 2f;
            return Mathf.Clamp(height / 2f, 1f, 6f);
        }

        private float GetLocalHeadHeight()
        {
            float worldTop = transform.position.y + 2f;
            Animator animator = GetComponent<Animator>();
            Transform head = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            if (head != null)
            {
                worldTop = head.position.y + 0.15f;
            }
            else
            {
                Collider col = GetComponentInChildren<Collider>();
                if (col != null) worldTop = col.bounds.max.y;
            }
            float scaleY = Mathf.Approximately(transform.lossyScale.y, 0f) ? 1f : transform.lossyScale.y;
            return (worldTop - transform.position.y) / scaleY;
        }

        /// <summary>Toglie tutti gli stati applicati con ApplyStatus (es. alla morte).</summary>
        private void ClearStatuses()
        {
            if (buffManager == null) return;
            foreach (string id in activeStatusIds)
                buffManager.RemoveBuff(id);
            activeStatusIds.Clear();
        }

        private static bool HasAnimatorParam(Animator animator, string name)
        {
            if (animator.runtimeAnimatorController == null) return false;
            foreach (var p in animator.parameters)
                if (p.name == name) return true;
            return false;
        }

        /// <summary>
        /// Impone la velocità di knockback finché IsInHitReaction è vero. Sta qui (in Enemy,
        /// non in MeleeEnemy/RangedEnemy) perché entrambi la devono rispettare allo stesso
        /// modo, e perché MeleeEnemy/RangedEnemy in questa finestra si limitano a un return
        /// anticipato — se non scrivesse nessuno la velocità, il Rigidbody scivolerebbe
        /// all'infinito sulla spinta residua invece di fermarsi con l'IA.
        /// </summary>
        private void TickHitReaction()
        {
            if (hitReactionTimer <= 0f) return;

            hitReactionTimer -= Time.deltaTime;

            Rigidbody rb = GetComponent<Rigidbody>();
            if (rb != null && !rb.isKinematic)
            {
                rb.linearVelocity = new Vector3(hitReactionVelocityXZ.x, rb.linearVelocity.y, hitReactionVelocityXZ.z);
            }
        }

        /// <summary>
        /// Spinge il nemico in direzione opposta a chi lo ha colpito. Esclusi i boss:
        /// si muovono via NavMeshAgent, e un impulso sul Rigidbody litigherebbe con il
        /// pathing invece di fargli semplicemente "assorbire" il colpo.
        /// </summary>
        private void ApplyHitKnockback(Vector3 sourcePosition)
        {
            if (isBoss || isDead || IsInvulnerable || hitKnockbackForce <= 0f) return;
            if (GetComponent<Rigidbody>() == null) return;

            Vector3 direction = transform.position - sourcePosition;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.01f) direction = -transform.forward;
            direction.Normalize();

            hitReactionVelocityXZ = direction * hitKnockbackForce;
            hitReactionTimer = hitKnockbackDuration;
        }

        /// <summary>
        /// Spinta voluta da un'abilità (es. Brutal Kick dell'ascia a una mano): più forte e
        /// più lunga della spinta da colpo normale. Stesse esclusioni di ApplyHitKnockback
        /// (boss, morti, invulnerabili, senza Rigidbody). Ritorna false se non spinto.
        /// </summary>
        public bool Knockback(Vector3 sourcePosition, float speed, float duration)
        {
            if (isBoss || isDead || IsInvulnerable || speed <= 0f || duration <= 0f) return false;
            Rigidbody rb = GetComponent<Rigidbody>();
            if (rb == null || rb.isKinematic) return false;

            Vector3 direction = transform.position - sourcePosition;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.01f) direction = -transform.forward;
            hitReactionVelocityXZ = direction.normalized * speed;
            hitReactionTimer = duration;
            return true;
        }

        /// <summary>
        /// Feedback "ho preso un colpo": lampo sulla mesh, scintille sul punto d'impatto,
        /// piccola spinta indietro. Vale per QUALSIASI fonte di danno (player, abilità, pet):
        /// a differenza della camera shake (che ha senso solo dal punto di vista del player
        /// e resta quindi in PlayerCombat/AbilityManager), qui la reazione del nemico deve
        /// essere identica indipendentemente da chi lo ha colpito.
        /// </summary>
        private void TriggerHitReaction(GameObject source, bool playAnimation = true)
        {
            if (hitFlash != null) hitFlash.Flash();

            Vector3 effectPosition = transform.position + Vector3.up * hitEffectHeight;
            HitImpactVfx.Create(effectPosition);

            Vector3 sourcePosition = source != null ? source.transform.position : transform.position - transform.forward;
            ApplyHitKnockback(sourcePosition);

            // Prima un nemico colpito reagiva solo con flash/scintille/spinta, senza alcuna
            // risposta dell'Animator: sembrava un sacco da boxe inerte invece di un bersaglio
            // vivo. SafeSetTrigger non fa nulla sui controller che non dichiarano "hitReact"
            // (es. il boss, che ha il suo "staggered" separato in BossController).
            if (playAnimation)
            {
                SafeSetTrigger(GetComponent<Animator>(), "hitReact");
            }
        }

        /// <summary>
        /// Callback quando il loot viene raccolto
        /// </summary>
        private void OnLootCollected(LootPickup loot)
        {
            if (isDead && lootDroppedCount > 0)
            {
                lootDroppedCount--;
                Debug.Log($"Loot raccolto! Rimangono {lootDroppedCount} loots");

                // Se era l'ultimo loot, puoi far sparire il corpo
                if (lootDroppedCount == 0)
                {
                    Debug.Log($"✨ Ultimo loot raccolto! Il corpo di {enemyName} sparisce...");
                    Destroy(gameObject, 0.5f);  // Scompare subito
                }
            }
        }

        /// <summary>
        /// Se true, il nemico ignora ogni danno. Pensato per i boss: prima che l'incontro
        /// inizi davvero (musica, HP bar, porte sigillate) non deve essere possibile
        /// colpirlo. Il default è false e non tocca nessun nemico normale — è BossFight
        /// a impostarlo sul boss e a toglierlo nel momento esatto in cui l'incontro parte.
        /// </summary>
        public bool IsInvulnerable { get; set; }

        /// <summary>
        /// Moltiplicatore del danno ricevuto, prodotto degli stati attivi
        /// (StatusEffectDefinition.damageTakenMultiplier, es. Sunder = 1.25). 1 = normale.
        /// </summary>
        public float DamageTakenMultiplier { get; private set; } = 1f;

        /// <summary>Moltiplicatore della velocità d'inseguimento dagli stati attivi (es. Crippled 0.6). Letto da MeleeEnemy/RangedEnemy.</summary>
        public float MoveSpeedMultiplier { get; private set; } = 1f;

        /// <summary>Moltiplicatore della frequenza degli attacchi base dagli stati attivi (il cooldown viene diviso per questo).</summary>
        public float AttackSpeedMultiplier { get; private set; } = 1f;

        /// <summary>
        /// Vero mentre il nemico è stordito da un interrupt (Round 7: il player può
        /// interrompere un'abilità del boss a metà castaggio colpendolo abbastanza).
        /// Stesso pattern di IsInvulnerable — un property pubblico che chi guida il
        /// comportamento (es. BossController) legge per bloccare movimento/selezione
        /// abilità, senza che Enemy stesso sappia nulla di "chi" lo ha applicato.
        /// </summary>
        public bool IsStaggered { get; set; }

        /// <summary>
        /// Se falso, questo nemico non dà XP/oro/loot alla morte — pura "presenza fisica"
        /// senza ricompensa. Usato dai minion evocati dal boss (BossController.SpawnMinion):
        /// servono da ostacolo/minaccia durante il fight, non da farmare.
        /// </summary>
        public bool GrantsRewards { get; set; } = true;

        /// <summary>
        /// Il nemico riceve danno. <paramref name="source"/> è chi ha colpito (player o
        /// pet) e alimenta il threat table (#47) — resta null e viene ignorato per chi
        /// chiama senza passarlo (es. il boss, fuori scope per questa feature).
        /// </summary>
        public float TakeDamage(float damage, GameObject source = null)
        {
            return TakeDamage(damage, source, reactToHit: true);
        }

        /// <summary>
        /// Come sopra; con <paramref name="reactToHit"/> = false niente flash, scintille,
        /// knockback né animazione di reazione — per i danni nel tempo (sanguinamento):
        /// un tick non è un colpo e non deve spingere indietro il nemico a ogni secondo.
        /// Ritorna il danno davvero inflitto (dopo DamageTakenMultiplier, es. Sunder; 0 se
        /// invulnerabile o già morto): è quello da mostrare nei numeri fluttuanti.
        /// </summary>
        public float TakeDamage(float damage, GameObject source, bool reactToHit)
        {
            if (IsInvulnerable) return 0f;

            // Evita danni multipli se già morto
            if (isDead) return 0f;

            damage *= DamageTakenMultiplier;
            currentHealth -= damage;
            Debug.Log($"❤️ {enemyName} riceve {damage} danni! HP: {currentHealth}/{maxHealth}");

            // 📡 EVENTO: Notifica il sistema globale che il nemico ha subito danno
            GameEvents.InvokeEnemyDamaged(this, damage, transform.position);

            // Il trigger dell'animazione di reazione viene saltato sul colpo fatale: Die()
            // fa scattare "death" nello stesso frame, e "hitReact"+"death" in contemporanea
            // produrrebbe una transizione lampo verso la posa di reazione appena prima di
            // quella di morte. Flash/VFX/knockback restano invariati anche sul colpo fatale.
            if (reactToHit)
                TriggerHitReaction(source, playAnimation: currentHealth > 0);

            RegisterThreat(source, damage);

            if (currentHealth <= 0)
            {
                Die();
            }
            return damage;
        }

        /// <summary>
        /// Gestisci morte del nemico
        /// </summary>
        private void Die()
        {
            // Imposta il flag di morte PRIMA di fare tutto il resto
            isDead = true;
            deathTime = Time.time;

            // Stordimento/congelamento non devono restare sul corpo (VFX, Animator fermo
            // che bloccherebbe l'animazione di morte)
            ClearStatuses();

            Debug.Log($"💀 {enemyName} è stato sconfitto!");

            // Disabilita il Rigidbody per evitare che cada dentro il pavimento
            Rigidbody rb = GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.isKinematic = true;
                // Non impostare linearVelocity su body kinematico - non è supportato
                Debug.Log($"✅ {enemyName} - Rigidbody disabilitato (isKinematic = true)");
            }

            // Ferma l'animazione di movimento e triggerina la morte
            Animator animator = GetComponent<Animator>();
            if (animator == null)
            {
                animator = GetComponentInChildren<Animator>();
            }
            if (animator != null && animator.runtimeAnimatorController != null)
            {
                SafeSetFloat(animator, "speed", 0f);
                SafeSetTrigger(animator, "death");
                Debug.Log($"💀 {enemyName} - SetTrigger DEATH!");
            }

            // Disabilita il collider per evitare ulteriori interazioni
            Collider[] colliders = GetComponents<Collider>();
            foreach (var col in colliders)
            {
                col.enabled = false;
            }

            // 📡 EVENTO: Notifica il sistema globale che il nemico è morto
            // Chi ascolta? AudioManager, ParticleEffects, UIManager, ecc.
            GameEvents.InvokeEnemyDied(this, transform.position);

            // IL CORPO RIMANE VISIBILE FINCHÉ C'È LOOT DA RACCOGLIERE

            // Trova il giocatore e dai ricompense (usa GameManager per performance)
            PlayerStats player = GameManager.GetPlayerStats();
            QuestSystem questSystem = GameManager.GetQuestSystem();

            if (player != null)
            {
                if (GrantsRewards)
                {
                    // Dai XP scalato
                    player.AddXP((int)scaledXPReward);
                    Debug.Log($"✨ +{scaledXPReward:F0} XP!");

                    // Dai Oro scalato
                    player.AddGold((int)scaledGoldReward);
                    Debug.Log($"💰 +{scaledGoldReward:F0} Oro!");

                    // 🐾 Il pet cresce insieme al player, non colpendo per conto suo — ogni
                    // kill del player condivide una percentuale della sua XP col pet evocato,
                    // indipendentemente da quanto il pet abbia effettivamente partecipato.
                    if (PetManager.Instance != null && PetManager.Instance.IsPetSummoned())
                    {
                        Pet summonedPet = PetManager.Instance.GetCurrentSummonedPet();
                        int petXP = Mathf.RoundToInt(scaledXPReward * petXPSharePercent);
                        summonedPet.AddExperience(petXP);
                        Debug.Log($"🐾 Il pet guadagna {petXP} XP dalla kill del player! Livello: {summonedPet.level}");
                    }
                }
            }
            else
            {
                Debug.LogWarning("⚠️ PlayerStats non trovato! Aggiungi il componente PlayerStats al player.");
            }

            // Notifica le quest PRIMA di distruggere
            if (questSystem != null)
            {
                Debug.Log($"🔔 Notificando QuestSystem: nemico {enemyName} ucciso");
                questSystem.OnEnemyKilled(enemyName);
            }
            else
            {
                Debug.LogWarning("⚠️ QuestSystem non trovato!");
            }

            // 🎨 Effetto particellare di morte
            DeathParticleEffect.CreateDeathEffect(transform.position);

            // 🔊 Il suono di morte NON si suona più da qui.
            //
            // C'erano due strade per la stessa cosa: questa chiamata diretta, che riproduce
            // il clip globale dell'AudioManager uguale per tutti, e GameEvents.OnEnemyDied
            // (invocato più sopra) che passa dal deathSound del singolo nemico. Vinceva
            // sempre questa, quindi ogni creatura moriva con il verso del goblin e
            // assegnare un clip sul prefab non cambiava nulla (#23).
            // Ora decide solo l'handler dell'evento, che ripiega sul clip globale se il
            // nemico non ne ha uno suo.

            // 💎 DROP WILD SOUL (Pet System)
            if (GrantsRewards && wildSoulAsset != null)
            {
                float essenceRoll = UnityEngine.Random.Range(0f, 100f);
                if (essenceRoll <= wildSoulAsset.GetSoulData().wildSoulDropChance)
                {
                    // Istanza CONDIVISA per tipo di anima: creandone una nuova a ogni
                    // drop, due anime dello stesso nemico erano oggetti diversi e
                    // l'inventario non le impilava mai (#33).
                    WildSoulItem wildSoulItem = WildSoulItem.GetOrCreate(
                        wildSoulAsset,
                        ConvertPetRarityToItemRarity(wildSoulAsset.GetRarity()));

                    // Droppa a terra tramite LootPickup
                    Vector3 dropPos = transform.position + UnityEngine.Random.insideUnitSphere * 1.5f;
                    dropPos.y = Mathf.Max(dropPos.y, transform.position.y);
                    LootPickup.Create(wildSoulItem, dropPos, 1);
                    lootDroppedCount++;

                    Debug.Log($"💎 {enemyName} ha droppato Wild Soul!");
                }
            }

            // 💎 Droppa il loot a terra (non direttamente nell'inventario)
            if (GrantsRewards)
            {
                DropLootOnGround();
            }

            // Se non c'è loot, distruggi il corpo dopo il delay
            if (lootDroppedCount == 0)
            {
                Debug.Log($"Nessun loot! Il corpo sparirà in {bodyDisappearDelay} secondi");
                Destroy(gameObject, bodyDisappearDelay);
            }
            else
            {
                Debug.Log($"✨ Loot dropato! Il corpo rimarrà finché non raccogli tutto ({lootDroppedCount} items)");
            }
        }

        /// <summary>
        /// Sistema di drop casuale
        /// </summary>
        private void DropLoot(InventorySystem inventory)
        {
            if (possibleDrops == null || possibleDrops.Length == 0)
            {
                Debug.Log("Nessun loot configurato per questo nemico.");
                return;
            }

            foreach (var drop in possibleDrops)
            {
                if (drop.item == null) continue;

                // Calcola se droppa basato sulla percentuale
                float roll = UnityEngine.Random.Range(0f, 100f);
                if (roll <= drop.dropChance)
                {
                    int quantity = UnityEngine.Random.Range(drop.minQuantity, drop.maxQuantity + 1);
                    inventory.AddItem(drop.item, quantity);
                    Debug.Log($"💎 {enemyName} ha droppato {quantity}x {drop.item.itemName}!");
                }
            }
        }

        /// <summary>
        /// Droppa il loot a terra per essere raccolto dal giocatore (nuovo sistema!)
        /// Supporta LootTable ScriptableObject, nemici normali e boss
        /// </summary>
        private void DropLootOnGround()
        {
            // PRIORITÀ 1: Se c'è una LootTable, usala (funziona per tutti)
            if (lootTable != null)
            {
                List<Item> drops = isBoss && !bossLootTable ? lootTable.GetBossDrops() : lootTable.GetRandomDrops();

                foreach (var item in drops)
                {
                    if (item == null) continue;

                    // Droppa il loot a terra con offset
                    Vector3 dropPos = transform.position + UnityEngine.Random.insideUnitSphere * 1.5f;
                    dropPos.y = Mathf.Max(dropPos.y, transform.position.y);

                    LootPickup.Create(item, dropPos, 1);
                    lootDroppedCount++;
                    Debug.Log($"💎 {enemyName} ha droppato {item.itemName} (da LootTable)!");
                }
                return;
            }

            // PRIORITÀ 2: Se è un boss con una loot table apposita, usa quella
            if (isBoss && bossLootTable != null)
            {
                DropBossLoot();
                return;
            }

            // PRIORITÀ 3: Usa il sistema legacy di possibleDrops[]
            if (possibleDrops == null || possibleDrops.Length == 0)
            {
                Debug.Log("Nessun loot configurato per questo nemico.");
                return;
            }

            foreach (var drop in possibleDrops)
            {
                if (drop.item == null) continue;

                // Calcola se droppa basato sulla percentuale
                float roll = UnityEngine.Random.Range(0f, 100f);
                if (roll <= drop.dropChance)
                {
                    int quantity = UnityEngine.Random.Range(drop.minQuantity, drop.maxQuantity + 1);

                    // Droppa il loot a terra con un po' di offset
                    Vector3 dropPos = transform.position + UnityEngine.Random.insideUnitSphere * 1.5f;
                    dropPos.y = Mathf.Max(dropPos.y, transform.position.y);

                    LootPickup.Create(drop.item, dropPos, quantity);
                    lootDroppedCount++;  // Incrementa il contatore
                    Debug.Log($"💎 {enemyName} ha droppato {quantity}x {drop.item.itemName} a terra!");
                }
            }
        }

        /// <summary>
        /// Droppa il loot speciale per boss (garantito item raro/epico)
        /// </summary>
        private void DropBossLoot()
        {
            List<Item> bossDrops = bossLootTable.GetBossDrops();

            if (bossDrops == null || bossDrops.Count == 0)
            {
                Debug.LogWarning($"Boss {enemyName} non ha loot da droppare!");
                return;
            }

            foreach (var item in bossDrops)
            {
                if (item == null) continue;

                // Droppa il loot a terra con un po' di offset per boss
                Vector3 dropPos = transform.position + UnityEngine.Random.insideUnitSphere * 2f;
                dropPos.y = Mathf.Max(dropPos.y, transform.position.y);

                LootPickup.Create(item, dropPos, 1);
                lootDroppedCount++;  // Incrementa il contatore
                Debug.Log($"👑 BOSS DROP! {enemyName} ha droppato {item.itemName} a terra! (Rarità: {item.rarity})");
            }
        }

        /// <summary>
        /// Ottieni la salute corrente
        /// </summary>
        public float GetCurrentHealth() => currentHealth;

        /// <summary>
        /// Ottieni la salute massima SCALATA per livello
        /// </summary>
        public float GetMaxHealth() => scaledMaxHealth;

        /// <summary>
        /// Ottieni percentuale vita
        /// </summary>
        public float GetHealthPercent() => currentHealth / scaledMaxHealth;

        /// <summary>
        /// Ottieni il danno d'attacco SCALATO per livello
        /// </summary>
        public float GetAttackDamage() => scaledAttackDamage;

        /// <summary>
        /// Ottieni la difesa SCALATA per livello
        /// </summary>
        public float GetDefense() => scaledDefense;

        /// <summary>
        /// Ottieni l'XP ricompensa SCALATO per livello
        /// </summary>
        public float GetScaledXPReward() => scaledXPReward;

        /// <summary>
        /// Ottieni l'oro ricompensa SCALATO per livello
        /// </summary>
        public float GetScaledGoldReward() => scaledGoldReward;

        /// <summary>
        /// Ottieni il livello del nemico
        /// </summary>
        public int GetEnemyLevel() => enemyLevel;

        /// <summary>
        /// Nome da mostrare del nemico.
        ///
        /// Esisteva già come campo ed era usato in mezzo ai log e nelle quest, ma non era
        /// esposto: la targhetta sopra la testa ripiegava quindi sul nome del GameObject
        /// ripulito da "(Clone)", che è il nome del prefab, non un nome scritto per il
        /// giocatore. Se il campo è vuoto si torna a quel comportamento come ultima risorsa.
        /// </summary>
        public string GetEnemyName() =>
            string.IsNullOrWhiteSpace(enemyName)
                ? gameObject.name.Replace("(Clone)", "").Trim()
                : enemyName;

        /// <summary>
        /// Ottieni il suono di morte del nemico (per AudioManager)
        /// </summary>
        public AudioClip GetDeathSound() => deathSound;

        /// <summary>
        /// Ottieni il suono di danno del nemico (per effetti sonori)
        /// </summary>
        public AudioClip GetHurtSound() => hurtSound;

        /// <summary>
        /// Ottieni il WildSoulAsset del nemico (per il taming)
        /// </summary>
        public WildSoulAsset GetWildSoulAsset() => wildSoulAsset;

        /// <summary>
        /// Verifica se il nemico è un boss
        /// </summary>
        public bool IsBoss() => isBoss;

        // ═══════════════════════════════════════════════════════
        // 🔍 IInspectable (soft-target inspect panel)
        // ═══════════════════════════════════════════════════════
        // Wrapper sottili sui getter già esistenti — riusano lo stesso nome dove già
        // coincide (GetHealthPercent/GetAttackDamage/GetDefense/IsDead), rinominano
        // solo dove il nome originale ("Enemy...") non avrebbe senso su un'interfaccia
        // pensata anche per pet/altri giocatori in futuro.
        public string GetDisplayName() => GetEnemyName();
        public int GetLevel() => GetEnemyLevel();
        public bool IsHostile() => true;
        public BuffManager GetBuffManager() => buffManager;
        public Transform GetTransform() => transform;

        /// <summary>
        /// Verifica se il nemico è morto
        /// </summary>
        public bool IsDead() => isDead;

        /// <summary>
        /// Ripristina piena salute e stato "vivo" senza passare da morte/pool — per un
        /// rematch del boss quando è il player, non il boss, a essere stato sconfitto.
        /// </summary>
        public void ResetHealthFull()
        {
            currentHealth = scaledMaxHealth;
            isDead = false;
            threatTable.Clear();
            currentThreatTargetGO = null;
        }

        /// <summary>
        /// Verifica se il nemico ha aggro al player
        /// </summary>
        public bool IsInAggro() => isInAggro;

        /// <summary>
        /// Imposta lo stato di aggro del nemico
        /// </summary>
        public void SetInAggro(bool aggro) => isInAggro = aggro;

        // ════════════════════════════════════════════════════════════
        // 🎯 THREAT TABLE (#47 — i nemici ora possono bersagliare il pet, non solo il player)
        // ════════════════════════════════════════════════════════════

        /// <summary>
        /// Registra minaccia da una fonte (player o pet). No-op se source è null (danno
        /// "anonimo", es. dal boss) o se il danno non è positivo.
        /// </summary>
        public void RegisterThreat(GameObject source, float damage)
        {
            if (source == null || damage <= 0f) return;
            threatTable.TryGetValue(source, out float current);
            threatTable[source] = current + damage * threatPerDamage;
        }

        private void RemoveThreatSource(GameObject source)
        {
            if (source != null) threatTable.Remove(source);
            if (currentThreatTargetGO == source) currentThreatTargetGO = null;
        }

        private void DecayThreat(float deltaTime)
        {
            if (threatTable.Count == 0) return;

            // Copia le chiavi: non si può modificare il dictionary mentre lo si itera
            var keys = new List<GameObject>(threatTable.Keys);
            foreach (var key in keys)
            {
                if (key == null) { threatTable.Remove(key); continue; }

                float v = threatTable[key] - threatDecayPerSecond * deltaTime;
                if (v <= 0f) threatTable.Remove(key);
                else threatTable[key] = v;
            }
        }

        /// <summary>
        /// Player invisibile (PlayerStealth): i nemici normali non lo vedono, i boss sì.
        /// </summary>
        private bool PlayerHiddenFromMe => PlayerStealth.IsPlayerHidden && !isBoss && GetComponent<BossController>() == null;

        /// <summary>
        /// Il player è appena diventato invisibile: minaccia azzerata e bersaglio perso
        /// (come il Vanish di WoW). I boss non dimenticano nulla.
        /// </summary>
        public void ForgetPlayer()
        {
            if (!PlayerHiddenFromMe || playerTransform == null) return;
            RemoveThreatSource(playerTransform.gameObject);
            if (CurrentTargetTransform == playerTransform)
            {
                CurrentTargetTransform = null;
                CurrentTargetDamageable = null;
            }
        }

        private bool IsValidCandidate(GameObject go)
        {
            if (playerTransform != null && go == playerTransform.gameObject)
                return playerDamageable != null && !playerDamageable.IsDead && !PlayerHiddenFromMe;
            if (petTransform != null && go == petTransform.gameObject)
                return petDamageable != null && !petDamageable.IsDead;
            return false;
        }

        private (Transform, IDamageable) ResolveRefs(GameObject go)
        {
            if (playerTransform != null && go == playerTransform.gameObject)
                return (playerTransform, playerDamageable);
            if (petTransform != null && go == petTransform.gameObject)
                return (petTransform, petDamageable);
            return (null, null);
        }

        /// <summary>
        /// Risolve il bersaglio attuale dal threat table (player o pet, chi ha fatto più
        /// minaccia), con isteresi anti flip-flop e un fallback "a distanza" per il
        /// cold-start (nessuno mi ha ancora colpito). Va chiamato una volta a tick dal
        /// subclass — Update per i melee, FixedUpdate per i ranged — con il deltaTime
        /// giusto per quel loop.
        /// </summary>
        protected void UpdateCurrentTarget(float detectionRange, float deltaTime)
        {
            DecayThreat(deltaTime);

            GameObject bestGO = null;
            float bestValue = 0f;
            foreach (var kv in threatTable)
            {
                if (kv.Key == null || !IsValidCandidate(kv.Key)) continue;
                if (kv.Value > bestValue) { bestValue = kv.Value; bestGO = kv.Key; }
            }

            // Isteresi: se ho già un bersaglio dal threat table, il nuovo candidato deve
            // superarlo del threatSwitchThreshold prima che io lo molli — altrimenti un
            // pareggio quasi esatto farebbe cambiare target ad ogni singolo colpo.
            if (bestGO != null && currentThreatTargetGO != null && bestGO != currentThreatTargetGO
                && threatTable.TryGetValue(currentThreatTargetGO, out float curVal)
                && IsValidCandidate(currentThreatTargetGO))
            {
                if (bestValue < curVal * (1f + threatSwitchThreshold)) bestGO = currentThreatTargetGO;
            }

            if (bestGO != null)
            {
                currentThreatTargetGO = bestGO;
                (CurrentTargetTransform, CurrentTargetDamageable) = ResolveRefs(bestGO);
                return;
            }

            // COLD START — nessuno mi ha ancora colpito: fallback sul più vicino tra player e pet.
            currentThreatTargetGO = null;
            Transform bestT = null;
            IDamageable bestD = null;
            float bestDist = detectionRange;

            if (playerTransform != null && playerDamageable != null && !playerDamageable.IsDead && !PlayerHiddenFromMe)
            {
                float d = Vector3.Distance(transform.position, playerTransform.position);
                if (d <= bestDist) { bestDist = d; bestT = playerTransform; bestD = playerDamageable; }
            }
            if (petTransform != null && petDamageable != null && !petDamageable.IsDead)
            {
                float d = Vector3.Distance(transform.position, petTransform.position);
                if (d < bestDist) { bestDist = d; bestT = petTransform; bestD = petDamageable; }
            }

            CurrentTargetTransform = bestT;
            CurrentTargetDamageable = bestD;
        }

        /// <summary>
        /// Aggiorna il riferimento al pet attualmente evocato (se esiste ed è vivo).
        /// Chiamato ad ogni OnEnable (copre il riciclo dal pool) e dagli eventi
        /// OnPetSummoned/OnPetRetired per i cambi in tempo reale a metà combattimento.
        /// </summary>
        private void SyncPetReference()
        {
            if (PetManager.Instance != null && PetManager.Instance.IsPetSummoned())
            {
                GameObject petGO = PetManager.Instance.GetCurrentPetObject();
                petTransform = petGO != null ? petGO.transform : null;
                petDamageable = petGO != null ? petGO.GetComponent<IDamageable>() : null;
            }
            else
            {
                petTransform = null;
                petDamageable = null;
            }
        }

        private void HandlePetSummoned(Pet pet) => SyncPetReference();

        private void HandlePetRetired(Pet pet)
        {
            if (petTransform != null) RemoveThreatSource(petTransform.gameObject);
            petTransform = null;
            petDamageable = null;
        }

        // ════════════════════════════════════════════════════════════
        // 🎭 ANIMATOR — accesso sicuro ai parametri
        // ════════════════════════════════════════════════════════════

        private HashSet<string> cachedAnimatorParams;
        private Animator cachedParamsSource;

        /// <summary>
        /// Ogni nemico usa un Animator Controller diverso e non tutti dichiarano gli
        /// stessi parametri: l'arciere ha "isMoving", lo scheletro ha "speed".
        /// Chiamare SetFloat/SetBool con un parametro inesistente riempie la Console
        /// di errori a ogni frame, quindi prima controlliamo che esista davvero.
        /// L'elenco viene letto una volta sola e messo in cache.
        /// </summary>
        protected bool HasAnimParam(Animator animator, string paramName)
        {
            if (animator == null || animator.runtimeAnimatorController == null) return false;

            if (cachedAnimatorParams == null || cachedParamsSource != animator)
            {
                cachedParamsSource = animator;
                cachedAnimatorParams = new HashSet<string>();
                foreach (AnimatorControllerParameter p in animator.parameters)
                {
                    cachedAnimatorParams.Add(p.name);
                }
            }

            return cachedAnimatorParams.Contains(paramName);
        }

        protected void SafeSetFloat(Animator animator, string paramName, float value)
        {
            if (HasAnimParam(animator, paramName)) animator.SetFloat(paramName, value);
        }

        protected void SafeSetBool(Animator animator, string paramName, bool value)
        {
            if (HasAnimParam(animator, paramName)) animator.SetBool(paramName, value);
        }

        protected void SafeSetTrigger(Animator animator, string paramName)
        {
            if (HasAnimParam(animator, paramName)) animator.SetTrigger(paramName);
        }

        [Header("🏃 Accelerazione")]
        [Tooltip("Quanto rapidamente (m/s²) un nemico raggiunge la velocità di movimento target. Prima il movimento era istantaneo (0 o piena velocità, senza rampa) sia in inseguimento che in pattuglia.")]
        [SerializeField] protected float enemyAcceleration = 40f;
        [Tooltip("Quanto rapidamente (m/s²) un nemico torna a velocità zero.")]
        [SerializeField] protected float enemyDeceleration = 45f;

        /// <summary>
        /// Applica una velocità orizzontale target con una breve rampa di accelerazione/
        /// decelerazione invece di scattarci sopra istantaneamente — stessa tecnica usata
        /// per il player in PlayerMovement.HandleMovement(). La rampa è volutamente rapida
        /// (~0.15s per raggiungere piena velocità con i valori di default) per non alterare
        /// la finestra di reazione degli attacchi telegrafati o la distanza di arresto in
        /// combattimento. La componente verticale (gravità) non viene toccata.
        /// </summary>
        protected void ApplySmoothedVelocity(Rigidbody rb, Vector3 targetPlanarVelocity)
        {
            if (rb == null) return;

            Vector3 currentPlanar = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
            float maxDelta = (targetPlanarVelocity.sqrMagnitude > currentPlanar.sqrMagnitude ? enemyAcceleration : enemyDeceleration) * Time.deltaTime;
            Vector3 newPlanar = Vector3.MoveTowards(currentPlanar, targetPlanarVelocity, maxDelta);

            rb.linearVelocity = new Vector3(newPlanar.x, rb.linearVelocity.y, newPlanar.z);
        }

        /// <summary>
        /// Movimento di patrol casuale quando il nemico non è in aggro.
        /// Può essere chiamato dalle classi figlie durante l'Update quando il player non è in range
        /// </summary>
        protected virtual void PatrolMovement()
        {
            if (!enablePatrol) return;

            Rigidbody rb = GetComponent<Rigidbody>();
            Animator animator = GetComponent<Animator>();

            // Genera un nuovo target di patrol ogni patrolWaitTime secondi
            if (Time.time - lastPatrolChangeTime >= patrolWaitTime)
            {
                // Genera un punto casuale entro l'idleRange dalla posizione di spawn
                Vector3 randomOffset = UnityEngine.Random.insideUnitSphere * idleRange;
                randomOffset.y = 0; // Non muoversi verticalmente
                patrolTarget = spawnPoint + randomOffset;

                lastPatrolChangeTime = Time.time;
            }

            // Muoviti verso il patrol target
            Vector3 directionToTarget = (patrolTarget - transform.position).normalized;
            float distanceToTarget = Vector3.Distance(transform.position, patrolTarget);

            if (distanceToTarget > 0.5f) // Se non sei ancora arrivato
            {
                directionToTarget.y = 0;
                ApplySmoothedVelocity(rb, directionToTarget * idleSpeed);

                if (animator != null && animator.runtimeAnimatorController != null)
                {
                    // 0.65, non 0.5: alcuni Animator dei nemici (es. Scorpion) hanno la
                    // transizione Idle→Move su "speed > 0.5" (stretto), quindi 0.5 esatto
                    // non la fa mai scattare e il nemico resta in Idle mentre si muove.
                    SafeSetFloat(animator, "speed", 0.65f); // Walk (lento)
                    // Parametro isMoving non esiste in questo animator - omesso
                }

                // Guarda verso la direzione di movimento
                if (directionToTarget.magnitude > 0)
                {
                    Quaternion rotation = Quaternion.LookRotation(directionToTarget);
                    transform.rotation = Quaternion.Slerp(transform.rotation, rotation, Time.deltaTime * 2f);
                }
            }
            else
            {
                // Sei arrivato al target, fermati e aspetta
                ApplySmoothedVelocity(rb, Vector3.zero);

                if (animator != null && animator.runtimeAnimatorController != null)
                {
                    SafeSetFloat(animator, "speed", 0f); // Idle
                    // Parametro isMoving non esiste in questo animator - omesso
                }
            }
        }

        /// <summary>
        /// Visualizza barra vita (debug)
        /// </summary>
        /// 
        private ItemRarity ConvertPetRarityToItemRarity(PetRarity petRarity)
        {
            return petRarity switch
            {
                PetRarity.Common => ItemRarity.Common,
                PetRarity.Rare => ItemRarity.Rare,
                PetRarity.Epic => ItemRarity.Epic,
                PetRarity.Legendary => ItemRarity.Legendary,
                PetRarity.Mythical => ItemRarity.Legendary, // Mythical → Legendary (convert)
                _ => ItemRarity.Common
            };
        }
        public EnemyAbilityData GetRandomAbility()
        {
            if (abilities == null || abilities.Length == 0)
            {
                return null;
            }

            // Calcola il peso totale
            float totalWeight = 0f;
            foreach (var ability in abilities)
            {
                totalWeight += ability.GetSelectionWeight();
            }

            // Genera un numero casuale
            float randomValue = UnityEngine.Random.Range(0f, totalWeight);

            // Seleziona l'abilità
            float currentWeight = 0f;
            foreach (var ability in abilities)
            {
                currentWeight += ability.GetSelectionWeight();
                if (randomValue <= currentWeight)
                {
                    return ability;
                }
            }

            // Fallback (non dovrebbe succedere)
            return abilities[0];
        }

        /// <summary>
        /// Prova a usare un'abilità invece dell'attacco base. Chiamalo per primo dentro
        /// TryAttack() delle sottoclassi (RangedEnemy/MeleeEnemy) — ritorna true se ha
        /// avviato un'abilità (l'attacco base va saltato quel turno), false se non ce
        /// n'erano di pronte/in range (l'attacco base procede come sempre).
        /// </summary>
        protected bool TryUseAbility()
        {
            if (abilities == null || abilities.Length == 0) return false;
            if (IsCastingAbility) return false;
            if (CurrentTargetTransform == null) return false;

            // Stesso GCD del boss: currentAbility resta "in cooldown" finché non passa
            // il suo stesso tempo di ricarica dall'ultimo utilizzo.
            float timeSinceLastAbility = Time.time - lastAbilityTime;
            if (currentAbility != null && timeSinceLastAbility <= currentAbility.GetCooldown()) return false;

            EnemyAbilityData candidate = GetRandomAbility();
            if (candidate == null) return false;

            float distToTarget = Vector3.Distance(transform.position, CurrentTargetTransform.position);
            if (distToTarget > candidate.GetAttackRange()) return false;

            currentAbility = candidate;
            lastAbilityTime = Time.time;
            currentAbilityRoutine = StartCoroutine(ExecuteAbility(candidate));
            return true;
        }

        /// <summary>
        /// Cast di un'abilità nemico: animazione/particella di castaggio, attesa del
        /// castTime, poi applica l'effetto. Stessa struttura di
        /// BossController.ExecuteAbility, semplificata (niente cast bar per i nemici
        /// normali).
        /// </summary>
        private IEnumerator ExecuteAbility(EnemyAbilityData ability)
        {
            IsCastingAbility = true;

            Animator animator = GetComponent<Animator>();
            if (animator == null) animator = GetComponentInChildren<Animator>();

            if (!string.IsNullOrEmpty(ability.animationTrigger))
            {
                SafeSetTrigger(animator, ability.animationTrigger);
            }

            if (ability.castParticle != null)
            {
                Instantiate(ability.castParticle, transform.position, Quaternion.identity);
            }

            if (ability.abilitySound != null)
            {
                AudioSource.PlayClipAtPoint(ability.abilitySound, transform.position);
            }

            if (ability.GetCastTime() > 0f)
            {
                yield return new WaitForSeconds(ability.GetCastTime());
            }

            if (!IsDead() && CurrentTargetTransform != null)
            {
                if (ability.IsChargeAttack() && ability.chargePrefab != null)
                {
                    // Il bersaglio è la posizione del player nell'ISTANTE in cui parte
                    // l'abilità, non inseguita in tempo reale — stesso principio del
                    // salto del boss (BossController.ExecuteAbility).
                    Vector3 chargeTarget = CurrentTargetTransform.position;
                    Vector3 launchDir = chargeTarget - transform.position;
                    launchDir.y = 0f;
                    Quaternion launchRot = launchDir.sqrMagnitude > 0.01f ? Quaternion.LookRotation(launchDir) : transform.rotation;

                    GameObject chargeObj = Instantiate(ability.chargePrefab, transform.position, launchRot);
                    EnemyChargeAttack charger = chargeObj.GetComponent<EnemyChargeAttack>();
                    if (charger != null)
                    {
                        charger.Launch(chargeTarget, ability.chargeSpeed, ability.GetDamage(), ability.impactParticle);
                    }
                    else
                    {
                        Debug.LogWarning($"⚠️ {ability.GetName()}: chargePrefab non ha un componente EnemyChargeAttack!");
                    }
                }
                else
                {
                    float distToTarget = Vector3.Distance(transform.position, CurrentTargetTransform.position);
                    if (distToTarget <= ability.GetAttackRange())
                    {
                        CurrentTargetDamageable?.TakeDamage(ability.GetDamage());
                        ApplyEnemyAbilityStun(ability);

                        if (ability.impactParticle != null)
                        {
                            Instantiate(ability.impactParticle, CurrentTargetTransform.position, Quaternion.identity);
                        }
                    }
                }
            }

            IsCastingAbility = false;
            currentAbilityRoutine = null;
        }

        /// <summary>
        /// Storisce il player tramite BuffManager — stesso meccanismo di
        /// BossController.ApplyStun, riusato qui per le abilità dei nemici normali.
        /// Nessun effetto se l'abilità non applica stordimento, o se il bersaglio non è
        /// il player (i pet non hanno ancora supporto stordimento).
        /// </summary>
        private void ApplyEnemyAbilityStun(EnemyAbilityData ability)
        {
            if (!ability.appliesStun || ability.stunDuration <= 0f) return;
            if (CurrentTargetTransform == null) return;

            PlayerStats playerStats = CurrentTargetTransform.GetComponent<PlayerStats>();
            if (playerStats == null) return;

            BuffManager buffManager = playerStats.GetComponent<BuffManager>();
            if (buffManager == null) return;

            buffManager.ApplyBuff(
                id: "enemy_stun",
                displayName: ability.GetName(),
                icon: ability.GetStunIcon(),
                duration: ability.stunDuration,
                isDebuff: true,
                onApply: () => playerStats.SetStunned(true),
                onExpire: () => playerStats.SetStunned(false)
            );
        }
    }
}
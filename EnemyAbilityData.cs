using UnityEngine;

namespace MMOSystems
{
    /// <summary>
    /// ScriptableObject per definire un'abilità di un nemico (non-boss)
    /// </summary>
    [CreateAssetMenu(menuName = "MMO/Enemy/Ability", fileName = "NewEnemyAbility")]
    public class EnemyAbilityData : ScriptableObject
    {
        [Header("Base Info")]
        [SerializeField] private string abilityName = "New Ability";
        [TextArea(3, 5)]
        [SerializeField] private string description = "Descrizione dell'abilità";

        [Header("Combat")]
        [SerializeField] public float damage = 10f;
        [SerializeField] public float cooldown = 5f;
        [SerializeField] public float castTime = 0f;
        [SerializeField] public float attackRange = 2f;
        [SerializeField] public bool isAoE = false;
        [SerializeField] public bool isMelee = false;
        [SerializeField] public float aoeRadius = 0f;

        [Header("Status Effects")]
        [SerializeField] public bool appliesStun = false;
        [SerializeField] private Sprite stunIcon;
        [SerializeField] public float stunDuration = 0f;

        [SerializeField] public bool appliesSlow = false;
        [SerializeField] private Sprite slowIcon;
        [SerializeField] public float slowDuration = 0f;

        [SerializeField] public bool appliesBurn = false;
        [SerializeField] private Sprite burnIcon;
        [SerializeField] public float burnDuration = 0f;

        [SerializeField] public bool appliesPoison = false;
        [SerializeField] private Sprite poisonIcon;
        [SerializeField] public float poisonDuration = 0f;

        [SerializeField] public bool appliesFreeze = false;
        [SerializeField] private Sprite freezeIcon;
        [SerializeField] public float freezeDuration = 0f;

        [Header("Channeling / Spawning")]
        [SerializeField] public bool isChanneled = false;
        [SerializeField] public bool isSpawnAbility = false;

        [Header("Charge Attack (Throw Prefab)")]
        [Tooltip("Vero per un'abilità che lancia un prefab (es. lo scheletro rincorrente) verso la posizione del player al momento del cast.")]
        [SerializeField] public bool isChargeAttack = false;
        [Tooltip("Prefab da instanziare e lanciare verso il bersaglio (es. Vfx Skeleton Attack).")]
        [SerializeField] public GameObject chargePrefab;
        [SerializeField] public float chargeSpeed = 8f;

        [Header("Animation")]
        [SerializeField] public string animationTrigger = "attack";
        [SerializeField] public float animationDuration = 1f;

        [Header("Particles & Audio")]
        [SerializeField] public ParticleSystem castParticle;
        [SerializeField] public ParticleSystem impactParticle;
        [SerializeField] public AudioClip abilitySound;

        [Header("Behavior Weights")]
        [Tooltip("Peso selezionamento casuale dell'abilità (più alto = più frequente)")]
        [Range(0.1f, 10f)]
        [SerializeField] public float selectionWeight = 1f;

        // Getters pubblici
        public string GetName() => abilityName;
        public string GetDescription() => description;
        public float GetDamage() => damage;
        public float GetCooldown() => cooldown;
        public float GetCastTime() => castTime;
        public float GetAttackRange() => attackRange;
        public bool IsAoE() => isAoE;
        public bool IsMelee() => isMelee;
        public float GetAoeRadius() => aoeRadius;

        public Sprite GetStunIcon() => stunIcon;
        public Sprite GetSlowIcon() => slowIcon;
        public Sprite GetBurnIcon() => burnIcon;
        public Sprite GetPoisonIcon() => poisonIcon;
        public Sprite GetFreezeIcon() => freezeIcon;

        public bool IsChanneled() => isChanneled;
        public bool IsSpawnAbility() => isSpawnAbility;
        public bool IsChargeAttack() => isChargeAttack;
        public float GetSelectionWeight() => selectionWeight;

        private void OnValidate()
        {
            if (damage < 0) damage = 0;
            if (cooldown < 0) cooldown = 0;
            if (castTime < 0) castTime = 0;
            if (attackRange < 0) attackRange = 0;
            if (aoeRadius < 0) aoeRadius = 0;
            if (stunDuration < 0) stunDuration = 0;
            if (slowDuration < 0) slowDuration = 0;
            if (burnDuration < 0) burnDuration = 0;
            if (poisonDuration < 0) poisonDuration = 0;
            if (freezeDuration < 0) freezeDuration = 0;
            if (chargeSpeed < 0) chargeSpeed = 0;
        }
    }
}

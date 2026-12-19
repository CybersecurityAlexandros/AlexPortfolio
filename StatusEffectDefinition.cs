using UnityEngine;

namespace MMOSystems
{
    /// <summary>
    /// Come appare e cosa fa uno stato applicato a un nemico (stordito, congelato,
    /// sanguinamento...). La durata la decide chi lo applica (l'abilità); qui solo
    /// l'aspetto e le regole: icona per la UI, VFX attaccato per tutta la durata,
    /// animazione e se blocca movimento/attacchi.
    /// Applicato tramite Enemy.ApplyStatus, che passa dal BuffManager del nemico:
    /// icona e countdown compaiono da soli nel pannello Tab e sopra la barra vita.
    /// Crea: Assets > Create > MMO Systems > Status Effect
    /// </summary>
    [CreateAssetMenu(fileName = "Status_New", menuName = "MMO Systems/Status Effect")]
    public class StatusEffectDefinition : ScriptableObject
    {
        [Tooltip("Chiave del BuffManager: riapplicare lo stesso stato ne rinnova la durata invece di sommarlo.")]
        public string id = "status";
        [Tooltip("Nome mostrato al giocatore (inglese).")]
        public string displayName = "Status";
        public Sprite icon;

        [Header("Regole")]
        [Tooltip("Crowd control: il nemico non si muove e non attacca (IsStaggered). I boss ne sono immuni.")]
        public bool isCrowdControl = true;
        [Tooltip("Moltiplica il danno ricevuto finché lo stato è attivo (es. 1.25 = +25%, Sunder). 1 = nessun effetto. Vale anche sui boss se non è crowd control.")]
        public float damageTakenMultiplier = 1f;
        [Tooltip("Moltiplica la velocità di movimento in inseguimento (es. 0.6 = -40%, Crippled). 1 = nessun effetto.")]
        public float moveSpeedMultiplier = 1f;
        [Tooltip("Moltiplica la frequenza degli attacchi base (es. 0.6 = cooldown lungo 1/0.6, Crippled). 1 = nessun effetto.")]
        public float attackSpeedMultiplier = 1f;

        [Header("Aspetto")]
        [Tooltip("Effetto attaccato al nemico per tutta la durata. Vuoto = effetto generico di debuff sopra la testa.")]
        public GameObject vfxPrefab;
        [Tooltip("Se attivo, vfxOffset parte dalla cima della testa del nemico (osso Head sugli umanoidi, cima del collider sugli altri) invece che dai piedi: nemici di taglie diverse.")]
        public bool anchorToHead = false;
        [Tooltip("Posizione del VFX rispetto ai piedi del nemico (o alla testa se anchorToHead). Es. y=0 attorno ai piedi, y=0.3 appena sopra la testa.")]
        public Vector3 vfxOffset = new Vector3(0f, 0.3f, 0f);
        [Tooltip("Scala il VFX con l'altezza del nemico (riferimento: 2 m = scala 1). Per effetti attorno al corpo, es. il ghiaccio su un golem di 10 m.")]
        public bool scaleWithEnemySize = false;
        [Tooltip("Parametro bool dell'Animator da accendere per la durata (es. \"stunned\"). Ignorato se il controller non lo ha.")]
        public string animatorBool = "";
        [Tooltip("Blocca completamente l'animazione (congelamento).")]
        public bool freezeAnimator = false;
    }
}

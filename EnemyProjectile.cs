using UnityEngine;
using MMOSystems;

namespace MMOSystems
{
    /// <summary>
    /// Proiettile sparato da nemici ranged
    /// Infligge danno a qualsiasi IDamageable colpisca (player o pet, #47)
    /// </summary>
    public class EnemyProjectile : MonoBehaviour
    {
        [SerializeField] private float damage = 15f;
        [SerializeField] private float lifetime = 10f;
        [SerializeField] private ParticleSystem hitParticles;  // Effetto particellare all'impatto

        private Vector3 startPos;
        private float spawnTime;
        private Enemy sourceEnemy;  // Quale nemico ha sparato questo

        private void Start()
        {
            startPos = transform.position;
            spawnTime = Time.time;

            // Distruggi il proiettile dopo lifetime secondi
            Destroy(gameObject, lifetime);
        }

        private void OnTriggerEnter(Collider other)
        {
            // I volumi di gioco (aree di aggro, raggio di raccolta loot, checkpoint...)
            // non devono fermare la freccia: la attraversa e prosegue.
            if (other.isTrigger) return;

            HandleContact(other.gameObject);
        }

        private void OnCollisionEnter(Collision collision)
        {
            // Alternativa con physics collision se il collider non è un trigger
            HandleContact(collision.gameObject);
        }

        /// <summary>
        /// Decide cosa fare al contatto.
        ///
        /// Prima si basava sui tag "Obstacle" e "Ground": "Obstacle" non esiste nel
        /// progetto, quindi CompareTag lanciava un errore a ogni colpo, e qualsiasi
        /// oggetto senza tag veniva attraversato senza fermare il proiettile.
        /// Ora la regola è esplicita e non dipende da tag da ricordarsi di assegnare.
        ///
        /// Il bersaglio era prima ristretto al solo tag "Player" (#47): il pet è
        /// "Untagged", quindi una freccia lo attraversava come se fosse aria e cadeva a
        /// colpire il terreno oltre. Ora qualsiasi IDamageable — player o pet — ferma e
        /// subisce il colpo, indipendentemente da chi l'arciere avesse davvero puntato:
        /// fisicamente corretto, e un pet in mezzo alla traiettoria ora la blocca per davvero.
        /// </summary>
        private void HandleContact(GameObject hit)
        {
            // 1️⃣ Chi ha sparato: la freccia nasce dentro il suo collider, se la
            // fermasse qui non partirebbe mai
            if (sourceEnemy != null && hit.transform.IsChildOf(sourceEnemy.transform))
            {
                return;
            }

            // 2️⃣ Altri nemici e altri proiettili: si attraversano, niente fuoco amico
            if (hit.GetComponentInParent<Enemy>() != null) return;
            if (hit.GetComponentInParent<EnemyProjectile>() != null) return;

            // 3️⃣ Il bersaglio: chiunque implementi IDamageable (player o pet)
            IDamageable damageable = hit.GetComponentInParent<IDamageable>();
            if (damageable != null)
            {
                HitTarget(damageable, hit);
                return;
            }

            // 4️⃣ Tutto il resto è scenario solido: la freccia si ferma qui
            HitObject(hit);
        }

        /// <summary>
        /// Colpisci un bersaglio (player o pet, #47)
        /// </summary>
        private void HitTarget(IDamageable target, GameObject hitObject)
        {
            Debug.Log($"🏹 Proiettile ha colpito {hitObject.name}! Danno: {damage}");

            // Applica il danno direttamente
            target.TakeDamage(damage);

            // Mostra danno fluttuante sul bersaglio
            Vector3 hitPos = hitObject.transform.position + Vector3.up * 0.5f;
            FloatingDamageNumber.Create(damage, hitPos, FloatingNumberType.NORMAL_DAMAGE);

            Debug.Log($"💥 {hitObject.name} ha preso {damage} danno da proiettile!");

            // Effetto particellare
            if (hitParticles != null)
            {
                ParticleSystem effect = Instantiate(hitParticles, transform.position, Quaternion.identity);
                Destroy(effect.gameObject, 2f);
            }

            // Suono d'impatto
            // AudioManager.Instance.PlayEnemyAttackSound();

            // Distruggi il proiettile
            Destroy(gameObject);
        }

        /// <summary>
        /// Colpisci un ostacolo
        /// </summary>
        private void HitObject(GameObject obj)
        {
            Debug.Log($"🏹 Proiettile ha colpito: {obj.name}");

            // Effetto particellare
            if (hitParticles != null)
            {
                ParticleSystem effect = Instantiate(hitParticles, transform.position, Quaternion.identity);
                Destroy(effect.gameObject, 2f);
            }

            // Distruggi il proiettile
            Destroy(gameObject);
        }

        /// <summary>
        /// Imposta il nemico che ha sparato (per tracking)
        /// </summary>
        public void SetSourceEnemy(Enemy enemy)
        {
            sourceEnemy = enemy;
        }

        /// <summary>
        /// Imposta il danno del proiettile
        /// </summary>
        public void SetDamage(float newDamage)
        {
            damage = newDamage;
        }
    }
}

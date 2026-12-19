using UnityEngine;

namespace MMOSystems
{
    /// <summary>
    /// Crea effetti particellari quando il nemico muore
    /// </summary>
    public class DeathParticleEffect : MonoBehaviour
    {
        [Header("Particelle")]
        [SerializeField] private int particleCount = 20;        // Numero di particelle
        [SerializeField] private float explosionForce = 10f;    // Forza dell'esplosione
        [SerializeField] private float explosionRadius = 2f;    // Raggio dell'esplosione
        [SerializeField] private float lifetime = 1.5f;         // Durata delle particelle

        [Header("Particles Color")]
        [SerializeField] private Color startColor = Color.red;
        [SerializeField] private Color endColor = Color.yellow;

        [Header("Animazione")]
        [SerializeField] private float scaleStart = 1f;
        [SerializeField] private float scaleEnd = 0.1f;
        [SerializeField] private AnimationCurve scaleCurve = AnimationCurve.EaseInOut(0, 1, 1, 0);

        private ParticleSystem particles;

        /// <summary>
        /// Inizializza il ParticleSystem (chiamato esplicitamente)
        /// </summary>
        private void InitializeParticleSystem()
        {
            // Se non esiste un ParticleSystem, creane uno
            particles = GetComponent<ParticleSystem>();
            if (particles == null)
            {
                // Crea il particle system se non esiste
                particles = gameObject.AddComponent<ParticleSystem>();
                SetupParticleSystem();
            }
        }

        private void Start()
        {
            // Se non è ancora inizializzato, inizializza
            if (particles == null)
            {
                InitializeParticleSystem();
            }
        }

        /// <summary>
        /// Configura il ParticleSystem
        /// </summary>
        private void SetupParticleSystem()
        {
            var main = particles.main;
            main.startLifetime = lifetime;
            main.startLifetimeMultiplier = 1f;
            main.startSize = 0.5f;
            main.startColor = startColor;
            main.maxParticles = particleCount * 2;

            var emission = particles.emission;
            emission.enabled = false; // Non emettiamo continuamente

            var velocityModule = particles.velocityOverLifetime;
            velocityModule.enabled = true;
            velocityModule.x = new ParticleSystem.MinMaxCurve(-2, 2);
            velocityModule.y = new ParticleSystem.MinMaxCurve(-2, 2);
            velocityModule.z = new ParticleSystem.MinMaxCurve(-2, 2);

            var sizeOverLife = particles.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(scaleStart, scaleEnd);

            // Renderer
            var renderer = particles.GetComponent<ParticleSystemRenderer>();
            if (renderer != null)
            {
                renderer.renderMode = ParticleSystemRenderMode.Billboard;
            }
        }

        /// <summary>
        /// Genera le particelle di morte
        /// </summary>
        public void PlayDeathEffect(Vector3 position)
        {
            transform.position = position;

            // Particelle esplosione
            for (int i = 0; i < particleCount; i++)
            {
                Vector3 randomDir = Random.onUnitSphere;
                float randomMagnitude = Random.Range(0.5f, 1f);
                Vector3 velocity = randomDir * explosionForce * randomMagnitude;

                // Emetti una particella
                ParticleSystem.EmitParams emitParams = new ParticleSystem.EmitParams();
                emitParams.velocity = velocity;
                particles.Emit(emitParams, 1);
            }

            // Distruggi il GameObject dopo la durata
            Destroy(gameObject, lifetime + 0.5f);
        }

        /// <summary>
        /// Helper statico per creare l'effetto
        /// </summary>
        public static void CreateDeathEffect(Vector3 position)
        {
            GameObject effectGO = new GameObject("DeathEffect");
            effectGO.transform.position = position;

            DeathParticleEffect effect = effectGO.AddComponent<DeathParticleEffect>();
            effect.InitializeParticleSystem();  // Inizializza PRIMA di usare
            effect.PlayDeathEffect(position);
        }
    }
}

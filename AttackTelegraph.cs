using System.Collections;
using UnityEngine;

namespace MMOSystems
{
    /// <summary>
    /// Il "tell" visivo che avvisa il giocatore di un attacco in arrivo.
    ///
    /// Senza questo il combattimento non ha contromosse: il nemico colpisce senza
    /// preavviso, quindi le uniche strategie possibili sono scappare all'infinito
    /// o incassare e picchiare (problemi #19 e #55 del playtest).
    ///
    /// Non serve nessun asset: colora le mesh del nemico durante la carica usando
    /// un MaterialPropertyBlock, così non crea copie di materiali e non sporca
    /// gli asset condivisi.
    /// </summary>
    public class AttackTelegraph : MonoBehaviour
    {
        [Header("🎨 Aspetto")]
        [SerializeField] private Color telegraphColor = new Color(1f, 0.35f, 0.1f);
        [Tooltip("Quante pulsazioni al secondo durante la carica.")]
        [SerializeField] private float pulsesPerSecond = 4f;
        [Tooltip("Intensità massima della tinta, 0 = invisibile, 1 = colore pieno.")]
        [Range(0f, 1f)]
        [SerializeField] private float maxIntensity = 0.85f;

        [Header("🔊 Audio")]
        [SerializeField] private AudioClip windupSound;
        [Range(0f, 1f)]
        [SerializeField] private float windupVolume = 0.7f;

        [Header("🎯 Renderer")]
        [Tooltip("Lasciare vuoto per prendere automaticamente tutte le mesh figlie.")]
        [SerializeField] private Renderer[] targetRenderers;

        private MaterialPropertyBlock propertyBlock;
        private AudioSource audioSource;
        private Coroutine running;

        // URP usa _BaseColor, molti shader più vecchi usano _Color: rileviamo quale esiste
        private static readonly int BaseColorID = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorID = Shader.PropertyToID("_Color");
        private int colorPropertyID;
        private bool hasColorProperty;

        private Color[] originalColors;

        // Colore usato dalla pulsazione in corso. Di norma è telegraphColor, ma Play()
        // può sovrascriverlo per una singola chiamata (es. il colore di fase del boss,
        // #59) senza toccare il campo dell'Inspector condiviso da tutte le altre.
        private Color activeColor;

        private void Awake()
        {
            if (targetRenderers == null || targetRenderers.Length == 0)
            {
                targetRenderers = GetComponentsInChildren<Renderer>();
            }

            propertyBlock = new MaterialPropertyBlock();
            audioSource = GetComponent<AudioSource>();

            ResolveColorProperty();
            CacheOriginalColors();
            activeColor = telegraphColor;
        }

        /// <summary>
        /// Capisce quale proprietà colore supporta lo shader del nemico
        /// </summary>
        private void ResolveColorProperty()
        {
            foreach (Renderer r in targetRenderers)
            {
                if (r == null || r.sharedMaterial == null) continue;

                if (r.sharedMaterial.HasProperty(BaseColorID))
                {
                    colorPropertyID = BaseColorID;
                    hasColorProperty = true;
                    return;
                }
                if (r.sharedMaterial.HasProperty(ColorID))
                {
                    colorPropertyID = ColorID;
                    hasColorProperty = true;
                    return;
                }
            }

            hasColorProperty = false;
            Debug.LogWarning($"⚠️ {name}: nessuna proprietà _BaseColor/_Color trovata, il telegraph resterà solo sonoro.");
        }

        private void CacheOriginalColors()
        {
            originalColors = new Color[targetRenderers.Length];
            if (!hasColorProperty) return;

            for (int i = 0; i < targetRenderers.Length; i++)
            {
                Renderer r = targetRenderers[i];
                originalColors[i] = (r != null && r.sharedMaterial != null && r.sharedMaterial.HasProperty(colorPropertyID))
                    ? r.sharedMaterial.GetColor(colorPropertyID)
                    : Color.white;
            }
        }

        // ════════════════════════════════════════════════════════════
        // ▶️ API
        // ════════════════════════════════════════════════════════════

        /// <summary>
        /// Avvia il tell per la durata della carica. overrideColor è facoltativo: senza,
        /// usa il telegraphColor dell'Inspector come sempre — passarlo (es. il phaseColor
        /// di una BossPhase, #59) tinge solo questa chiamata, senza toccare il campo
        /// condiviso da tutti gli altri usi di questo stesso componente.
        /// </summary>
        public void Play(float duration, Color? overrideColor = null)
        {
            if (running != null) StopCoroutine(running);

            if (windupSound != null && audioSource != null)
            {
                audioSource.PlayOneShot(windupSound, windupVolume);
            }

            activeColor = overrideColor ?? telegraphColor;
            running = StartCoroutine(PulseRoutine(duration));
        }

        /// <summary>
        /// Interrompe il tell e ripristina i colori originali (es. nemico stordito o morto)
        /// </summary>
        public void Stop()
        {
            if (running != null)
            {
                StopCoroutine(running);
                running = null;
            }
            ResetColors();
        }

        private void OnDisable()
        {
            // Il pooling riusa i nemici: senza questo tornerebbero in scena ancora colorati
            running = null;
            ResetColors();
        }

        // ════════════════════════════════════════════════════════════
        // 🎬 EFFETTO
        // ════════════════════════════════════════════════════════════

        private IEnumerator PulseRoutine(float duration)
        {
            if (!hasColorProperty)
            {
                yield return new WaitForSeconds(duration);
                running = null;
                yield break;
            }

            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;

                // Pulsa, e diventa più intenso avvicinandosi al colpo: il giocatore
                // legge sia "sta caricando" sia "sta per partire"
                float progress = Mathf.Clamp01(elapsed / duration);
                float pulse = (Mathf.Sin(elapsed * pulsesPerSecond * Mathf.PI * 2f) + 1f) * 0.5f;
                float intensity = pulse * maxIntensity * Mathf.Lerp(0.4f, 1f, progress);

                ApplyTint(intensity);
                yield return null;
            }

            ResetColors();
            running = null;
        }

        private void ApplyTint(float intensity)
        {
            for (int i = 0; i < targetRenderers.Length; i++)
            {
                Renderer r = targetRenderers[i];
                if (r == null) continue;

                r.GetPropertyBlock(propertyBlock);
                propertyBlock.SetColor(colorPropertyID, Color.Lerp(originalColors[i], activeColor, intensity));
                r.SetPropertyBlock(propertyBlock);
            }
        }

        private void ResetColors()
        {
            if (!hasColorProperty || targetRenderers == null || propertyBlock == null) return;

            for (int i = 0; i < targetRenderers.Length; i++)
            {
                Renderer r = targetRenderers[i];
                if (r == null) continue;

                r.GetPropertyBlock(propertyBlock);
                propertyBlock.SetColor(colorPropertyID, originalColors[i]);
                r.SetPropertyBlock(propertyBlock);
            }
        }
    }
}

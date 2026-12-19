using System.Collections;
using UnityEngine;

namespace MMOSystems
{
    /// <summary>
    /// Breve lampo sulla mesh quando il nemico subisce danno. Stessa tecnica di
    /// MaterialPropertyBlock di AttackTelegraph (nessuna copia di materiali, niente
    /// sporca gli asset condivisi), ma per il danno RICEVUTO invece che per il windup
    /// di un attacco in uscita — i due segnali non devono sembrare uguali, quindi restano
    /// due componenti separati anche se la tecnica è identica.
    ///
    /// Opzionale come AttackTelegraph: un nemico senza questo componente semplicemente
    /// non lampeggia (Enemy fa il null-check prima di chiamare Flash()).
    /// </summary>
    public class HitFlash : MonoBehaviour
    {
        [Header("🎨 Aspetto")]
        [SerializeField] private Color flashColor = Color.white;
        [SerializeField] private float flashDuration = 0.12f;

        [Header("🎯 Renderer")]
        [Tooltip("Lasciare vuoto per prendere automaticamente tutte le mesh figlie.")]
        [SerializeField] private Renderer[] targetRenderers;

        private MaterialPropertyBlock propertyBlock;
        private Coroutine running;

        private static readonly int BaseColorID = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorID = Shader.PropertyToID("_Color");
        private int colorPropertyID;
        private bool hasColorProperty;

        private Color[] originalColors;

        private void Awake()
        {
            if (targetRenderers == null || targetRenderers.Length == 0)
            {
                targetRenderers = GetComponentsInChildren<Renderer>();
            }

            propertyBlock = new MaterialPropertyBlock();

            ResolveColorProperty();
            CacheOriginalColors();
        }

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

        /// <summary>Fa lampeggiare la mesh e la riporta al colore originale in flashDuration secondi.</summary>
        public void Flash()
        {
            if (!hasColorProperty) return;

            if (running != null) StopCoroutine(running);
            running = StartCoroutine(FlashRoutine());
        }

        private void OnDisable()
        {
            // Pooling: un nemico riciclato non deve tornare in scena ancora lampeggiante
            running = null;
            ResetColors();
        }

        private IEnumerator FlashRoutine()
        {
            float elapsed = 0f;

            while (elapsed < flashDuration)
            {
                float intensity = 1f - Mathf.Clamp01(elapsed / flashDuration);
                ApplyTint(intensity);
                elapsed += Time.deltaTime;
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
                propertyBlock.SetColor(colorPropertyID, Color.Lerp(originalColors[i], flashColor, intensity));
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

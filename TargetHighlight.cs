using System.Collections.Generic;
using UnityEngine;

namespace MMOSystems
{
    /// <summary>
    /// Contorno colorato intorno alla sagoma del nemico mentre è il soft-target
    /// selezionato (TargetInspector) — tecnica "inverted hull", stile il bordo rosso di
    /// League of Legends al passaggio del mouse: per ogni Renderer del nemico (skinned o
    /// statico) crea un duplicato con lo shader MMOSystems/Outline, che disegna solo il
    /// guscio estruso lungo le normali (Cull Front nello shader). I duplicati
    /// SkinnedMeshRenderer condividono lo stesso array di bones dell'originale, quindi si
    /// deformano in modo identico ad ogni frame di animazione senza bisogno di
    /// risincronizzarli manualmente.
    ///
    /// A differenza della vecchia tinta via MaterialPropertyBlock (prima versione di
    /// questo stesso script), qui non si tocca il materiale/colore del renderer
    /// originale: è un secondo set di mesh completamente separato, quindi non serve
    /// nessuna logica di priorità con AttackTelegraph/HitFlash — restano libere di
    /// tingere la mesh vera esattamente come già facevano, senza contendersi nulla.
    /// </summary>
    public class TargetHighlight : MonoBehaviour
    {
        [Header("🎯 Aspetto")]
        [SerializeField] private Color outlineColor = new Color(1f, 0.15f, 0.15f);
        [SerializeField] private float outlineWidth = 0.015f;

        private static Shader outlineShader;
        private Material outlineMaterial;

        private readonly List<GameObject> outlineObjects = new List<GameObject>();
        private bool isHighlighted;
        private bool built;

        private void Awake()
        {
            if (outlineShader == null) outlineShader = Shader.Find("MMOSystems/Outline");
        }

        /// <summary>Accende/spegne il contorno — chiamato da EnemyInspectPanelUI al cambio di bersaglio.</summary>
        public void SetHighlighted(bool highlighted)
        {
            if (isHighlighted == highlighted) return;
            isHighlighted = highlighted;

            if (highlighted && !built) BuildOutlineRenderers();
            SetOutlineVisible(highlighted);
        }

        private void OnDisable()
        {
            // Pooling: un nemico riciclato non deve tornare in scena col contorno acceso
            isHighlighted = false;
            SetOutlineVisible(false);
        }

        private void OnDestroy()
        {
            foreach (GameObject go in outlineObjects)
            {
                if (go != null) Destroy(go);
            }
        }

        /// <summary>
        /// Costruita una sola volta per istanza (anche attraverso i riciclo dal pool: il
        /// componente non viene distrutto, solo disattivato) — creare/distruggere le mesh
        /// duplicate ad ogni selezione sarebbe inutile lavoro ripetuto.
        /// </summary>
        private void BuildOutlineRenderers()
        {
            if (outlineShader == null)
            {
                Debug.LogWarning($"⚠️ TargetHighlight ({gameObject.name}): shader MMOSystems/Outline non trovato, nessun contorno.");
                built = true;
                return;
            }

            outlineMaterial = new Material(outlineShader);
            outlineMaterial.SetColor("_OutlineColor", outlineColor);
            outlineMaterial.SetFloat("_OutlineWidth", outlineWidth);

            foreach (SkinnedMeshRenderer smr in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                GameObject outlineGO = new GameObject(smr.gameObject.name + "_Outline");
                outlineGO.transform.SetParent(smr.transform, false);

                SkinnedMeshRenderer outlineRenderer = outlineGO.AddComponent<SkinnedMeshRenderer>();
                outlineRenderer.sharedMesh = smr.sharedMesh;
                outlineRenderer.bones = smr.bones;
                outlineRenderer.rootBone = smr.rootBone;
                outlineRenderer.material = outlineMaterial;
                outlineRenderer.updateWhenOffscreen = smr.updateWhenOffscreen;

                outlineObjects.Add(outlineGO);
            }

            foreach (MeshRenderer mr in GetComponentsInChildren<MeshRenderer>(true))
            {
                MeshFilter sourceFilter = mr.GetComponent<MeshFilter>();
                if (sourceFilter == null || sourceFilter.sharedMesh == null) continue;

                GameObject outlineGO = new GameObject(mr.gameObject.name + "_Outline");
                outlineGO.transform.SetParent(mr.transform, false);

                MeshFilter outlineFilter = outlineGO.AddComponent<MeshFilter>();
                outlineFilter.sharedMesh = sourceFilter.sharedMesh;

                MeshRenderer outlineRenderer = outlineGO.AddComponent<MeshRenderer>();
                outlineRenderer.material = outlineMaterial;

                outlineObjects.Add(outlineGO);
            }

            built = true;
        }

        private void SetOutlineVisible(bool visible)
        {
            foreach (GameObject go in outlineObjects)
            {
                if (go != null) go.SetActive(visible);
            }
        }
    }
}

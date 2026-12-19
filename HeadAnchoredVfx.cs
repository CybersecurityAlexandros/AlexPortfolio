using UnityEngine;

namespace MMOSystems
{
    /// <summary>
    /// Tiene un VFX di stato (es. le stelline dello stordimento) appena sopra la testa
    /// del nemico anche quando l'animazione la abbassa (posa da stordito). Segue solo
    /// l'altezza dell'osso Head, non la sua rotazione: altrimenti l'orbita delle stelle
    /// si inclinerebbe con la testa. Sui nemici non umanoidi resta dove è stato creato.
    /// </summary>
    public class HeadAnchoredVfx : MonoBehaviour
    {
        [Tooltip("Distanza in metri tra l'osso Head e il VFX.")]
        [SerializeField] private float heightAboveHead = 0.35f;

        private Transform head;

        private void Start()
        {
            Animator animator = GetComponentInParent<Animator>();
            if (animator != null && animator.isHuman)
                head = animator.GetBoneTransform(HumanBodyBones.Head);
        }

        private void LateUpdate()
        {
            if (head == null || transform.parent == null) return;

            Vector3 pos = transform.parent.position;
            pos.y = head.position.y + heightAboveHead;
            transform.position = pos;
        }
    }
}

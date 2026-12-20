#if PLUGIN
using Reptile;
#endif
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Unity.Collections;
using UnityEngine;

namespace Revline.Common
{
    public abstract class CarSeat : MonoBehaviour
    {
        public bool PlayerVisible = true;
        public RuntimeAnimatorController controller;
        [NonSerialized]
        public DrivableCar Car;
        private float _blinkTimer = 0f;
        private const float BlinkDuration = 0.1f;
#if PLUGIN
        public Player Player;
#endif
        protected virtual void Awake()
        {
            Car = GetComponentInParent<DrivableCar>();
            ResetBlinkTimer();
        }

        private void ResetBlinkTimer()
        {
            _blinkTimer = UnityEngine.Random.Range(2, 4);
        }

#if PLUGIN
        protected CharacterVisual CurrentVisual;
        protected Transform DriverAnimationOffset;
        public bool HasDriverVisual => CurrentVisual != null && CurrentVisual.mainRenderer != null;
        public CharacterVisual SeatVisual => CurrentVisual;
        private readonly List<Renderer> _hiddenRenderers = new List<Renderer>();

        public void SetVisualHidden(bool hidden)
        {
            if (!hidden)
            {
                for (var index = 0; index < _hiddenRenderers.Count; index++)
                {
                    if (_hiddenRenderers[index] != null)
                        _hiddenRenderers[index].enabled = true;
                }
                _hiddenRenderers.Clear();
                return;
            }

            if (CurrentVisual == null || _hiddenRenderers.Count > 0)
                return;
            var renderers = CurrentVisual.GetComponentsInChildren<Renderer>();
            for (var index = 0; index < renderers.Length; index++)
            {
                if (!renderers[index].enabled)
                    continue;
                renderers[index].enabled = false;
                _hiddenRenderers.Add(renderers[index]);
            }
        }

        public void PutInSeat(Player player)
        {
            Player = player;
            if (PlayerVisible)
            {
                CurrentVisual = VisualFromPlayer(player, controller);
                var animator = CurrentVisual.GetComponentInChildren<Animator>();
                animator.runtimeAnimatorController = controller;

                var offsetObject = new GameObject("Driver Animation Offset");
                DriverAnimationOffset = offsetObject.transform;
                DriverAnimationOffset.SetParent(transform, false);
                DriverAnimationOffset.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);

                CurrentVisual.transform.SetParent(DriverAnimationOffset);
                CurrentVisual.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            }
        }


        protected void ResetDriverAnimationOffset()
        {
            if (DriverAnimationOffset == null)
                return;

            DriverAnimationOffset.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity); // Reset Revline animation root without rebuilding
        }

        public void ExitSeat()
        {
            Player = null;
            if (CurrentVisual != null || DriverAnimationOffset != null)
            {
                StopAllCoroutines();
                if (DriverAnimationOffset != null)
                    Destroy(DriverAnimationOffset.gameObject);
                else if (CurrentVisual != null)
                    Destroy(CurrentVisual.gameObject);

                CurrentVisual = null;
                DriverAnimationOffset = null;
            }
        }

        public void UpdateVisual()
        {
            var player = Player;
            ExitSeat();
            PutInSeat(player);
        }

        private CharacterVisual VisualFromPlayer(Player player, RuntimeAnimatorController controller)
        {
            var visualObject = Instantiate(player.characterVisual.gameObject);
            visualObject.SetActive(true);
            if (player.isAI)
                PoseFromSourceAnimation(visualObject.GetComponentInChildren<Animator>(), player.curAnim); // temp fix for fingers
            var visual = visualObject.GetComponent<CharacterVisual>();
            visual.mainRenderer.enabled = true;
            visual.SetMoveStyleVisualAnim(null, MoveStyle.ON_FOOT, null);
            visual.SetMoveStyleVisualProps(null, MoveStyle.ON_FOOT, false);
            visual.SetSpraycan(false);
            visual.SetPhone(false);
            visual.SetBoostpackEffect(BoostpackEffectMode.OFF);
            visual.VFX.boostpackTrail.SetActive(false);
            visual.SetDustEmission(0);
            visual.dustParticles.Clear(true);
            visual.Init(Characters.NONE, controller, false, 0f);
            visual.canBlink = player.characterVisual.canBlink;
            visual.characterObject.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            OpenEyes(visual);
            return visual;
        }

        private static void PoseFromSourceAnimation(Animator animator, int stateHash)
        {
            if (animator == null || animator.runtimeAnimatorController == null)
                return;
            if (stateHash != 0 && animator.HasState(0, stateHash))
                animator.Play(stateHash, 0, 0f);
            animator.Update(0f);
        }

        protected virtual void LateUpdate()
        {
            if (Core.Instance.IsCorePaused) return;
            if (CurrentVisual == null) return;
            if (!CurrentVisual.canBlink) return;
            _blinkTimer -= Time.deltaTime;
            if (_blinkTimer <= 0f)
            {
                ResetBlinkTimer();
                StartCoroutine(DoBlink());
            }
        }

        private IEnumerator DoBlink()
        {
            CloseEyes(CurrentVisual);
            yield return new WaitForSeconds(BlinkDuration);
            OpenEyes(CurrentVisual);
        }

        private void CloseEyes(CharacterVisual visual)
        {
            if (!visual.canBlink) return;
            if (visual.mainRenderer.sharedMesh.blendShapeCount <= 0) return;
            visual.mainRenderer.SetBlendShapeWeight(0, 100f);
        }

        private void OpenEyes(CharacterVisual visual)
        {
            if (!visual.canBlink) return;
            if (visual.mainRenderer.sharedMesh.blendShapeCount <= 0) return;
            visual.mainRenderer.SetBlendShapeWeight(0, 0f);
        }
#endif
    }
}
